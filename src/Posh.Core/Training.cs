using System.Text.Json;

namespace Posh.Core;

/// <summary>One slide. Captions[0] introduces it; Captions[n] is shown as Points[n-1] appears.</summary>
public sealed record Slide(string Title, IReadOnlyList<string> Points, IReadOnlyList<string> Captions);
public sealed record Question(string Text, IReadOnlyList<string> Options);
public sealed record Course(IReadOnlyList<Slide> Slides, IReadOnlyList<Question> Quiz);

/// <summary>
/// The course, read from files at startup: {lang}.json holds the slides, subtitles and questions of one language, and
/// course.json the right option and the slide to read again for each question (both counted from 1).
/// The folder is outside wwwroot, so the answers can't be downloaded. Loading fails if the languages don't line up.
/// </summary>
public sealed class Training
{
    public static readonly IReadOnlyList<string> Languages = ["en", "hi", "ml", "kn", "bn"];

    private sealed record KeyEntry(int Answer, int Slide);
    private sealed record KeyFile(IReadOnlyList<KeyEntry> Questions);

    private readonly Dictionary<string, Course> _courses;

    public Quiz Quiz { get; }
    public int SlideCount { get; }

    public Training(string folder)
    {
        _courses = Languages.ToDictionary(l => l, l => Read<Course>(folder, $"{l}.json"));
        var key = Read<KeyFile>(folder, "course.json").Questions;
        var en = _courses["en"];
        SlideCount = en.Slides.Count;

        foreach (var (lang, c) in _courses)
        {
            Check(c.Slides.Count == SlideCount, lang, $"has {c.Slides.Count} slides, English has {SlideCount}");
            for (var i = 0; i < SlideCount; i++)
            {
                Check(c.Slides[i].Points.Count == en.Slides[i].Points.Count, lang, $"slide {i + 1} has a different number of points from English");
                Check(c.Slides[i].Captions.Count == c.Slides[i].Points.Count + 1, lang, $"slide {i + 1} needs one subtitle more than it has points");
            }
            Check(c.Quiz.Count == key.Count, lang, $"has {c.Quiz.Count} questions, course.json has {key.Count}");
            Check(c.Quiz.All(q => q.Options.Count == Quiz.OptionCount), lang, $"every question needs {Quiz.OptionCount} options");
        }
        Check(key.Count > 0 && key.All(k => k.Answer >= 1 && k.Answer <= Quiz.OptionCount && k.Slide >= 1 && k.Slide <= SlideCount),
            "course", "has an answer or slide number out of range");
        Quiz = new Quiz(key.Select(k => k.Answer - 1).ToList(), key.Select(k => k.Slide - 1).ToList());
    }

    public Course? Get(string? lang) => lang is not null && _courses.TryGetValue(lang, out var c) ? c : null;

    private static T Read<T>(string folder, string file)
    {
        using var s = File.OpenRead(Path.Combine(folder, file));
        return JsonSerializer.Deserialize<T>(s, Options) ?? throw new InvalidDataException($"{file} is empty.");
    }

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    private static void Check(bool ok, string file, string problem)
    {
        if (!ok) throw new InvalidDataException($"{file}.json: {problem}.");
    }
}
