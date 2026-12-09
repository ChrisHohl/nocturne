using System.Text;
using System.Text.RegularExpressions;

namespace Nocturne.Core;

public enum TaskSetting { Daily }
public sealed record TaskTextPart(string Text, TaskSetting? Setting = null);
public sealed record TaskKeywordDraft(string Text, IReadOnlyList<TaskTextPart> Parts, IReadOnlySet<TaskSetting> Settings)
{
    public bool Daily => Settings.Contains(TaskSetting.Daily);
}

public static class TaskKeywords
{
    // Add future keyword-to-setting rules here; highlighting and submission share this parser.
    private static readonly (Regex Pattern, TaskSetting Setting)[] Rules =
    [
        (new Regex(@"(?<![\p{L}\p{N}_-])(?:every[ \t]+day|daily)(?![\p{L}\p{N}_-])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), TaskSetting.Daily)
    ];

    public static TaskKeywordDraft Parse(string input)
    {
        var matches = Rules.SelectMany(rule => rule.Pattern.Matches(input).Cast<Match>()
            .Select(match => (match.Index, match.Length, rule.Setting)))
            .OrderBy(match => match.Index).ThenByDescending(match => match.Length);
        var parts = new List<TaskTextPart>();
        var settings = new HashSet<TaskSetting>();
        var name = new StringBuilder();
        var cursor = 0;
        foreach (var match in matches)
        {
            if (match.Index < cursor) continue;
            var plain = input[cursor..match.Index];
            if (plain.Length > 0) parts.Add(new(plain));
            name.Append(plain);
            parts.Add(new(input.Substring(match.Index, match.Length), match.Setting));
            settings.Add(match.Setting);
            cursor = match.Index + match.Length;
        }
        var tail = input[cursor..];
        if (tail.Length > 0) parts.Add(new(tail));
        name.Append(tail);
        var text = settings.Count == 0 ? input.Trim() : Regex.Replace(name.ToString(), @"[ \t]+", " ").Trim();
        if (settings.Count > 0 && text.All(c => char.IsPunctuation(c) || char.IsWhiteSpace(c))) text = "";
        return new(text, parts, settings);
    }
}
