using Avalonia.Controls;

namespace GcalDesktop;

/// One guide line; IsHeader rows are section titles (Desc only).
public sealed record ShortcutRow(string Keys, string Desc, bool IsHeader = false);

public partial class ShortcutGuide : UserControl
{
    public ShortcutGuide() => InitializeComponent();

    public IEnumerable<ShortcutRow> Rows { set => List.ItemsSource = value; }
}
