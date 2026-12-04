using NemoPc.Core.Ai;

namespace NemoLinux;

/// <summary>
/// L'état de la calculatrice de Phiby : le calcul lui-même vient de <see cref="PhibyCalculator"/> (analyseur sûr, jamais d'eval) ;
/// cette classe ne garde que la mémoire, l'historique, l'angle et le champ en cours. Pure : testable sans fenêtre.
/// </summary>
internal sealed class LinuxCalculatorSession
{
    public const int HistoryMax = 4;

    private readonly List<(string Expression, double Value)> _history = [];
    private bool _justEvaluated;

    public string Expression { get; private set; } = "";

    public int Caret { get; private set; }

    public bool Degrees { get; private set; } = true;

    public double Memory { get; private set; }

    public double Answer { get; private set; }

    /// <summary>La valeur calculée à partir du champ, ou null si l'expression est vide ou fausse.</summary>
    public double? Current { get; private set; }

    public string Result { get; private set; } = "0";

    public string? Error { get; private set; }

    public string AngleLabel => Degrees ? "DEG" : "RAD";

    public string MemoryBadge => Memory == 0 ? "" : "M = " + PhibyCalculator.Format(Memory);

    public IReadOnlyList<(string Expression, double Value)> History => _history;

    public void SetExpression(string? text)
    {
        Expression = text ?? "";
        Caret = Expression.Length;
        _justEvaluated = false;
        Update();
    }

    public void SetCaret(int caret) => Caret = Math.Clamp(caret, 0, Expression.Length);

    /// <summary>Un chiffre juste après « = » repart à zéro ; un opérateur continue sur le résultat.</summary>
    public void Insert(string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (_justEvaluated && !"+-−×÷*^%!".Contains(text[0]))
        {
            Expression = "";
            Caret = 0;
        }
        _justEvaluated = false;
        var at = Math.Clamp(Caret, 0, Expression.Length);
        Expression = Expression.Remove(at, 0).Insert(at, text);
        Caret = at + text.Length;
        Update();
    }

    public void Backspace()
    {
        _justEvaluated = false;
        if (Caret > 0)
        {
            Expression = Expression.Remove(Caret - 1, 1);
            Caret--;
        }
        Update();
    }

    public void Clear()
    {
        _justEvaluated = false;
        Expression = "";
        Caret = 0;
        Update();
    }

    /// <summary>Calcule l'expression : le résultat devient la mémoire de « ans » et rejoint l'historique.</summary>
    public void Evaluate()
    {
        var expression = Expression.Trim();
        if (expression.Length == 0) return;
        var computed = PhibyCalculator.Evaluate(expression, Degrees, Answer);
        if (!computed.Ok)
        {
            Error = computed.Error;
            Result = computed.Error;
            Current = null;
            return;
        }
        Answer = computed.Value;
        _history.Insert(0, (expression, computed.Value));
        if (_history.Count > HistoryMax) _history.RemoveAt(_history.Count - 1);
        Expression = PhibyCalculator.Format(computed.Value).Replace("E+", "e").Replace("E-", "e-");
        Caret = Expression.Length;
        _justEvaluated = true;
        Update();
    }

    public void ToggleAngle()
    {
        Degrees = !Degrees;
        Update();
    }

    /// <summary>Ajoute la valeur courante à la mémoire ; le champ repart à zéro pour le calcul suivant.</summary>
    public void AddToMemory()
    {
        if (Current is not { } value) return;
        Memory += value;
        Clear();
    }

    /// <summary>Retire la valeur courante de la mémoire ; le champ repart à zéro pour le calcul suivant.</summary>
    public void SubtractFromMemory()
    {
        if (Current is not { } value) return;
        Memory -= value;
        Clear();
    }

    public void ClearMemory()
    {
        Memory = 0;
        Update();
    }

    /// <summary>Rappelle la mémoire : elle remplace le contenu du champ.</summary>
    public void RecallMemory() => Recall(PhibyCalculator.Format(Memory));

    /// <summary>Reprend un calcul de l'historique.</summary>
    public void Recall(string expression)
    {
        Expression = expression;
        Caret = expression.Length;
        _justEvaluated = false;
        Update();
    }

    public void Update()
    {
        if (Expression.Trim().Length == 0)
        {
            Current = null;
            Error = null;
            Result = "0";
            return;
        }
        var computed = PhibyCalculator.Evaluate(Expression, Degrees, Answer);
        Current = computed.Ok ? computed.Value : null;
        Error = computed.Ok ? null : computed.Error;
        Result = computed.Ok ? PhibyCalculator.Format(computed.Value) : computed.Error;
    }
}
