using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using GcalDesktop;

namespace RssDesktop;

/// Google page (gcal/desktop) inside the rss window: header toggle or G swaps it with the reading area.
partial class MainWindow
{
    GooglePage? Google => GoogleHost.Child as GooglePage;

    void OnGoogleToggled(object? sender, RoutedEventArgs e)
    {
        var on = GoogleToggle.IsChecked == true;
        // Created on first open: the page signs in as soon as it is attached.
        if (on) GoogleHost.Child ??= new GooglePage { OpenLink = url => _ = OpenLink(new Uri(url)) };
        GoogleHost.IsVisible = on;
        ReadingArea.IsVisible = !on;
    }

    /// G toggles the page; while it is shown every key goes to it (rss's j/k etc. would act on the hidden list).
    bool GoogleShortcut(KeyEventArgs e)
    {
        if (e.KeySymbol == "G")
        {
            GoogleToggle.IsChecked = GoogleToggle.IsChecked != true;
            return true;
        }
        if (!GoogleHost.IsVisible) return false;
        var key = e.Key switch { Key.F1 => "F1", Key.Escape => "Esc", _ => e.KeySymbol };
        if (key != null) Google?.HandleKey(key);
        return true;
    }
}
