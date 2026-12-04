using NemoLinux;
using NemoPc.Core.Ai;

namespace NemoLinux.Tests;

public sealed class LinuxPhibyTestRunTests
{
    [Fact]
    public void Qcm_run_tracks_answers_streak_and_source_points()
    {
        var run = new LinuxPhibyTestRun("Test de maths", new TestSpec(Questions: 2, Form: TestForm.Qcm), [Question(1), Question(0)]);

        run.RecordHint();
        var first = run.Submit(1, sure: true);
        Assert.True(first.Correct);
        Assert.Equal(0.5, first.Points);
        Assert.Equal(1, run.BestStreak);
        Assert.True(run.Advance());

        var second = run.Submit(1, sure: false);
        Assert.False(second.Correct);
        Assert.Equal(0, second.Points);
        Assert.False(run.Advance());

        var result = run.Finish();
        Assert.Equal(1, result.Correct);
        Assert.Equal(2, result.Total);
        Assert.Equal(0.5, result.Points);
        Assert.Equal(1, result.Hints);
        Assert.All(result.Questions, question => Assert.True(question.Answered));
    }

    [Fact]
    public void Hint_limit_is_global_and_a_hint_is_not_available_after_answer()
    {
        var run = new LinuxPhibyTestRun("Test", new TestSpec(Questions: 2, Form: TestForm.Qcm), [Question(0), Question(1)]);

        run.RecordHint();
        run.RecordHint();
        run.RecordHint();
        Assert.False(run.CanRequestHint);
        Assert.Throws<InvalidOperationException>(run.RecordHint);
        run.Submit(0, sure: true);
        Assert.False(run.CanRequestHint);
    }

    [Fact]
    public void Time_up_result_keeps_unanswered_questions_as_unanswered()
    {
        var run = new LinuxPhibyTestRun("Test", new TestSpec(Questions: 2, Form: TestForm.Qcm), [Question(0), Question(1)]);
        run.Submit(0, sure: true);

        var result = run.Finish(timeUp: true);

        Assert.True(result.TimeUp);
        Assert.Equal(1, result.Correct);
        Assert.True(result.Questions[0].Answered);
        Assert.False(result.Questions[1].Answered);
    }

    [Fact]
    public void Only_valid_questions_are_accepted()
    {
        var invalid = Question(0) with { Kind = "open" };

        Assert.Throws<ArgumentException>(() => new LinuxPhibyTestRun("Test", new TestSpec(Questions: 1), [invalid]));
    }

    [Fact]
    public void Numeric_and_open_questions_are_accepted_in_a_mixed_run()
    {
        var run = new LinuxPhibyTestRun("Test", new TestSpec(Questions: 2, Form: TestForm.Mixed), [NumericQuestion(), OpenQuestion()]);

        Assert.Equal("numeric", run.CurrentQuestion.Kind);
        Assert.True(run.SubmitNumeric("5,4", "J", sure: true).Correct);
        Assert.True(run.Advance());
        Assert.Equal("open", run.CurrentQuestion.Kind);
    }

    [Fact]
    public void Numeric_answer_checks_the_value_and_the_chosen_unit()
    {
        var run = new LinuxPhibyTestRun("Test", new TestSpec(Questions: 1, Form: TestForm.Free), [NumericQuestion()]);

        var answer = run.SubmitNumeric("5,4", "J", sure: true);

        Assert.True(answer.Correct);
        Assert.Equal("5,4 J", answer.Given);
        Assert.Equal("5,4 J", answer.Expected);
        Assert.Equal(1, answer.Points);
    }

    [Fact]
    public void Numeric_answer_with_the_wrong_unit_is_false_and_says_so()
    {
        var run = new LinuxPhibyTestRun("Test", new TestSpec(Questions: 1, Form: TestForm.Free), [NumericQuestion()]);

        var answer = run.SubmitNumeric("5,4", "kJ", sure: false);

        Assert.False(answer.Correct);
        Assert.Contains("unité", answer.Explanation);
        Assert.Contains("kJ", answer.Given);
    }

    [Fact]
    public void Numeric_answer_with_the_wrong_value_keeps_the_unit_note()
    {
        var run = new LinuxPhibyTestRun("Test", new TestSpec(Questions: 1, Form: TestForm.Free), [NumericQuestion()]);

        var answer = run.SubmitNumeric("6", "J", sure: false);

        Assert.False(answer.Correct);
        Assert.Contains("valeur", answer.Explanation);
    }

    [Fact]
    public void Open_answer_uses_the_professor_verdict_and_source_scoring()
    {
        var run = new LinuxPhibyTestRun("Test", new TestSpec(Questions: 1, Form: TestForm.Free), [OpenQuestion()]);
        run.RecordHint();

        var answer = run.SubmitGraded(true, "L’énergie se conserve.", "L’énergie se conserve.", "Bien vu.", sure: true);

        Assert.True(answer.Correct);
        Assert.Equal("L’énergie se conserve.", answer.Given);
        Assert.Equal(0.5, answer.Points);
        Assert.Equal(1, run.Hints);
    }

    [Fact]
    public void Wrong_open_answer_penalises_only_a_confident_answer()
    {
        var confident = new LinuxPhibyTestRun("Test", new TestSpec(Questions: 1), [OpenQuestion()]);
        var unsure = new LinuxPhibyTestRun("Test", new TestSpec(Questions: 1), [OpenQuestion()]);

        Assert.Equal(-0.5, confident.SubmitGraded(false, "Faux", "Juste", "", sure: true).Points);
        Assert.Equal(0, unsure.SubmitGraded(false, "Faux", "Juste", "", sure: false).Points);
    }

    private static TestQuestion Question(int correctIndex) =>
        new("qcm", "Quelle est la bonne réponse ?", [], ["A", "B"], correctIndex, 0, "", [], 0, 0, "Explication.", "");

    private static TestQuestion NumericQuestion() =>
        new("numeric", "Quelle est l’énergie ?", ["m = 1,2 kg", "v = 3 m/s"], [], -1, 5.4, "J", ["J", "kJ"], 0.05, 0, "On applique la formule.", "");

    private static TestQuestion OpenQuestion() =>
        new("open", "Explique la conservation de l’énergie.", [], [], -1, 0, "", [], 0, 0, "Explication.", "L’énergie se conserve.");
}
