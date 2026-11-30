using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace WzSync.App;

/// <summary>The small question and notice windows (WPF's MessageBox did this before), in the Steel look.</summary>
internal static class Dialogs
{
    /// <summary>Test seam: when set, dialogs are answered by this instead of being shown.</summary>
    internal static Func<string, bool>? Answer;

    internal static Task InformAsync(Window owner, string message) => ShowAsync(owner, "Wars & Zombies Sync", message, "OK", null);

    internal static Task<bool> AskAsync(Window owner, string title, string message, string yes = "Yes", string no = "No") =>
        ShowAsync(owner, title, message, yes, no);

    private static async Task<bool> ShowAsync(Window owner, string title, string message, string yes, string? no)
    {
        if (Answer is { } answer) return answer(message);
        var result = false;
        var dialog = new Window
        {
            Title = title, Icon = owner.Icon, Width = 460, SizeToContent = SizeToContent.Height, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Background = owner.FindResource("Paper") as IBrush, FontFamily = owner.FontFamily, FontSize = 13
        };
        var yesButton = new Button { Content = yes, MinWidth = 100, IsDefault = true };
        yesButton.Classes.Add("primary");
        yesButton.Click += (_, _) => { result = true; dialog.Close(); };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 10 };
        if (no != null)
        {
            var noButton = new Button { Content = no, MinWidth = 100, IsCancel = true };
            noButton.Click += (_, _) => dialog.Close();
            buttons.Children.Add(noButton);
        }
        buttons.Children.Add(yesButton);
        var layout = new StackPanel { Margin = new Thickness(24, 20), Spacing = 18 };
        layout.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = owner.FindResource("Ink") as IBrush });
        layout.Children.Add(buttons);
        dialog.Content = layout;
        await dialog.ShowDialog(owner);
        return result;
    }
}
