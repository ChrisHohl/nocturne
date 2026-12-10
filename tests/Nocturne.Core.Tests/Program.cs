using Nocturne.Core;

static void Check(bool value, string message) { if (!value) throw new Exception(message); }
foreach (var (input, name, isDaily) in new (string,string,bool)[] {
    ("Water plants daily","Water plants",true), ("DAILY stretch","stretch",true),
    ("Read every day","Read",true), ("Read EVERY   DAY before bed","Read before bed",true),
    ("daily Read every day","Read",true), ("daily","",true), ("every day!","",true),
    ("My dailyplanner","My dailyplanner",false), ("daily-report","daily-report",false),
    ("notdaily","notdaily",false), ("dailyé","dailyé",false), ("Do it every daylight","Do it every daylight",false),
    ("🌱 daily","🌱",true), ("<script> daily","<script>",true), ("Walk","Walk",false)
}) {
    var parsed=TaskKeywords.Parse(input);
    Check(parsed.Text==name && parsed.Daily==isDaily,"Keyword parsing failed for: "+input);
    Check(string.Concat(parsed.Parts.Select(part=>part.Text))==input,"Highlight parts altered input: "+input);
}
Check(!TaskKeywords.Parse("Water plants").Daily,"Removing a keyword retained its setting");
Check(TaskKeywords.Parse("daily Read every day").Settings.Count==1,"Repeated keywords duplicated settings");
var keywordToday = new DateOnly(2026,12,9);
foreach (var (input, name, expected) in new (string,string,DateOnly?)[] {
    ("Read today","Read",new(2026,12,9)),
    ("Read TOMORROW","Read",new(2026,12,10)),
    ("Read day after tomorrow","Read",new(2026,12,11)),
    ("Pay rent next week","Pay rent",new(2026,12,16)),
    ("Pay rent next month","Pay rent",new(2027,1,9)),
    ("Read in 3 days","Read",new(2026,12,12)),
    ("Read in 2 weeks","Read",new(2026,12,23)),
    ("Read Friday","Read",new(2026,12,11)),
    ("Read on Monday","Read",new(2026,12,14)),
    ("Read Wednesday","Read",new(2026,12,9)),
    ("Read next Wednesday","Read",new(2026,12,16)),
    ("Read 12/10","Read",new(2026,12,10)),
    ("Read 12/8","Read",new(2027,12,8)),
    ("Read due 12/10/2027","Read",new(2027,12,10)),
    ("Read 2026-12-08","Read",new(2026,12,8)),
    ("Read 2/29","Read",new(2028,2,29)),
    ("Read 2/30","Read 2/30",null),
    ("Read 13/10","Read 13/10",null),
    ("Read 2/29/2027","Read 2/29/2027",null),
    ("Read 2026-02-30","Read 2026-02-30",null),
    ("Read 12/10/26","Read 12/10/26",null),
    ("tomorrowland","tomorrowland",null),
    ("fridayish","fridayish",null),
    ("Open https://example.com/12/10","Open https://example.com/12/10",null)
}) {
    var parsed=TaskKeywords.Parse(input,keywordToday);
    Check(parsed.Text==name && parsed.DueDate==expected,"Date keyword failed: "+input);
    Check(string.Concat(parsed.Parts.Select(part=>part.Text))==input,"Date highlighting altered input: "+input);
    Check(parsed.Settings.Contains(TaskSetting.DueDate)==(expected is not null),"Invalid date was highlighted: "+input);
}
var combined=TaskKeywords.Parse("Stretch daily starting tomorrow",keywordToday);
Check(combined.Daily && combined.DueDate==keywordToday.AddDays(1) && combined.Text=="Stretch","Daily and date settings did not combine");
var conflict=TaskKeywords.Parse("Read tomorrow next week",keywordToday);
Check(conflict.DueDate==keywordToday.AddDays(7) && conflict.DateCount==2 && conflict.Text=="Read","Last date did not win");
Check(TaskKeywords.Parse("tomorrow",keywordToday).Text=="","Date-only input created a task name");
Check(TaskKeywords.Parse("Read",keywordToday).DueDate is null,"Removing date keyword retained scheduling");
Check(TaskKeywords.Parse("Read next month",new(2027,1,31)).DueDate==new DateOnly(2027,2,28),"Month-end scheduling failed");
Check(TaskKeywords.Parse("Read 12/31",new(2026,12,31)).DueDate==new DateOnly(2026,12,31),"Yearless same-day date rolled forward");
Check(TaskKeywords.Parse("Read 1/1",new(2026,12,31)).DueDate==new DateOnly(2027,1,1),"Year boundary failed");
Check(TaskKeywords.Parse("Read tomorrow",DateOnly.MaxValue).DueDate is null,"Date overflow was not handled");
foreach (var (input, name, expected) in new (string,string,int?)[] {
    ("Call mom p1","Call mom",1), ("Call mom PRIORITY 2","Call mom",2),
    ("P3 Call mom","Call mom",3), ("Call mom priority 4","Call mom",4),
    ("Call mom p1 p4","Call mom",4), ("p1","",1),
    ("Call p0","Call p0",null), ("Call p5","Call p5",null), ("Call p10","Call p10",null),
    ("Call priority 10","Call priority 10",null), ("Call p1report","Call p1report",null),
    ("Open folder/p1","Open folder/p1",null)
}) {
    var parsed=TaskKeywords.Parse(input,keywordToday);
    Check(parsed.Text==name && parsed.Priority==expected,"Priority keyword failed: "+input);
    Check(string.Concat(parsed.Parts.Select(part=>part.Text))==input,"Priority highlights changed input");
    foreach(var part in parsed.Parts.Where(part=>part.Priority is not null))
        Check(part.HighlightClass=="priority-"+part.Priority,"Priority highlight color metadata missing");
}
var allSettings=TaskKeywords.Parse("Exercise p1 daily starting tomorrow",keywordToday);
Check(allSettings.Text=="Exercise" && allSettings.Priority==1 && allSettings.Daily && allSettings.DueDate==keywordToday.AddDays(1),"Keyword settings did not compose");
Check(TaskKeywords.Parse("Call p1 priority 3",keywordToday).PriorityCount==2,"Repeated priority count missing");
Check(TaskKeywords.Parse("Call mom",keywordToday).Priority is null,"Priority stuck after removing keyword");
var cloud = new FakeCloud(); var storage = new MemoryStorage();
var today = new DateOnly(2026,12,9);
storage.Values["nocturne-todos-v2:alice"] = "[{\"id\":\"local\",\"text\":\"Saved task\",\"category\":\"Work\",\"done\":false}]";
await using var session = new TaskSession(cloud, storage, () => today);
await session.SwitchAccountAsync(new("alice", "Alice"));
Check(!session.Ready && !await session.AddAsync("Before load", "Personal"), "Initial load gate failed");
cloud.Emit([], true); Check(!session.Ready, "Empty cache unlocked tasks");
cloud.Emit([], false); Check(session.Ready, "Server snapshot did not unlock tasks");
Check(!await session.AddAsync(" ","Personal") && !await session.AddAsync(new('x',241),"Personal") && !await session.AddAsync("Task","Admin"), "Validation failed");
Check(await session.AddAsync("  A task  ","Personal"), "Add failed");
Check(cloud.Added!.Text == "A task", "Whitespace not normalized");
var datedDraft=TaskKeywords.Parse("Water plants every day tomorrow",keywordToday);
Check(await session.AddAsync(datedDraft.Text,"Personal",datedDraft.Daily,datedDraft.DueDate?.DayNumber)
    && cloud.Added!.Text=="Water plants" && cloud.Added.Daily && cloud.Added.DueDay==keywordToday.AddDays(1).DayNumber,"Date keywords were not saved as task settings");
