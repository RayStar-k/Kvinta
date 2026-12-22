using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using static Kvinta.Desktop.Controls.Ui;

namespace Kvinta.Desktop.Views;

internal sealed class StudioDialog : Window
{
    private readonly ContentControl _body = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly StackPanel _footer = Row(9);
    internal TextBlock Error { get; } = Paragraph("");
    public StudioDialog(string title, double width, double? height = null)
    {
        Title = title + " · Квинта";
        Width = width;
        CanResize = height.HasValue;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        if (height.HasValue)
        {
            Height = height.Value;
            MinHeight = 340;
            MinWidth = Math.Min(460, width);
        }
        else SizeToContent = SizeToContent.Height;
        Error.Foreground = Brush("Danger");
        Error.IsVisible = false;
        _footer.HorizontalAlignment = HorizontalAlignment.Right;
        var heading = Text(title, 22, Brush("Ink"), FontWeight.SemiBold);
        Content = new Grid
        {
            Margin = new Thickness(24, 21, 24, 22),
            RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto"),
            RowSpacing = 13,
            Children = { heading, _body.At(0, 1), Error.At(0, 2), _footer.At(0, 3) }
        };
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Close();
        }, RoutingStrategies.Tunnel);
    }

    internal void ShowError(string message)
    {
        Error.Text = message;
        Error.IsVisible = true;
    }

    internal void Compose(Control body, params Button[] actions)
    {
        _body.Content = body;
        var dismiss = Button(actions.Length == 0 ? "Закрыть" : "Отмена", Close, "Закрыть  ·  Esc", "box");
        _footer.Children.Add(dismiss);
        foreach (var action in actions) _footer.Children.Add(action);
        // The global focus manager may still point at the owner's button here.
        // Dialogs with an input field focus it in their own Opened handler.
        Opened += (_, _) => dismiss.Focus();
    }
}
