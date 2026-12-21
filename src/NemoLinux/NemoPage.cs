using Avalonia;
using Avalonia.Controls;

namespace NemoLinux;

/// <summary>Colonne de contenu lisible, centrée et limitée en largeur, comme la page web de Nemo.</summary>
internal sealed class NemoPage : Decorator
{
    public static readonly StyledProperty<double> PageMaxWidthProperty =
        AvaloniaProperty.Register<NemoPage, double>(nameof(PageMaxWidth), 1120);

    public double PageMaxWidth
    {
        get => GetValue(PageMaxWidthProperty);
        set => SetValue(PageMaxWidthProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var pageWidth = double.IsInfinity(availableSize.Width) ? PageMaxWidth : Math.Min(availableSize.Width, PageMaxWidth);
        var childWidth = Math.Max(0, pageWidth - Padding.Left - Padding.Right);
        Child?.Measure(new Size(childWidth, double.PositiveInfinity));
        var height = (Child?.DesiredSize.Height ?? 0) + Padding.Top + Padding.Bottom;
        return new Size(pageWidth, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var pageWidth = Math.Min(finalSize.Width, PageMaxWidth);
        var left = (finalSize.Width - pageWidth) / 2 + Padding.Left;
        if (Child is { } child)
        {
            child.Arrange(new Rect(left, Padding.Top, Math.Max(0, pageWidth - Padding.Left - Padding.Right), child.DesiredSize.Height));
        }
        return finalSize;
    }
}
