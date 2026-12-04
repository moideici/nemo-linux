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
    public void Only_valid_qcm_questions_are_accepted()
    {
        var invalid = Question(0) with { Kind = "open" };

        Assert.Throws<ArgumentException>(() => new LinuxPhibyTestRun("Test", new TestSpec(Questions: 1), [invalid]));
    }

    private static TestQuestion Question(int correctIndex) =>
        new("qcm", "Quelle est la bonne réponse ?", [], ["A", "B"], correctIndex, 0, "", [], 0, 0, "Explication.", "");
}
