using Nocturne.Core;

namespace Nocturne.Client.Services;

// Intentionally separate from the production FirebaseClient. No JS, HTTP, localStorage,
// Firebase configuration, or real accounts are available to this in-memory backend.
public sealed class FirebaseClient : ITaskBackend, IClientStorage, IAsyncDisposable
{
    private const string DemoUid = "layout-demo";
    private readonly Dictionary<string, TodoItem> items = [];
    private readonly Dictionary<string, string> storage = [];
    private long? epoch;
    private static Account DemoAccount => new(DemoUid, "Layout preview");
    public event Action<CloudSnapshot>? Snapshot;
    public event Action<long, string>? Error { add { } remove { } }
    public event Func<Account?, Task>? AccountChanged;
    public bool AppleEnabled => false;
    public bool PhoneEnabled => false;

    public FirebaseClient() => Seed();
    public Task InitializeAsync() => ChangeAccountAsync(DemoAccount);
    private async Task ChangeAccountAsync(Account? account)
    {
        if (AccountChanged is { } handlers)
            foreach (Func<Account?, Task> handler in handlers.GetInvocationList()) await handler(account);
    }
    public async Task<string?> SignInAsync(string provider) { await ChangeAccountAsync(DemoAccount); return null; }
    public async Task<string?> SignOutAsync() { await ChangeAccountAsync(null); return null; }
    public Task ResetPhoneAsync() => Task.CompletedTask;
    public Task<string?> SendCodeAsync(string phone) => Task.FromResult<string?>("auth/operation-not-allowed");
    public Task<string?> VerifyCodeAsync(string code) => Task.FromResult<string?>("auth/operation-not-allowed");
    private static void Check(string uid) { if (uid != DemoUid) throw new InvalidOperationException("Preview supports only the demo account."); }
    private void Emit() { if (epoch is long version) Snapshot?.Invoke(new(version, items.Values.ToArray(), false)); }
    public Task WatchAsync(string uid, long version) { Check(uid); epoch = version; Emit(); return Task.CompletedTask; }
    public Task StopAsync() { epoch = null; return Task.CompletedTask; }
    public Task AddAsync(string uid, TodoItem item)
    { Check(uid); items[item.Id] = item with { CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }; Emit(); return Task.CompletedTask; }
    public Task ToggleAsync(string uid, string id, bool done, int completedDay)
    { Check(uid); items[id] = items[id] with { Done = done, CompletedDay = done ? completedDay : null }; Emit(); return Task.CompletedTask; }
    public Task EditAsync(string uid, string id, string text, string category, bool daily, int? dueDay, int priority)
    {
        Check(uid); var old = items[id]; var changed = old.Daily != daily;
        items[id] = old with { Text = text, Category = category, Daily = daily, DueDay = dueDay, Priority = priority,
            Done = !changed && old.Done, CompletedDay = changed ? null : old.CompletedDay };
        Emit(); return Task.CompletedTask;
    }
    public Task DeleteAsync(string uid, string id) { Check(uid); items.Remove(id); Emit(); return Task.CompletedTask; }
    public Task DeleteBatchAsync(string uid, string[] ids)
    { Check(uid); foreach (var id in ids) if (items.TryGetValue(id, out var item) && item.Done && !item.Daily) items.Remove(id); Emit(); return Task.CompletedTask; }
    public Task ImportBatchAsync(string uid, TodoItem[] tasks)
    { Check(uid); foreach (var item in tasks) items.TryAdd(item.Id, item); Emit(); return Task.CompletedTask; }
    public Task<bool> RestoreAsync(string uid, TodoItem[] before, TodoItem[] expected)
    {
        Check(uid);
        var ids = before.Concat(expected).Select(t => t.Id).Distinct().ToArray();
        var expectedById = expected.ToDictionary(t => t.Id);
        if (ids.Any(id => items.GetValueOrDefault(id) != expectedById.GetValueOrDefault(id))) return Task.FromResult(false);
        foreach (var id in ids) items.Remove(id);
        foreach (var item in before) items[item.Id] = item;
        Emit();
        return Task.FromResult(true);
    }
    public Task<string?> GetAsync(string key) => Task.FromResult(storage.GetValueOrDefault(key));
    public Task SetAsync(string key, string value) { storage[key] = value; return Task.CompletedTask; }
    public async Task ResetDemoAsync() { Seed(); storage.Clear(); await ChangeAccountAsync(DemoAccount); }
    public async Task EmptyDemoAsync() { items.Clear(); await ChangeAccountAsync(DemoAccount); }
    private void Seed()
    {
        items.Clear();
        var day = DateOnly.FromDateTime(DateTime.Now).DayNumber;
        TodoItem[] samples = [
            new("demo-1", "Finish the onboarding screens", "Work", false, 1, DueDay: day, Priority: 1),
            new("demo-2", "Book a dentist appointment", "Personal", false, 2, DueDay: day - 2, Priority: 2),
            new("demo-3", "Read for twenty minutes", "Personal", false, 3, Daily: true, Priority: 3),
            new("demo-4", "Explore a quieter layout", "Work", false, 4),
            new("demo-5", "Plan next week", "Work", false, 5, DueDay: day + 2, Priority: 2),
            new("demo-6", "Review the monthly budget", "Personal", false, 6, DueDay: day + 7, Priority: 1),
            new("demo-7", "Take a screen break ☕", "Personal", false, 7),
            new("demo-8", "Send project notes", "Work", true, 8, DueDay: day, Priority: 2),
            new("demo-9", "Stretch", "Personal", true, 9, Daily: true, CompletedDay: day, Priority: 3),
            new("demo-10", "Test a longer task title that wraps onto another line on smaller screens without hiding the task controls", "Personal", false, 10)
        ];
        foreach (var item in samples) items.Add(item.Id, item);
    }
    public ValueTask DisposeAsync() { epoch = null; items.Clear(); storage.Clear(); return ValueTask.CompletedTask; }
}