cloud.Emit([new("a","A","Personal",false,200),new("b","B","Work",true,100)], false);
Check(session.Items[0].Id == "b" && session.Completed == 1 && session.Percent == 50, "Sorting or stats failed");
session.SetFilter(TaskFilter.Active);Check(session.Visible.Single().Id=="a", "Active filter failed");
session.SetFilter(TaskFilter.Completed);Check(session.Visible.Single().Id=="b", "Completed filter failed");
session.SetFilter(TaskFilter.All);
session.Search=" a "; Check(session.Visible.Single().Id=="a", "Trimmed case-insensitive search failed");
session.CategoryFilter="Work"; Check(!session.Visible.Any(), "Search/category combination failed");
session.Search=""; Check(session.Visible.Single().Id=="b", "Category filter failed");
session.CategoryFilter="All"; session.Sort=TaskSort.Newest; Check(session.Visible.First().Id=="a", "Newest sorting failed");
session.Sort=TaskSort.Alphabetical; Check(session.Visible.First().Id=="a", "Alphabetical sorting failed");
Check(!await session.EditAsync(session.Items[0]," ","Work") && !await session.EditAsync(session.Items[0],new('x',241),"Work")
    && !await session.EditAsync(session.Items[0],"Name","Admin") && !await session.EditAsync(new("missing","Old","Work",false),"Name","Work"), "Edit validation failed");
