using Nocturne.Client.Services;
using Nocturne.Core;

static void Check(bool value, string message) { if (!value) throw new Exception(message); }
await using var backend = new FirebaseClient();
await using var session = new TaskSession(backend, backend);
backend.AccountChanged += session.SwitchAccountAsync;
await backend.InitializeAsync();
Check(session.Ready && session.User?.Uid == "layout-demo", "Preview did not initialize its fake account");
Check(session.Items.Any(t => t.Done) && session.Items.Any(t => t.Daily) && session.Items.Any(t => t.DueDay > DateOnly.FromDateTime(DateTime.Now).DayNumber), "Preview states are missing");
Check(await backend.GetAsync("nocturne-todos-v2:real-account") is null, "Preview read real browser storage");
var draft = TaskKeywords.Parse("Try a new layout p1 tomorrow");
Check(await session.AddAsync(draft.Text, "Work", draft.Daily, draft.DueDate?.DayNumber, draft.Priority ?? 4), "Demo task creation failed");
var added = session.Items.Single(t => t.Text == "Try a new layout");
await session.ToggleAsync(added, true);
await session.EditAsync(added, "Polish the layout", "Personal", false, added.DueDay, 2);
var edited = session.Items.Single(t => t.Id == added.Id);
Check(edited.Done && edited.Priority == 2 && edited.DueDay == added.DueDay, "Preview edit changed unrelated task state");
await session.ClearAsync();
Check(session.Items.All(t => t.Id != added.Id) && session.Items.Any(t => t.Daily && t.Done), "Preview clearing did not preserve daily tasks");
await backend.SetAsync("preview-only", "value");
await using var otherPreview = new FirebaseClient();
Check(await otherPreview.GetAsync("preview-only") is null, "Preview instances shared state");
await backend.EmptyDemoAsync();
Check(session.Ready && session.Items.Count == 0, "Empty preview state failed");
await backend.ResetDemoAsync();
Check(session.Items.Count > 0 && await backend.GetAsync("preview-only") is null, "Demo reset failed");
await backend.SignOutAsync();
Check(session.User is null && session.Items.Count == 0, "Preview sign-out did not clear the screen");
await backend.SignInAsync("google");
Check(session.User?.Uid == "layout-demo" && session.Ready, "Demo sign-in did not restore fake tasks");
var rejected = false;
try { await backend.WatchAsync("real-account", 99); } catch (InvalidOperationException) { rejected = true; }
Check(rejected, "Preview accepted a real account ID");
Console.WriteLine("PASS: isolated in-memory account/storage, task editing, keywords, recurrence, reset, empty and sign-in states.");
