using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;

namespace Nocturne.Core;

public enum TaskSetting { Daily, DueDate, Priority }
public sealed record TaskKeywordValue(TaskSetting Setting, DateOnly? Date = null, int? Priority = null);
public sealed record TaskTextPart(string Text, TaskSetting? Setting = null, DateOnly? Date = null, int? Priority = null)
{
    public string HighlightClass => Priority is int priority ? "priority-" + priority : Setting == TaskSetting.DueDate ? "date-keyword" : "";
    public string Description => Priority is int priority ? "Priority " + priority : Date is DateOnly date ? "Schedule for " + date.ToString("MMM d, yyyy") : "Repeat daily";
}
public sealed record TaskKeywordDraft(string Text, IReadOnlyList<TaskTextPart> Parts, IReadOnlySet<TaskSetting> Settings, DateOnly? DueDate = null, int DateCount = 0, int? Priority = null, int PriorityCount = 0)
{
    public bool Daily => Settings.Contains(TaskSetting.Daily);
}

public static class TaskKeywords
{
    // Add future keyword-to-setting rules here; highlighting and submission share this parser.
    private const string Weekdays = "monday|tuesday|wednesday|thursday|friday|saturday|sunday";
    // Each rule resolves to typed metadata; the highlighter never parses keyword strings itself.
    private static readonly (Regex Pattern, Func<Match, DateOnly, TaskKeywordValue?> Resolve)[] Rules =
    [
        (new Regex(@"(?<![\p{L}\p{N}_-])(?:every[ \t]+day|daily)(?![\p{L}\p{N}_-])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), (_, _) => new(TaskSetting.Daily)),
        (new Regex(@"(?<![\p{L}\p{N}_/.'-])(?:(?:on|due|starting|starts)[ \t]+)?(?:day[ \t]+after[ \t]+tomorrow|today|tomorrow|next[ \t]+(?:week|month)|in[ \t]+[0-9]{1,3}[ \t]+(?:days?|weeks?)|(?:next[ \t]+)?(?:" + Weekdays + @")|[0-9]{4}-[0-9]{2}-[0-9]{2}|[0-9]{1,2}/[0-9]{1,2}(?:/[0-9]{4})?)(?![\p{L}\p{N}_/'-])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), (match, today) => ResolveDate(match.Value, today) is DateOnly date ? new(TaskSetting.DueDate, Date: date) : null),
        (new Regex(@"(?<![\p{L}\p{N}_/-])(?:p|priority[ \t]+)(?<priority>[1-4])(?![\p{L}\p{N}_/-])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), (match, _) => new(TaskSetting.Priority, Priority: int.Parse(match.Groups["priority"].Value, CultureInfo.InvariantCulture)))
    ];

    public static TaskKeywordDraft Parse(string input, DateOnly? today = null)
    {
        var day = today ?? DateOnly.FromDateTime(DateTime.Now);
        var matches = Rules.SelectMany(rule => rule.Pattern.Matches(input).Cast<Match>()
            .Select(match => (match.Index, match.Length, Value: rule.Resolve(match, day))))
            .Where(match => match.Value is not null)
            .OrderBy(match => match.Index).ThenByDescending(match => match.Length);
        var parts = new List<TaskTextPart>();
        var settings = new HashSet<TaskSetting>();
        var name = new StringBuilder();
        var cursor = 0;
        DateOnly? dueDate = null;
        var dateCount = 0;
        int? priority = null;
        var priorityCount = 0;
        foreach (var match in matches)
        {
            if (match.Index < cursor) continue;
            var plain = input[cursor..match.Index];
            if (plain.Length > 0) parts.Add(new(plain));
            name.Append(plain);
            var value = match.Value!;
            parts.Add(new(input.Substring(match.Index, match.Length), value.Setting, value.Date, value.Priority));
            settings.Add(value.Setting);
            if (value.Setting == TaskSetting.DueDate) { dueDate = value.Date; dateCount++; }
            if (value.Setting == TaskSetting.Priority) { priority = value.Priority; priorityCount++; }
            cursor = match.Index + match.Length;
        }
        var tail = input[cursor..];
        if (tail.Length > 0) parts.Add(new(tail));
        name.Append(tail);
        var text = settings.Count == 0 ? input.Trim() : Regex.Replace(name.ToString(), @"[ \t]+", " ").Trim();
        if (settings.Count > 0 && text.All(c => char.IsPunctuation(c) || char.IsWhiteSpace(c))) text = "";
        return new(text, parts, settings, dueDate, dateCount, priority, priorityCount);
    }

    private static DateOnly? ResolveDate(string phrase, DateOnly today)
    {
        phrase = Regex.Replace(phrase.ToLowerInvariant(), @"[ \t]+", " ");
        phrase = Regex.Replace(phrase, @"^(?:on|due|starting|starts) ", "");
        try
        {
            switch (phrase)
            {
                case "today": return today;
                case "tomorrow": return today.AddDays(1);
                case "day after tomorrow": return today.AddDays(2);
                case "next week": return today.AddDays(7);
                case "next month": return today.AddMonths(1);
            }
            var relative = Regex.Match(phrase, @"^in ([0-9]{1,3}) (day|days|week|weeks)$");
            if (relative.Success)
            {
                var count = int.Parse(relative.Groups[1].Value, CultureInfo.InvariantCulture);
                return today.AddDays(count * (relative.Groups[2].Value.StartsWith("week") ? 7 : 1));
            }
            var next = phrase.StartsWith("next ");
            var weekday = next ? phrase[5..] : phrase;
            if (Enum.TryParse<DayOfWeek>(weekday, true, out var target))
            {
                var offset = ((int)target - (int)today.DayOfWeek + 7) % 7;
                return today.AddDays(offset == 0 && next ? 7 : offset);
            }
            if (DateOnly.TryParseExact(phrase, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso)) return iso;
            var numbers = phrase.Split('/');
            if (numbers.Length is not (2 or 3)) return null;
            var month = int.Parse(numbers[0], CultureInfo.InvariantCulture);
            var date = int.Parse(numbers[1], CultureInfo.InvariantCulture);
            if (month is < 1 or > 12 || date < 1 || date > DateTime.DaysInMonth(2000, month)) return null;
            if (numbers.Length == 3) return new DateOnly(int.Parse(numbers[2], CultureInfo.InvariantCulture), month, date);
            // Find the next occurrence, including today. This also handles yearless February 29.
            for (var year = today.Year; year <= Math.Min(9999, today.Year + 8); year++)
            {
                if (date > DateTime.DaysInMonth(year, month)) continue;
                var candidate = new DateOnly(year, month, date);
                if (candidate >= today) return candidate;
            }
        }
        catch (ArgumentOutOfRangeException) { }
        return null;
    }
}