Check(await session.EditAsync(session.Items[0],"  Updated task  ","Personal"), "Edit failed");
Check(cloud.Edited == ("b","Updated task","Personal"), "Edit did not preserve task identity or normalize text");
session.ResetView(); Check(!session.HasViewFilters && session.Sort==TaskSort.Priority && session.Filter==TaskFilter.All, "View reset failed");
Check(session.ImportCount == 1 && session.CanImport, "Import offer missing");
await session.ImportAsync();Check(cloud.Imported.Single().Id == TaskSession.ImportId("nocturne-todos-v2:alice","local"), "Import identity changed");
Check(session.ImportCount==0 && storage.Values.ContainsKey("nocturne-cloud-imported:alice"), "Import marker missing");
var expectedHash = "import-" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("nocturne-todos-v2:alice:local")));
Check(TaskSession.ImportId("nocturne-todos-v2:alice","local") == expectedHash, "JS migration identity is incompatible");
var oldEpoch=cloud.Epoch;
cloud.Hold=new(TaskCreationOptions.RunContinuationsAsynchronously);
var pending=session.AddAsync("Pending Alice task","Work");Check(session.SyncStatus.Contains("Saving"), "Pending status missing");
await session.SwitchAccountAsync(new("bob","Bob"));cloud.Emit([],false);
cloud.Hold.SetResult();await pending;cloud.Hold=null;
Check(session.User!.Uid=="bob" && session.SyncStatus.StartsWith("Synced"), "Old mutation corrupted new session");
Check(session.Search=="" && session.CategoryFilter=="All", "Account switch retained view filters");
cloud.EmitAt(oldEpoch,[new("secret","Alice secret","Work",false)]);
Check(session.Items.Count==0,"Late old-user snapshot leaked tasks");
await session.SwitchAccountAsync(new("anon","Guest",true));Check(session.User is null,"Anonymous user unlocked tasks");
await session.SwitchAccountAsync(null);Check(session.Items.Count==0 && !session.Ready,"Sign-out cleanup failed");
await session.SwitchAccountAsync(new("alice","Alice"));cloud.Emit([],false);
Check(await session.AddAsync("Daily routine","Personal",true) && cloud.Added!.Daily,"Daily task creation failed");
var daily = new TodoItem("daily","Daily routine","Personal",true,300,true,today.DayNumber);
var oneTime = new TodoItem("once","One-time task","Work",true,200);
cloud.Emit([daily,oneTime],false);
Check(session.Completed==2 && session.IsDone(daily),"Daily completion missing on completion day");
session.SetFilter(TaskFilter.Completed);Check(session.Visible.Count()==2,"Daily completed filter failed");
await session.ClearAsync();Check(cloud.Deleted.SequenceEqual(["once"]),"Clear deleted a recurring task");
await session.ToggleAsync(daily,false);Check(cloud.Toggled==("daily",false,today.DayNumber),"Undo daily completion failed");
today=today.AddDays(1);
Check(!session.IsDone(daily) && session.Completed==1 && session.Remaining==1 && session.Percent==50,"Daily task did not return after midnight");
session.SetFilter(TaskFilter.Active);Check(session.Visible.Single().Id=="daily","Daily task did not reenter active filter");
Check(session.Items.Count==2,"Daily recurrence duplicated tasks");
await session.ToggleAsync(daily,true);Check(cloud.Toggled==("daily",true,today.DayNumber),"Next-day completion used wrong day");
cloud.Emit([daily with {CompletedDay=today.DayNumber},oneTime],false);Check(session.Completed==2,"Next-day completion was not reflected");
today=today.AddDays(5);Check(session.Completed==1,"Daily task failed to return after multiple missed days");
await session.SwitchAccountAsync(new("alice","Alice"));cloud.Emit([daily],false);
Check(!session.IsDone(session.Items.Single()) && !session.CanClear,"Reload retained yesterday's completion or allowed daily clear");
var day = today.DayNumber;
TodoItem[] scheduled = [
    new("undated","Undated","Personal",false),
    new("today","Today","Work",false,DueDay:day),
    new("overdue","Overdue","Work",false,DueDay:day-2),
    new("tomorrow","Tomorrow","Work",false,DueDay:day+1),
    new("later","Later","Personal",false,DueDay:day+10),
    new("finished-future","Already finished","Personal",true,DueDay:day+3),
    new("finished-today","Finished today","Personal",true,DueDay:day),
    new("daily-future","Future routine","Work",false,Daily:true,DueDay:day+2),
    new("daily-started","Started routine","Personal",true,Daily:true,CompletedDay:day-1,DueDay:day-5)
];
cloud.Emit(scheduled,false);
session.SetFilter(TaskFilter.MyDay);
Check(session.Visible.Select(t=>t.Id).ToHashSet().SetEquals(["undated","today","overdue","daily-started"]),"My day date filtering failed");
foreach (var filter in Enum.GetValues<TaskFilter>())
{
    session.SetFilter(filter);
    var visibleCompleted=session.Visible.Where(session.IsDone).Select(t=>t.Id).ToHashSet();
    Check(filter is TaskFilter.All or TaskFilter.Completed
        ? visibleCompleted.SetEquals(["finished-today","finished-future"])
        : visibleCompleted.Count==0,"Completed tasks appeared in the wrong view: "+filter);
}
Check(session.IsOverdue(scheduled[2]) && !session.IsOverdue(scheduled[8]),"Overdue styling included a repeating task");
session.SetFilter(TaskFilter.Upcoming);
Check(session.Visible.Select(t=>t.Id).SequenceEqual(["tomorrow","daily-future","later"]),"Upcoming did not exclude completed tasks or sort by date");
session.CategoryFilter="Personal";Check(session.Visible.Single().Id=="later","Upcoming category filter failed");session.CategoryFilter="All";
session.Search="routine";Check(session.Visible.Single().Id=="daily-future","Upcoming search failed");session.Search="";
today=today.AddDays(1);
Check(!session.Visible.Any(t=>t.Id=="tomorrow"),"Upcoming task did not leave at midnight");
session.SetFilter(TaskFilter.MyDay);Check(session.Visible.Any(t=>t.Id=="tomorrow"),"Scheduled task did not enter My day at midnight");
Check(await session.AddAsync("Scheduled new task","Work",false,today.DayNumber+3) && cloud.Added!.DueDay==today.DayNumber+3 && session.Filter==TaskFilter.Upcoming,"Creating a scheduled task failed");
Check(!await session.AddAsync("Bad date","Work",false,-1) && !await session.AddAsync("Bad date","Work",false,3652059),"Invalid scheduling date accepted");
Check(await session.EditAsync(scheduled[3],"Rescheduled","Work",false,today.DayNumber+7) && cloud.EditedDueDay==today.DayNumber+7,"Rescheduling failed");
Check(await session.EditAsync(scheduled[3],"Unscheduled","Work",false,null) && cloud.EditedDueDay is null,"Removing a schedule failed");
Check(!await session.EditAsync(scheduled[3],"Bad date","Work",false,-1),"Invalid edit date accepted");
foreach(var filter in Enum.GetValues<TaskFilter>())
{
    var done=filter==TaskFilter.Completed;
    int? due=filter==TaskFilter.Upcoming?today.DayNumber+1:null;
    var ranked=new[]{4,2,3,1}.Select(p=>new TodoItem("p"+p,"Task "+p,"Work",done,p,DueDay:due,Priority:p)).ToArray();
    cloud.Emit(ranked,false);session.ResetView();session.SetFilter(filter);
    Check(session.Sort==TaskSort.Priority && session.Visible.Select(t=>t.Priority).SequenceEqual([1,2,3,4]),"Priority ordering failed in "+filter);
}
cloud.Emit([new("legacy","Legacy","Personal",false),new("highest","Highest","Personal",false,Priority:1)],false);
session.ResetView();Check(session.Visible.First().Id=="highest" && session.Items.Single(t=>t.Id=="legacy").Priority==4,"Legacy task did not default to P4");
Check(await session.AddAsync("Important","Work",priority:2) && cloud.Added!.Priority==2,"Manual priority creation failed");
Check(await session.AddAsync("Default","Work") && cloud.Added!.Priority==4,"Default priority was not P4");
Check(!await session.AddAsync("Invalid","Work",priority:0) && !await session.AddAsync("Invalid","Work",priority:5),"Invalid priority accepted");
var highest=session.Items.Single(t=>t.Id=="highest");
Check(await session.EditAsync(highest,"Changed","Personal",false,null,3) && cloud.EditedPriority==3,"Priority editing failed");
Check(await session.EditAsync(highest,"Rename only","Personal") && cloud.EditedPriority==1,"Rename reset existing priority");
Check(!await session.EditAsync(highest,"Invalid","Personal",false,null,0),"Invalid edit priority accepted");
Check(await session.AddAsync(allSettings.Text,"Work",allSettings.Daily,allSettings.DueDate?.DayNumber,allSettings.Priority??4) && cloud.Added!.Priority==1,"Keyword priority was not saved");
cloud.Emit(Enumerable.Range(0,205).Select(i=>new TodoItem("clear-"+i,"Done "+i,"Work",true,i)).Append(new("repeat","Daily","Personal",true,Daily:true)).ToArray(),false);
Check(await session.ClearAsync(200) && cloud.Deleted.Length==200 && !cloud.Deleted.Contains("repeat"),"Bounded clearing failed to preserve remaining and daily tasks");
Check(!await session.ClearAsync(0),"Empty clearing limit accepted");
Console.WriteLine("PASS: C# validation, filtering, stats, deterministic import, loading/cache state, pending saves, account switching, late callback rejection, anonymous gate and sign-out.");

