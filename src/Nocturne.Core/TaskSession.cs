using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Nocturne.Core;

public sealed class TaskSession : IAsyncDisposable
{
    private readonly ITaskBackend backend;
    private readonly IClientStorage storage;
    private readonly Func<DateOnly> today;
    private long epoch;
    private int pending;
    private bool fromCache = true, serverPending, importing, disposed;
    private readonly HashSet<string> pendingIds = [];
    private List<(string Source, TodoItem Item)> localItems = [];
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    public event Action? Changed;
    public Account? User { get; private set; }
    public IReadOnlyList<TodoItem> Items { get; private set; } = [];
    public bool Ready { get; private set; }
    public string Message { get; private set; } = "";
    public TaskFilter Filter { get; private set; }
    public string Search { get; set; } = "";
    public string CategoryFilter { get; set; } = "All";
    public TaskSort Sort { get; set; } = TaskSort.Priority;
    public bool IsDone(TodoItem item) => item.Done && (!item.Daily || item.CompletedDay == today().DayNumber);
    public bool IsOverdue(TodoItem item) => !item.Daily && !IsDone(item) && item.DueDay is int day && day < today().DayNumber;
    private bool MatchesView(TodoItem item) => Filter switch
    {
        TaskFilter.MyDay => !IsDone(item) && (item.DueDay is null || item.DueDay <= today().DayNumber),
        TaskFilter.Upcoming => item.DueDay > today().DayNumber && !IsDone(item),
        TaskFilter.Active => !IsDone(item),
        TaskFilter.Completed => IsDone(item),
        _ => true
    };
    public int Completed => Items.Count(IsDone);
    public int ClearableCount => Items.Count(t => t.Done && !t.Daily);
    public int Remaining => Items.Count - Completed;
    public int Percent => Items.Count == 0 ? 0 : (int)Math.Round(Completed * 100d / Items.Count, MidpointRounding.AwayFromZero);
    public IEnumerable<TodoItem> Visible
    {
        get
        {
            var matches = Items.Where(t => MatchesView(t)
                && (CategoryFilter == "All" || t.Category == CategoryFilter)
                && t.Text.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase));
            return Sort switch
            {
                TaskSort.Newest => matches.OrderByDescending(t => t.CreatedAt ?? 0).ThenBy(t => t.Id, StringComparer.Ordinal),
                TaskSort.Alphabetical => matches.OrderBy(t => t.Text, StringComparer.OrdinalIgnoreCase).ThenBy(t => t.Id, StringComparer.Ordinal),
                TaskSort.DueDate => matches.OrderBy(t => t.DueDay ?? int.MaxValue).ThenBy(t => t.CreatedAt ?? 0).ThenBy(t => t.Id, StringComparer.Ordinal),
                TaskSort.Priority => matches.OrderBy(t => t.Priority).ThenBy(t => t.DueDay ?? int.MaxValue).ThenBy(t => t.CreatedAt ?? 0).ThenBy(t => t.Id, StringComparer.Ordinal),
                _ => matches
            };
        }
    }
    public bool HasViewFilters => Search.Trim().Length > 0 || CategoryFilter != "All";
    public void ResetView() { Search = ""; CategoryFilter = "All"; Sort = TaskSort.Priority; Filter = TaskFilter.All; Notify(); }
    public int ImportCount => localItems.Count;
    public bool CanImport => Ready && !fromCache && !importing && ImportCount > 0;
    public bool CanClear => Ready && pending == 0 && ClearableCount > 0;
    public string SyncStatus => !Ready ? "Connecting to your saved tasks…" : pending > 0 || serverPending
        ? "Saving changes… Keep this tab open until synced." : fromCache
        ? "Offline — reconnect to sync your tasks." : "Synced to your account";

    public TaskSession(ITaskBackend backend, IClientStorage storage, Func<DateOnly>? today = null)
    {
        this.backend = backend; this.storage = storage;
        this.today = today ?? (() => DateOnly.FromDateTime(DateTime.Now));
        backend.Snapshot += Receive; backend.Error += ReceiveError;
    }
    private bool Current(long version) => !disposed && epoch == version && User is not null;
    private void Notify() => Changed?.Invoke();
    public bool IsPending(string id) => pendingIds.Contains(id);
    public void SetFilter(TaskFilter filter) { Filter = filter; Notify(); }

    public async Task SwitchAccountAsync(Account? user)
    {
        var version = ++epoch;
        User = user is { IsAnonymous: false } && !string.IsNullOrWhiteSpace(user.Uid) ? user : null;
        Items = []; Ready = false; pending = 0; pendingIds.Clear(); localItems = [];
        Search = ""; CategoryFilter = "All"; Sort = TaskSort.Priority;
        Filter = TaskFilter.MyDay; fromCache = true; serverPending = false; importing = false; Message = ""; Notify();
        await backend.StopAsync();
        if (!Current(version)) return;
        var account = User!;
        await LoadLocalAsync(account, version);
        if (!Current(version)) return;
        try { await backend.WatchAsync(account.Uid, version); }
        catch { if (Current(version)) { Message = "Couldn’t load your tasks. Check your connection and refresh."; Notify(); } }
    }
    private void Receive(CloudSnapshot snapshot)
    {
        if (!Current(snapshot.Epoch)) return;
        Items = snapshot.Items.Where(Valid).OrderBy(t => t.CreatedAt ?? 0).ThenBy(t => t.Id, StringComparer.Ordinal).ToArray();
        fromCache = snapshot.FromCache; serverPending = snapshot.HasPendingWrites;
        if (!fromCache) Ready = true;
        Notify();
    }
    private void ReceiveError(long version, string code)
    {
        if (!Current(version)) return;
        Ready = false; Message = code == "permission-denied" ? "Please sign in again to access your saved tasks." : "Couldn’t load your tasks. Check your connection and refresh."; Notify();
    }
    private static bool Valid(TodoItem item) => !string.IsNullOrWhiteSpace(item.Id) && item.Id.Length <= 128
        && !string.IsNullOrWhiteSpace(item.Text) && item.Text.Length <= 240 && item.Category is "Work" or "Personal" && ValidDay(item.DueDay) && item.Priority is >= 1 and <= 4;
    private static bool ValidDay(int? day) => day is null or >= 0 and <= 3652058;
    private async Task<bool> MutateAsync(Func<string, Task> operation, string? id = null)
    {
        if (User is null || !Ready || (id is not null && pendingIds.Contains(id))) return false;
        var version = epoch; var uid = User.Uid;
        pending++; if (id is not null) pendingIds.Add(id); Message = ""; Notify();
        try { await operation(uid); return Current(version); }
        catch { if (Current(version)) Message = "Couldn’t save the change. Check your connection and try again."; return false; }
        finally { if (Current(version)) { pending--; if (id is not null) pendingIds.Remove(id); Notify(); } }
    }
    public Task<bool> AddAsync(string text, string category, bool daily = false, int? dueDay = null, int priority = 4)
    {
        text = text.Trim();
        if (text.Length is < 1 or > 240 || category is not ("Work" or "Personal") || !ValidDay(dueDay) || priority is < 1 or > 4) return Task.FromResult(false);
        var task = new TodoItem(Guid.NewGuid().ToString(), text, category, false, Daily: daily, DueDay: dueDay, Priority: priority);
        ResetView();
        Filter = dueDay > today().DayNumber ? TaskFilter.Upcoming : TaskFilter.MyDay;
        return MutateAsync(uid => backend.AddAsync(uid, task), task.Id);
    }
    public Task<bool> EditAsync(TodoItem item, string text, string category, bool? daily = null)
        => EditAsync(item, text, category, daily ?? item.Daily, item.DueDay);
    public Task<bool> EditAsync(TodoItem item, string text, string category, bool daily, int? dueDay, int? priority = null)
    {
        text = text.Trim();
        var level = priority ?? item.Priority;
        if (text.Length is < 1 or > 240 || category is not ("Work" or "Personal") || !ValidDay(dueDay) || level is < 1 or > 4 || !Items.Any(t => t.Id == item.Id)) return Task.FromResult(false);
        return MutateAsync(uid => backend.EditAsync(uid, item.Id, text, category, daily, dueDay, level), item.Id);
    }
    public Task<bool> ToggleAsync(TodoItem item, bool done)
    {
        var day = today().DayNumber;
        return MutateAsync(uid => backend.ToggleAsync(uid, item.Id, done, day), item.Id);
    }
    public Task<bool> DeleteAsync(TodoItem item) => MutateAsync(uid => backend.DeleteAsync(uid, item.Id), item.Id);
    public Task<bool> ClearAsync(int limit = int.MaxValue) => !CanClear || limit < 1 ? Task.FromResult(false) : MutateAsync(async uid =>
    {
        var version = epoch;
        foreach (var chunk in Items.Where(t => t.Done && !t.Daily).Take(limit).Select(t => t.Id).ToArray().Chunk(400))
        { if (!Current(version)) return; await backend.DeleteBatchAsync(uid, chunk); }
    });
    private async Task LoadLocalAsync(Account account, long version)
    {
        try
        {
            var keys = new List<string>();
            if (await storage.GetAsync("nocturne-cloud-imported:" + account.Uid) is null) keys.Add("nocturne-todos-v2:" + account.Uid);
            if (await storage.GetAsync("nocturne-legacy-imported") is null) keys.Add("nocturne-todos-v1");
            var found = new List<(string, TodoItem)>();
            foreach (var key in keys)
            {
                var raw = await storage.GetAsync(key);
                if (raw is null) continue;
                try
                {
                    using var document = JsonDocument.Parse(raw);
                    if (document.RootElement.ValueKind != JsonValueKind.Array) continue;
                    foreach (var entry in document.RootElement.EnumerateArray())
                    {
                        try
                        {
                            if (!entry.TryGetProperty("done", out var done) || done.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) continue;
                            var item = entry.Deserialize<TodoItem>(Json);
                            if (item is null) continue;
                            item = item with { Category = item.Category == "Work" ? "Work" : "Personal" };
                            if (Valid(item)) found.Add((key, item));
                        }
                        catch (JsonException) { }
                    }
                }
                catch (JsonException) { }
            }
            if (Current(version)) { localItems = found; Notify(); }
        }
        catch { /* Browser storage is optional; the cloud list still works. */ }
    }
    public static string ImportId(string source, string id) => "import-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source + ":" + id)));
    public async Task ImportAsync()
    {
        if (!CanImport || User is null) return;
        var version = epoch; var account = User; var copy = localItems.ToArray(); importing = true; Notify();
        var saved = await MutateAsync(async uid =>
        {
            var items = copy.Select(pair => pair.Item with { Id = ImportId(pair.Source, pair.Item.Id) }).ToArray();
            foreach (var chunk in items.Chunk(100))
            { if (!Current(version)) return; await backend.ImportBatchAsync(uid, chunk); }
        });
        if (saved && Current(version))
        {
            try { await storage.SetAsync("nocturne-cloud-imported:" + account.Uid, "true"); if (copy.Any(p => p.Source == "nocturne-todos-v1")) await storage.SetAsync("nocturne-legacy-imported", account.Uid); } catch { }
            if (Current(version)) { localItems = []; Message = "Saved tasks imported to your account."; }
        }
        if (Current(version)) { importing = false; Notify(); }
    }
    public async ValueTask DisposeAsync()
    {
        disposed = true; ++epoch; backend.Snapshot -= Receive; backend.Error -= ReceiveError;
        await backend.StopAsync(); User = null; Items = []; localItems.Clear();
    }
}
