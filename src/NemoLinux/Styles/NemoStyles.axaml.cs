using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace NemoLinux;

/// <summary>Thème visuel de Nemo Linux, aligné sur la version web (palette, typographie, cartes).</summary>
internal sealed partial class NemoStyles : Styles
{
    public NemoStyles()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