sealed class MemoryStorage : IClientStorage {
    public Dictionary<string,string> Values {get;}=[];
    public Task<string?> GetAsync(string key)=>Task.FromResult(Values.GetValueOrDefault(key));
    public Task SetAsync(string key,string value){Values[key]=value;return Task.CompletedTask;}
}
sealed class FakeCloud : ITaskBackend {
    public event Action<CloudSnapshot>? Snapshot;
    public event Action<long,string>? Error {add{} remove{}}
    public long Epoch; public TodoItem? Added; public List<TodoItem> Imported=[]; public TaskCompletionSource? Hold;
    public (string Id,string Text,string Category)? Edited;
    public int? EditedDueDay;
    public int EditedPriority;
    public (string Id,bool Done,int Day)? Toggled;
    public string[] Deleted=[];
    public void Emit(TodoItem[] items,bool cache)=>Snapshot?.Invoke(new(Epoch,items,cache));
    public void EmitAt(long epoch,TodoItem[] items)=>Snapshot?.Invoke(new(epoch,items,false));
    public Task WatchAsync(string uid,long epoch){Epoch=epoch;return Task.CompletedTask;}
    public Task StopAsync()=>Task.CompletedTask;
    public async Task AddAsync(string uid,TodoItem item){Added=item;if(Hold is not null)await Hold.Task;}
    public Task ToggleAsync(string uid,string id,bool done,int completedDay){Toggled=(id,done,completedDay);return Task.CompletedTask;}
    public Task EditAsync(string uid,string id,string text,string category,bool daily,int? dueDay,int priority){Edited=(id,text,category);EditedDueDay=dueDay;EditedPriority=priority;return Task.CompletedTask;}
    public Task DeleteAsync(string uid,string id)=>Task.CompletedTask;
    public Task DeleteBatchAsync(string uid,string[] ids){Deleted=ids;return Task.CompletedTask;}
    public Task ImportBatchAsync(string uid,TodoItem[] items){Imported.AddRange(items);return Task.CompletedTask;}
}
