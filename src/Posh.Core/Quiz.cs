namespace Posh.Core;

/// <summary>Score plus, per question, whether it was right.</summary>
public sealed record QuizResult(int Score, int Total, bool Passed, IReadOnlyList<bool> Correct);

/// <summary>Marks the quiz. Key is the index of the right option, ReviewSlide the slide that covers it (both from 0), the same in every language.</summary>
public sealed class Quiz(IReadOnlyList<int> key, IReadOnlyList<int> reviewSlide)
{
    public const int PassPercent = 80;
    public const int OptionCount = 4;

    public IReadOnlyList<int> Key => key;
    public IReadOnlyList<int> ReviewSlide => reviewSlide;

    /// <summary>Marks the answers, or returns null when they aren't one valid option per question.</summary>
    public QuizResult? Mark(IReadOnlyList<int>? answers)
    {
        if (answers is null || answers.Count != key.Count || answers.Any(a => a is < 0 or >= OptionCount)) return null;
        var correct = key.Select((k, i) => answers[i] == k).ToList();
        var score = correct.Count(c => c);
        return new QuizResult(score, key.Count, score * 100 >= PassPercent * key.Count, correct);
    }
}
