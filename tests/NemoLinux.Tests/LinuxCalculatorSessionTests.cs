using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxCalculatorSessionTests
{
    [Fact]
    public void The_result_follows_the_expression()
    {
        var session = new LinuxCalculatorSession();

        session.Insert("12");
        session.Insert("+");
        session.Insert("30");

        Assert.Equal("12+30", session.Expression);
        Assert.Equal("42", session.Result);
        Assert.Equal(42, session.Current);
    }

    [Fact]
    public void Evaluating_keeps_the_answer_and_fills_the_history()
    {
        var session = new LinuxCalculatorSession();
        session.Insert("6*7");

        session.Evaluate();

        Assert.Equal(42, session.Answer);
        Assert.Equal("42", session.Expression);
        Assert.Single(session.History);
        Assert.Equal("6*7", session.History[0].Expression);
        Assert.Equal(42, session.History[0].Value);
    }

    [Fact]
    public void A_digit_after_the_equals_starts_a_new_calculation()
    {
        var session = new LinuxCalculatorSession();
        session.Insert("8+8");
        session.Evaluate();

        session.Insert("3");

        Assert.Equal("3", session.Expression);
    }

    [Fact]
    public void An_operator_after_the_equals_continues_on_the_result()
    {
        var session = new LinuxCalculatorSession();
        session.Insert("8+8");
        session.Evaluate();

        session.Insert("+");

        Assert.Equal("16+", session.Expression);
    }

    [Fact]
    public void The_history_keeps_the_four_last_calculations()
    {
        var session = new LinuxCalculatorSession();
        for (var i = 1; i <= 6; i++)
        {
            session.Insert(i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            session.Evaluate();
        }

        Assert.Equal(LinuxCalculatorSession.HistoryMax, session.History.Count);
        Assert.Equal("6", session.History[0].Expression);
        Assert.Equal("3", session.History[^1].Expression);
    }

    [Fact]
    public void The_memory_adds_recalls_and_clears()
    {
        var session = new LinuxCalculatorSession();
        session.Insert("10");
        session.AddToMemory();
        session.Insert("5");
        session.AddToMemory();

        Assert.Equal(15, session.Memory);
        Assert.Equal("M = 15", session.MemoryBadge);

        session.RecallMemory();
        Assert.Equal("15", session.Expression);

        session.ClearMemory();
        Assert.Equal(0, session.Memory);
        Assert.Equal("", session.MemoryBadge);
    }

    [Fact]
    public void The_memory_buttons_leave_a_fresh_field()
    {
        var session = new LinuxCalculatorSession();
        session.Insert("10");
        session.AddToMemory();

        Assert.Equal("", session.Expression);

        session.Insert("4");
        session.SubtractFromMemory();

        Assert.Equal(6, session.Memory);
        Assert.Equal("", session.Expression);
    }

    [Fact]
    public void Subtracting_from_the_memory_keeps_the_badge()
    {
        var session = new LinuxCalculatorSession();
        session.Insert("10");
        session.AddToMemory();
        session.Insert("4");
        session.SubtractFromMemory();

        Assert.Equal(6, session.Memory);
    }

    [Fact]
    public void The_angle_switches_between_degrees_and_radians()
    {
        var session = new LinuxCalculatorSession();
        session.Insert("sin(30)");

        Assert.Equal("0,5", session.Result);
        Assert.Equal("DEG", session.AngleLabel);

        session.ToggleAngle();

        Assert.Equal("RAD", session.AngleLabel);
        Assert.Equal("-0,988031624093", session.Result);
    }

    [Fact]
    public void A_wrong_expression_shows_the_reason()
    {
        var session = new LinuxCalculatorSession();
        session.Insert("1/0");

        Assert.Null(session.Current);
        Assert.NotNull(session.Error);
        Assert.Contains("zéro", session.Error);
        Assert.Equal(session.Error, session.Result);
    }

    [Fact]
    public void Backspace_and_clear_edit_the_expression()
    {
        var session = new LinuxCalculatorSession();
        session.Insert("123");
        session.Backspace();
        Assert.Equal("12", session.Expression);

        session.Clear();
        Assert.Equal("", session.Expression);
        Assert.Equal("0", session.Result);
    }

    [Fact]
    public void A_history_entry_can_be_recalled()
    {
        var session = new LinuxCalculatorSession();
        session.Insert("3+4");
        session.Evaluate();
        session.Insert("99");

        session.Recall("3+4");

        Assert.Equal("3+4", session.Expression);
        Assert.Equal("7", session.Result);
    }

    [Fact]
    public void The_typing_replaces_the_session_expression()
    {
        var session = new LinuxCalculatorSession();
        session.SetExpression("2+2");

        Assert.Equal("2+2", session.Expression);
        Assert.Equal("4", session.Result);
    }
}
