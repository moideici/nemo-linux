using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using NemoPc.Core.Ai;

namespace NemoLinux;

internal sealed class LinuxJacobFileEditApprover(Func<Window?> owner) : IPhibyApprover
{
    public async Task<bool> ApproveAsync(FileEditRequest request, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return false;
        if (Dispatcher.UIThread.CheckAccess()) return await ShowApprovalAsync(request, ct);

        return await Dispatcher.UIThread.InvokeAsync(() => ShowApprovalAsync(request, ct));
    }

    private async Task<bool> ShowApprovalAsync(FileEditRequest request, CancellationToken ct)
    {
        var parent = owner();
        if (parent is null || ct.IsCancellationRequested) return false;

        var dialog = new Window
        {
            Title = "Autoriser cette modification ?",
            Width = 620,
            Height = 480,
            MinWidth = 420,
            MinHeight = 340,
            CanResize = true,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var content = new StackPanel { Margin = new Thickness(18), Spacing = 12 };
        content.Children.Add(new TextBlock
        {
            Text = $"{request.Kind} : {request.Path}",
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        });
        content.Children.Add(new TextBlock
        {
            Text = "Vérifie le contenu ci-dessous. Rien ne sera écrit sans ton accord; chaque modification demande une nouvelle confirmation.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        });
        content.Children.Add(new ScrollViewer
        {
            Content = new TextBlock { Text = request.Preview, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        });

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };
        var reject = new Button { Content = "Refuser" };
        var approve = new Button { Content = "Autoriser cette fois" };
        reject.Click += (_, _) => dialog.Close(false);
        approve.Click += (_, _) => dialog.Close(true);
        buttons.Children.Add(reject);
        buttons.Children.Add(approve);
        content.Children.Add(buttons);
        dialog.Content = content;

        using var registration = ct.Register(() => Dispatcher.UIThread.Post(() =>
        {
            if (dialog.IsVisible) dialog.Close(false);
        }));
        return await dialog.ShowDialog<bool>(parent) == true;
    }
}
