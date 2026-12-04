using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using NemoPc.Core.Ai;

namespace NemoLinux;

/// <summary>
/// La calculatrice de Phiby (Ctrl+K ou Alt+K dans le panneau) : une petite fenêtre posée à côté, qui se cache sur Échap.
/// Le calcul est celui de <see cref="PhibyCalculator"/> (analyseur sûr, jamais d'eval) ; la saisie au clavier marche comme les boutons.
/// </summary>
internal sealed class LinuxCalculatorWindow : Window
{
    private readonly LinuxCalculatorSession _session;
    private readonly TextBox _input = new();
    private readonly TextBlock _result = new();
    private readonly TextBlock _memoryBadge = new();
    private readonly Button _angle;
    private readonly StackPanel _history = new() { Spacing = 2 };
    private bool _syncing;

    public LinuxCalculatorWindow(LinuxCalculatorSession session)
    {
        _session = session;
        Title = "Calculatrice · Nemo";
        Width = 340;
        Height = 600;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _angle = Key("DEG", () => _session.ToggleAngle());

        var root = new StackPanel { Margin = new Thickness(12, 10, 12, 12), Spacing = 6 };
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        header.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        var title = new TextBlock { Text = "Calculatrice", FontWeight = FontWeight.SemiBold };
        Grid.SetColumn(title, 0);
        header.Children.Add(title);
        _memoryBadge.FontSize = 13;
        _memoryBadge.Foreground = Brushes.Gray;
        Grid.SetColumn(_memoryBadge, 1);
        header.Children.Add(_memoryBadge);
        root.Children.Add(header);

        _input.FontSize = 20;
        _input.FontFamily = new FontFamily("monospace");
        _input.TextAlignment = TextAlignment.Right;
        _input.TextChanged += (_, _) =>
        {
            if (_syncing) return;
            _session.SetExpression(_input.Text);
            Render();
        };
        _input.PropertyChanged += (_, change) =>
        {
            if (change.Property == TextBox.CaretIndexProperty) _session.SetCaret(_input.CaretIndex);
        };
        _input.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                e.Handled = true;
                Evaluate();
            }
            else if (e.Key == Avalonia.Input.Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };
        root.Children.Add(LinuxAccessibility.Name(_input, "Expression à calculer"));

        var resultRow = new Grid();
        resultRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        resultRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        var copy = Key("Copier", Copy);
        Grid.SetColumn(copy, 0);
        resultRow.Children.Add(copy);
        _result.FontSize = 26;
        _result.FontWeight = FontWeight.Bold;
        _result.TextAlignment = TextAlignment.Right;
        _result.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(_result, 1);
        resultRow.Children.Add(_result);
        root.Children.Add(resultRow);

        root.Children.Add(new UniformGrid
        {
            Columns = 5,
            Children =
            {
                Key("MC", () => _session.ClearMemory()),
                Key("MR", () => _session.RecallMemory()),
                Key("M+", () => _session.AddToMemory()),
                Key("M−", () => _session.SubtractFromMemory()),
                _angle,
                Key("sin", () => _session.Insert("sin(")),
                Key("cos", () => _session.Insert("cos(")),
                Key("tan", () => _session.Insert("tan(")),
                Key("ln", () => _session.Insert("ln(")),
                Key("log", () => _session.Insert("log(")),
                Key("π", () => _session.Insert("π")),
                Key("e", () => _session.Insert("e")),
                Key("√", () => _session.Insert("√(")),
                Key("xʸ", () => _session.Insert("^")),
                Key("%", () => _session.Insert("%")),
                Key("(", () => _session.Insert("(")),
                Key(")", () => _session.Insert(")")),
                Key("n!", () => _session.Insert("!")),
                Key("⌫", () => _session.Backspace()),
                Key("C", () => _session.Clear())
            }
        });

        root.Children.Add(new UniformGrid
        {
            Columns = 4,
            Children =
            {
                Key("7", () => _session.Insert("7")),
                Key("8", () => _session.Insert("8")),
                Key("9", () => _session.Insert("9")),
                Key("÷", () => _session.Insert("÷")),
                Key("4", () => _session.Insert("4")),
                Key("5", () => _session.Insert("5")),
                Key("6", () => _session.Insert("6")),
                Key("×", () => _session.Insert("×")),
                Key("1", () => _session.Insert("1")),
                Key("2", () => _session.Insert("2")),
                Key("3", () => _session.Insert("3")),
                Key("−", () => _session.Insert("−")),
                Key("0", () => _session.Insert("0")),
                Key(",", () => _session.Insert(",")),
                Equal(),
                Key("+", () => _session.Insert("+"))
            }
        });

        root.Children.Add(new TextBlock { Text = "Historique", FontWeight = FontWeight.SemiBold });
        root.Children.Add(_history);
        Content = new Border { BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray, Child = root };

        Opened += (_, _) => _input.Focus();
        Render();
    }

    private Button Equal()
    {
        var button = Key("=", Evaluate);
        button.Classes.Add("accent");
        return button;
    }

    private Button Key(string text, Action action)
    {
        var button = new Button
        {
            Content = text,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(0, 5, 0, 6),
            Margin = new Thickness(0)
        };
        button.Click += (_, _) =>
        {
            action();
            SyncFromSession();
            _input.Focus();
        };
        return button;
    }

    private void Evaluate()
    {
        _session.Evaluate();
        SyncFromSession();
    }

    private void Copy()
    {
        if (_session.Current is not { } value) return;
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
                clipboard.SetTextAsync(PhibyCalculator.Format(value));
        }
        catch (Exception ex)
        {
            LinuxDiagnosticLog.RecordFault("desktop", ex);
        }
    }

    /// <summary>Le champ suit la session (après un bouton, « = », ou un rappel d'historique).</summary>
    private void SyncFromSession()
    {
        _syncing = true;
        _input.Text = _session.Expression;
        _input.CaretIndex = Math.Clamp(_session.Caret, 0, _session.Expression.Length);
        _syncing = false;
        Render();
    }

    private void Render()
    {
        _result.Text = _session.Result;
        _memoryBadge.Text = _session.MemoryBadge;
        _angle.Content = _session.AngleLabel;
        _history.Children.Clear();
        if (_session.History.Count == 0)
            _history.Children.Add(new TextBlock { Text = "Rien pour l’instant.", FontSize = 12, Foreground = Brushes.Gray });
        foreach (var (expression, value) in _session.History)
        {
            var recalled = expression;
            var line = new Button
            {
                Content = new TextBlock
                {
                    Text = $"{expression} = {PhibyCalculator.Format(value)}",
                    FontFamily = new FontFamily("monospace"),
                    FontSize = 12,
                    TextTrimming = TextTrimming.CharacterEllipsis
                },
                HorizontalContentAlignment = HorizontalAlignment.Right
            };
            line.Click += (_, _) =>
            {
                _session.Recall(recalled);
                SyncFromSession();
                _input.Focus();
            };
            _history.Children.Add(line);
        }
    }
}
