using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Themes.Fluent;

namespace GcalDesktop;

public sealed class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://GcalDesktop"))
        {
            Source = new Uri("avares://Avalonia.Controls.ColorPicker/Themes/Fluent/Fluent.xaml"),
        });
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // OS acrylic/mica like rss/desktop with the weather scene off; plain background when unsupported.
        TransparencyLevelHint = [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur];
        PlainLayer.IsVisible = ActualTransparencyLevel == WindowTransparencyLevel.None;
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
        InitBackdrop();
        Page.BackdropAction = () => BackdropCard.IsVisible = !BackdropCard.IsVisible;
    }

    /// Same rule as rss/desktop OnShortcut: no Ctrl/Alt, not while typing in a TextBox.
    void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift) || FocusManager?.GetFocusedElement() is TextBox) return;
        if (e.Key == Key.Escape && BackdropCard.IsVisible)
        {
            OnBackdropClose(null, e);
            e.Handled = true;
            return;
        }
        var key = e.Key switch { Key.F1 => "F1", Key.Escape => "Esc", _ => e.KeySymbol };
        if (key != null && Page.HandleKey(key)) e.Handled = true;
    }
}

static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace().StartWithClassicDesktopLifetime(args);
}
