using NemoPc.Core.Ai;

namespace NemoLinux;

internal sealed record LinuxPhibyTestAnswer(int Choice, bool Correct, bool Sure, double Points, string Expected, string Explanation, string Given = "");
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
        if (questions.Count == 0 || questions.Any(Invalid))
            throw new ArgumentException("Le test contient une question invalide.", nameof(questions));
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

    /// <summary>Corrige une réponse QCM.</summary>
    public LinuxPhibyTestAnswer Submit(int choice, bool sure)
    {
        var question = CurrentQuestion;
        if (question.Kind != "qcm") throw new InvalidOperationException("Cette question n’est pas une QCM.");
        if (choice < 0 || choice >= question.Choices.Count) throw new ArgumentOutOfRangeException(nameof(choice));
        return Record(choice == question.CorrectIndex, question.Choices[choice], question.Choices[question.CorrectIndex], question.Explanation, sure, choice);
    }

    /// <summary>Corrige une réponse « valeur et unité » ; l’unité est exigée seulement si la question en propose une liste.</summary>
    public LinuxPhibyTestAnswer SubmitNumeric(string value, string unit, bool sure)
    {
        var question = CurrentQuestion;
        if (question.Kind != "numeric") throw new InvalidOperationException("Cette question n’est pas numérique.");
        var verdict = NumericAnswer.Check(question, value, unit);
        var note = verdict.Given is null ? "Je n’ai pas lu de nombre dans ta réponse."
            : verdict.ValueOk && !verdict.UnitOk ? "Bonne valeur, mais pas la bonne unité."
            : !verdict.ValueOk && verdict.UnitOk ? "L’unité est bonne, mais pas la valeur."
            : "";
        var explanation = string.Join(' ', new[] { note, question.Explanation }.Where(text => text.Length > 0));
        var given = (value.Trim() + (string.IsNullOrWhiteSpace(unit) ? "" : " " + unit)).Trim();
        return Record(verdict.Ok, given, NumericAnswer.Display(question), explanation, sure);
    }

    /// <summary>Corrige une réponse libre déjà jugée par le professeur (voir <see cref="PhibyTestPrompt.GradeOpen"/>).</summary>
    public LinuxPhibyTestAnswer SubmitGraded(bool correct, string given, string expected, string explanation, bool sure)
    {
        if (CurrentQuestion.Kind != "open") throw new InvalidOperationException("Cette question n’est pas libre.");
        return Record(correct, given, expected, explanation, sure);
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

    private LinuxPhibyTestAnswer Record(bool correct, string given, string expected, string explanation, bool sure, int choice = -1)
    {
        if (_finished) throw new InvalidOperationException("Le test est terminé.");
        if (CurrentAnswered) throw new InvalidOperationException("Cette question a déjà été corrigée.");

        var points = correct
            ? Math.Max(0, (sure ? 1 : 0.5) - _hintsByQuestion[CurrentIndex] * 0.5)
            : sure ? -0.5 : 0;
        _points += points;
        _streak = correct ? _streak + 1 : 0;
        BestStreak = Math.Max(BestStreak, _streak);
        var answer = new LinuxPhibyTestAnswer(choice, correct, sure, points, expected, explanation, given);
        _answers.Add(CurrentIndex, answer);
        return answer;
    }

    private static bool Invalid(TestQuestion question) => question.Kind switch
    {
        "qcm" => question.CorrectIndex < 0 || question.CorrectIndex >= question.Choices.Count || question.Choices.Count < 2,
        "numeric" => double.IsNaN(question.Answer) || double.IsInfinity(question.Answer),
        "open" => string.IsNullOrWhiteSpace(question.Reference),
        _ => true
    };
}
