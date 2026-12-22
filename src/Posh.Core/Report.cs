using System.Text;

namespace Posh.Core;

/// <summary>One person's line in the training record. PassedAt and Score are from the first pass; without one, Score is the best so far.</summary>
public sealed record ReportRow(string Name, string Phone, string Language, int SlidesDone, int SlideCount, int Attempts, int? Score, int Total,
    bool Passed, DateTimeOffset? PassedAt, DateTimeOffset? LastAttemptAt,
    int Logins, DateTimeOffset? LastLoginAt);

public static class Report
{
    public static List<ReportRow> Build(IEnumerable<Person> people, Training training) =>
        people.Select(p =>
        {
            var pass = p.Attempts.FirstOrDefault(a => a.Passed);
            var last = p.Attempts.LastOrDefault();
            return new ReportRow(p.Name, p.Phone, (pass ?? last)?.Language ?? p.Language, p.SlidesDone, training.SlideCount, p.Attempts.Count,
                pass?.Score ?? (last is null ? null : p.Attempts.Max(a => a.Score)), training.Quiz.Key.Count, pass is not null, pass?.TakenAt, last?.TakenAt,
                p.Logins.Count, p.Logins.Count > 0 ? p.Logins[^1] : null);
        }).OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public static string Csv(IEnumerable<ReportRow> rows, TimeZoneInfo zone)
    {
        string Time(DateTimeOffset? t) => t is { } v ? TimeZoneInfo.ConvertTime(v, zone).ToString("yyyy-MM-dd HH:mm") : "";
        var sb = new StringBuilder("Name,Mobile,Result,Score,Out of,Passed on,Attempts,Last attempt,Slides done,Slides,Language,Logins,Last login\r\n");
        foreach (var r in rows)
            sb.AppendJoin(',', Cell(r.Name), r.Phone, r.Passed ? "Passed" : r.Attempts > 0 ? "Not passed" : "Not taken", r.Score, r.Total,
                Time(r.PassedAt), r.Attempts, Time(r.LastAttemptAt), r.SlidesDone, r.SlideCount, r.Language, r.Logins, Time(r.LastLoginAt)).Append("\r\n");
        return sb.ToString();
    }

    /// <summary>Quotes the text, and stops Excel running a name that starts like a formula.</summary>
    private static string Cell(string s)
    {
        if (s.Length > 0 && "=+-@\t\r".Contains(s[0])) s = "'" + s;
        return $"\"{s.Replace("\"", "\"\"")}\"";
    }
}
