using System.Text.RegularExpressions;
using Posh.Core;

namespace Posh.Tests;

public static class Files
{
    public static readonly Training Training = new(Path.Combine(AppContext.BaseDirectory, "Content"));
}

public class QuizTests
{
    private static Quiz Quiz => Files.Training.Quiz;
    private static int[] With(int wrong) => Quiz.Key.Select((k, i) => i < wrong ? (k + 1) % 4 : k).ToArray();

    [Theory]
    [InlineData(0, 10, true)]
    [InlineData(2, 8, true)]   // 80% is a pass
    [InlineData(3, 7, false)]
    [InlineData(10, 0, false)]
    public void Pass_mark_is_80_percent(int wrong, int score, bool passed)
    {
        var r = Quiz.Mark(With(wrong))!;
        Assert.Equal((score, passed), (r.Score, r.Passed));
    }

    [Fact]
    public void Incomplete_or_invalid_answers_are_not_marked()
    {
        Assert.Null(Quiz.Mark(null));
        Assert.Null(Quiz.Mark([1, 2, 3]));
        Assert.Null(Quiz.Mark([.. With(0)[..9], 4]));
        Assert.Null(Quiz.Mark([.. With(0)[..9], -1]));
    }
}

public class ContentTests
{
    private static Training Training => Files.Training;
    private static Quiz Quiz => Files.Training.Quiz;
    public static TheoryData<string> Languages => new(Posh.Core.Training.Languages);

    [Theory, MemberData(nameof(Languages))]
    public void Every_language_has_the_same_slides_and_questions(string lang)
    {
        var en = Training.Get("en")!;
        var c = Training.Get(lang)!;
        Assert.Equal(en.Slides.Select(s => (s.Points.Count, s.Captions.Count)), c.Slides.Select(s => (s.Points.Count, s.Captions.Count)));
        Assert.All(c.Slides, s => Assert.Equal(s.Points.Count + 1, s.Captions.Count));
        Assert.Equal(10, c.Quiz.Count);
        Assert.Equal(Quiz.Key.Count, c.Quiz.Count);
        Assert.Equal(Quiz.ReviewSlide.Count, c.Quiz.Count);
        Assert.All(c.Quiz, q => Assert.Equal(4, q.Options.Distinct().Count()));
        Assert.All(Quiz.ReviewSlide, s => Assert.InRange(s, 0, c.Slides.Count - 1));
    }

    /// <summary>A do that turned into a don't in translation would teach the opposite.</summary>
    [Theory, MemberData(nameof(Languages))]
    public void Dos_and_donts_match_the_English(string lang)
    {
        static IEnumerable<char> Marks(Course c) => c.Slides.SelectMany(s => s.Points).Select(p => p[0] is '✓' or '✗' ? p[0] : ' ');
        Assert.Contains('✗', Marks(Training.Get("en")!));
        Assert.Equal(Marks(Training.Get("en")!), Marks(Training.Get(lang)!));
    }

    /// <summary>A subtitle that lost or changed a number (3 months, 90 days, Rs 50,000) would teach the wrong law.</summary>
    [Theory, MemberData(nameof(Languages))]
    public void Numbers_match_the_English(string lang)
    {
        var en = Training.Get("en")!;
        var c = Training.Get(lang)!;
        for (var i = 0; i < en.Slides.Count; i++)
            for (var j = 0; j < en.Slides[i].Captions.Count; j++)
                Assert.Equal(Numbers(en.Slides[i].Captions[j]), Numbers(c.Slides[i].Captions[j]));
        for (var i = 0; i < en.Quiz.Count; i++)
            for (var j = 0; j < 4; j++)
                Assert.Equal(Numbers(en.Quiz[i].Options[j]), Numbers(c.Quiz[i].Options[j]));
    }

    [Theory]
    [InlineData("hi", 0x0900)]
    [InlineData("bn", 0x0980)]
    [InlineData("kn", 0x0C80)]
    [InlineData("ml", 0x0D00)]
    public void Text_uses_only_its_own_script(string lang, int block)
    {
        var c = Training.Get(lang)!;
        var all = string.Concat(c.Slides.SelectMany(s => s.Captions.Concat(s.Points).Append(s.Title)).Concat(c.Quiz.SelectMany(q => q.Options.Append(q.Text))));
        // The danda (U+0964/5) is shared by all Indian scripts.
        Assert.DoesNotContain(all, ch => ch is >= '\u0900' and <= '\u0D7F' && ch is not ('\u0964' or '\u0965') && (ch < block || ch > block + 0x7F));
    }

