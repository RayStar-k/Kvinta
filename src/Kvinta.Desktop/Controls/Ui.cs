using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Lucide.Avalonia;
using Kvinta.Core.Composition;
using Icon = Lucide.Avalonia.LucideIconKind;

namespace Kvinta.Desktop.Controls;

internal static class Ui
{
    internal static bool Dark => Application.Current?.ActualThemeVariant == ThemeVariant.Dark;

    public static ISolidColorBrush Brush(string name)
    {
        var app = Application.Current!;
        return app.TryGetResource(name, app.ActualThemeVariant, out var value) && value is ISolidColorBrush brush
            ? brush : throw new InvalidOperationException($"Не найден цвет {name}.");
    }

    // One colour per pitch class, independent of the key and accidental used to display the note.
    private static readonly Color[] Hues = new[]
    {
        "#70E8C6", "#FF9382", "#98AEFF", "#F8C668", "#E39CF4", "#B6E47A",
        "#FF899C", "#76CAFA", "#FFA574", "#B9A1FF", "#E4DF70", "#F297C2"
    }.Select(Color.Parse).ToArray();

    public static IBrush Hue(int root, double strength = 1) =>
        Mix(Brush("Canvas").Color, Hues[root], strength);

    public static IBrush Tone(int root) =>
        Dark ? Hue(root) : Mix(Color.Parse("#0D1824"), Hues[root], .37);

    public static SolidColorBrush Mix(Color background, Color foreground, double weight)
    {
        byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * weight);
        return new SolidColorBrush(Color.FromRgb(Channel(background.R, foreground.R),
            Channel(background.G, foreground.G), Channel(background.B, foreground.B)));
    }

    internal static Color HueColor(int root) => Hues[root];

    public static LucideIcon Glyph(Icon kind, double size = 18, IBrush? ink = null)
    {
        var icon = new LucideIcon
        {
            Kind = kind,
            Size = size,
            StrokeWidth = 1.8,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (ink != null) icon.Foreground = ink;
        return icon;
    }

    public static TextBlock Text(string text, double size = 14, IBrush? ink = null, FontWeight? weight = null)
    {
        var label = new TextBlock { Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
        if (ink != null) label.Foreground = ink;
        if (weight.HasValue) label.FontWeight = weight.Value;
        return label;
    }

    public static TextBlock Paragraph(string text, double size = 14)
    {
        var label = Text(text, size, Brush("Body"));
        label.TextWrapping = TextWrapping.Wrap;
        label.LineHeight = size * 1.48;
        return label;
    }

    public static StackPanel Row(double gap, params Control[] children) => Group(Orientation.Horizontal, gap, children);
    public static StackPanel Column(double gap, params Control[] children) => Group(Orientation.Vertical, gap, children);

    private static StackPanel Group(Orientation direction, double gap, Control[] children)
    {
        var panel = new StackPanel { Orientation = direction, Spacing = gap, VerticalAlignment = VerticalAlignment.Center };
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }

    public static T At<T>(this T control, int column, int row = 0) where T : Control
    {
        Grid.SetColumn(control, column);
        Grid.SetRow(control, row);
        return control;
    }

    public static Border Divider() => new()
    {
        Width = 1,
        Height = 22,
        Background = Brush("Line"),
        Margin = new Thickness(5, 0)
    };

    public static void Hint(Control control, string message)
    {
        AutomationProperties.SetName(control, message);
        ToolTip.SetTip(control, message);
    }

    public static Button Button(object content, Action click, string hint, string? style = null)
    {
        var button = new Button { Content = content, Classes = { "tool" } };
        if (style != null) button.Classes.Add(style);
        Hint(button, hint);
        button.Click += (_, _) => click();
        return button;
    }

    public static Button IconButton(Icon icon, Action click, string hint, double size = 18) =>
        Button(Glyph(icon, size), click, hint, "icon");

    public static Button LabelButton(Icon icon, string label, Action click, string hint, string? style = null) =>
        Button(Row(8, Glyph(icon), Text(label, 14, weight: FontWeight.Medium)), click, hint, style);

    public static MenuItem MenuItem(string label, Action action, Icon? icon = null)
    {
        var item = new MenuItem { Header = label };
        if (icon != null) item.Icon = Glyph(icon.Value, 16);
        item.Click += (_, _) => action();
        return item;
    }

    public static string InstrumentName(Instrument instrument) => instrument switch
    {
        Instrument.Electric => "Электропиано",
        Instrument.Guitar => "Гитара",
        Instrument.Pad => "Синтезатор",
        _ => "Пианино"
    };

    public static string Pretty(string text) => text.Replace("#", "♯", StringComparison.Ordinal)
        .Replace("b", "♭", StringComparison.Ordinal);

    public static string Clock(TimeSpan time) => $"{(int)time.TotalMinutes}:{time.Seconds:D2}";
}
