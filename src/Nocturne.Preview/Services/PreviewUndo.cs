using Nocturne.Core;

namespace Nocturne.Client.Services;

// A single, account-scoped undo transaction. Exact snapshots preserve recurrence,
// timestamps and ordering; the backend rejects undo after an intervening edit.
public sealed class PreviewUndo(FirebaseClient backend)
{
    private string? account;
    private TodoItem[] before = [], after = [];
    public string Label { get; private set; } = "";
    public bool Available => account is not null;
    public void Remember(string uid, string label, TodoItem[] original, TodoItem[] result)
    { account = uid; Label = label; before = original.ToArray(); after = result.ToArray(); }
    public void Clear() { account = null; Label = ""; before = []; after = []; }
    public async Task<bool> UndoAsync(string? uid)
    {
        if (uid is null || uid != account) { Clear(); return false; }
        var restored = await backend.RestoreAsync(uid, before, after);
        Clear();
        return restored;
    }
}