    private static string Numbers(string s) => string.Join(' ', Regex.Matches(s, "[0-9][0-9,]*").Select(m => m.Value.TrimEnd(',')).Order());
}

public class ReportTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 22, 4, 30, 0, TimeSpan.Zero);

    [Fact]
    public void First_pass_is_the_one_recorded()
    {
        Attempt A(int score, bool pass, int hours) => new("Asha", "ml", score, 10, pass, T.AddHours(hours), []);
        var p = new Person("9845012345", "Asha", "ml", 12, T, [T, T.AddDays(1)], [A(5, false, 0), A(8, true, 1), A(9, true, 2)]);
        var row = Assert.Single(Report.Build([p], Files.Training));
        Assert.Equal((3, 8, true, T.AddHours(1), T.AddHours(2), 2, T.AddDays(1)),
            (row.Attempts, row.Score!.Value, row.Passed, row.PassedAt!.Value, row.LastAttemptAt!.Value, row.Logins, row.LastLoginAt!.Value));
    }

    [Fact]
    public void Csv_quotes_names_and_disarms_formulas()
    {
        var csv = Report.Csv(Report.Build([new Person("9845012345", "=HYPERLINK(\"x\")", "en", 0, null, [], [])], Files.Training), TimeZoneInfo.Utc);
        Assert.Contains("\"'=HYPERLINK(\"\"x\"\")\",9845012345,Not taken", csv);
    }
}

public sealed class AuditStoreTests : IDisposable
{
    private const string Phone = "9845012345";
    private static readonly DateTimeOffset T = new(2026, 12, 22, 4, 30, 0, TimeSpan.Zero);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"posh-test-{Guid.NewGuid():N}");
    private readonly AuditStore _store;

    public AuditStoreTests() => _store = new AuditStore(_folder);
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task A_record_survives_a_restart_and_is_readable()
    {
        await _store.UpdateAsync(Phone, p => p with { Name = "ആശ", Logins = [T], Attempts = [new("ആശ", "ml", 8, 10, true, T, [1, 2])] });
        var again = await new AuditStore(_folder).GetAsync(Phone);
        Assert.Equal(("ആശ", T, 8), (again.Name, again.Logins.Single(), again.Attempts.Single().Score));
        Assert.Equal([1, 2], again.Attempts[0].Answers);
        Assert.Contains("ആശ", File.ReadAllText(Path.Combine(_folder, $"{Phone}.json")));
    }

    [Fact]
    public async Task Changes_at_the_same_time_are_all_kept_while_the_report_reads()
    {
        var writes = Enumerable.Range(0, 100).Select(i => Task.Run(() => _store.UpdateAsync(Phone, p => p with { Logins = [.. p.Logins, T.AddMinutes(i)] })));
        var reads = Enumerable.Range(0, 30).Select(_ => Task.Run(() => _store.GetAllAsync()));
        await Task.WhenAll([.. writes, .. reads]);
        Assert.Equal(100, (await _store.GetAsync(Phone)).Logins.Distinct().Count());
        Assert.Single(Directory.GetFiles(_folder)); // no temporary files left
    }

    [Fact]
    public async Task Looking_at_someone_new_writes_nothing()
    {
        Assert.Equal(0, (await _store.GetAsync(Phone)).SlidesDone);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Theory]
    [InlineData("../9845012345")]
    [InlineData("+91 98450 12345")]
    [InlineData("")]
    public async Task Only_a_plain_number_becomes_a_file_name(string phone) =>
        await Assert.ThrowsAsync<ArgumentException>(() => _store.GetAsync(phone));

    [Fact]
    public async Task A_damaged_file_is_reported_not_replaced()
    {
        var path = Path.Combine(_folder, $"{Phone}.json");
        File.WriteAllText(path, "{ \"phone\": ");
        var e = await Assert.ThrowsAsync<InvalidDataException>(() => _store.UpdateAsync(Phone, p => p with { Name = "New" }));
        Assert.Contains(Phone, e.Message);
        Assert.Equal("{ \"phone\": ", File.ReadAllText(path));
    }
}
