using NemoPc.Core.Ai;

namespace NemoLinux;

internal sealed record LinuxPhibyTestAnswer(int Choice, bool Correct, bool Sure, double Points, string Expected, string Explanation);
internal sealed record LinuxPhibyTestQuestionResult(TestQuestion Question, bool Answered, LinuxPhibyTestAnswer? Answer);
internal sealed record LinuxPhibyTestResult(string Title, int Correct, int Total, double Points, int Hints, int BestStreak, bool TimeUp, IReadOnlyList<LinuxPhibyTestQuestionResult> Questions);

internal sealed class LinuxPhibyTestRun
{
    private readonly Dictionary<int, LinuxPhibyTestAnswer> _answers = [];
    private readonly int[] _hintsByQuestion;
    private double _points;
    private int _streak;
    private bool _finished;

    public LinuxPhibyTestRun(string title, TestSpec spec, IReadOnlyList<TestQuestion> questions)
    {
        if (questions.Count == 0 || questions.Any(q => q.Kind != "qcm" || q.CorrectIndex < 0 || q.CorrectIndex >= q.Choices.Count))
            throw new ArgumentException("Le test QCM contient une question invalide.", nameof(questions));
        Title = string.IsNullOrWhiteSpace(title) ? "Test" : title;
        Spec = spec.Normalized();
        Questions = questions;
        _hintsByQuestion = new int[questions.Count];
    }

    public string Title { get; }
    public TestSpec Spec { get; }
    public IReadOnlyList<TestQuestion> Questions { get; }
    public int CurrentIndex { get; private set; }
    public int Hints { get; private set; }
    public int BestStreak { get; private set; }
    public int CorrectCount => _answers.Values.Count(answer => answer.Correct);
    public int AnsweredCount => _answers.Count;
    public bool IsFinished => _finished;
    public bool CurrentAnswered => _answers.ContainsKey(CurrentIndex);
    public LinuxPhibyTestAnswer? CurrentAnswer => _answers.TryGetValue(CurrentIndex, out var answer) ? answer : null;
    public bool CanRequestHint => Spec.Hints && Hints < TestSpec.MaxHints && !CurrentAnswered && !_finished;
    public TestQuestion CurrentQuestion => Questions[CurrentIndex];

    public void RecordHint()
    {
        if (!CanRequestHint) throw new InvalidOperationException("Aucun indice n’est disponible pour cette question.");
        Hints++;
        _hintsByQuestion[CurrentIndex]++;
    }

    public LinuxPhibyTestAnswer Submit(int choice, bool sure)
    {
        if (_finished) throw new InvalidOperationException("Le test est terminé.");
        if (CurrentAnswered) throw new InvalidOperationException("Cette question a déjà été corrigée.");
        if (choice < 0 || choice >= CurrentQuestion.Choices.Count) throw new ArgumentOutOfRangeException(nameof(choice));

        var correct = choice == CurrentQuestion.CorrectIndex;
        var points = correct
            ? Math.Max(0, (sure ? 1 : 0.5) - _hintsByQuestion[CurrentIndex] * 0.5)
            : sure ? -0.5 : 0;
        _points += points;
        _streak = correct ? _streak + 1 : 0;
        BestStreak = Math.Max(BestStreak, _streak);
        var answer = new LinuxPhibyTestAnswer(choice, correct, sure, points, CurrentQuestion.Choices[CurrentQuestion.CorrectIndex], CurrentQuestion.Explanation);
        _answers.Add(CurrentIndex, answer);
        return answer;
    }

    public bool Advance()
    {
        if (!CurrentAnswered || _finished) return false;
        CurrentIndex++;
        return CurrentIndex < Questions.Count;
    }

    public LinuxPhibyTestResult Finish(bool timeUp = false)
    {
        _finished = true;
        var questions = Questions.Select((question, index) =>
            new LinuxPhibyTestQuestionResult(question, _answers.TryGetValue(index, out var answer), answer)).ToList();
        return new LinuxPhibyTestResult(Title, CorrectCount, Questions.Count, Math.Max(0, _points), Hints, BestStreak, timeUp, questions);
    }
}
