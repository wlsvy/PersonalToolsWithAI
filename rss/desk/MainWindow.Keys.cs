using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace RssDesktop;

partial class MainWindow
{
    // Keys and the ? help line come from Commands (MainWindow.Commands.cs): the rss_sample nvim plugin's keymaps plus vim-style j/k/y.
    string? _keyPrefix;

    // hop: label, sentence range in EntryBody.Text, the label's mark on HopLayer. null = not hopping.
    List<(string Label, int Start, int Length, Border Mark)>? _hop;
    string _hopTyped = "";

    void StartHop()
    {
        if (!Reader.IsVisible || EntryBody.TextLayout is not { } layout) return;
        var height = BodyScroll.Bounds.Height;
        var visible = Hop.Sentences(EntryBody.Text ?? "")
            .Select(s => (s.Start, s.Length, At: EntryBody.TranslatePoint(layout.HitTestTextPosition(s.Start).TopLeft, BodyScroll)))
            .Where(t => t.At is { Y: >= 0 } p && p.Y < height)
            .ToList();
        if (visible.Count == 0) return;
        var labels = Hop.Labels(visible.Count);
        _hop = visible.Select((t, i) =>
        {
            var mark = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#FDE047")),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(3, 0),
                Child = new TextBlock { Text = labels[i].ToUpperInvariant(), FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Brushes.Black },
            };
            Canvas.SetLeft(mark, Math.Max(0, t.At!.Value.X - 2));
            Canvas.SetTop(mark, Math.Max(0, t.At!.Value.Y - 2));
            HopLayer.Children.Add(mark);
            return (labels[i], t.Start, t.Length, mark);
        }).ToList();
        _hopTyped = "";
    }

    void EndHop()
    {
        _hop = null;
        HopLayer.Children.Clear();
    }

    /// Keys while hopping: A–Z by physical key (works with the Korean IME on), Backspace, Esc cancels.
    void HopKey(KeyEventArgs e)
    {
        if (e.Key is >= Key.A and <= Key.Z) _hopTyped += (char)('a' + (e.Key - Key.A));
        else if (e.Key == Key.Back && _hopTyped != "") _hopTyped = _hopTyped[..^1];
        else if (e.Key is Key.LeftShift or Key.RightShift) return;
        else { EndHop(); return; }
        var hop = _hop!;
        if (hop.FirstOrDefault(h => h.Label == _hopTyped) is { Mark: not null } hit)
        {
            EndHop();
            EntryBody.Focus();
            EntryBody.SelectionStart = hit.Start;
            EntryBody.SelectionEnd = hit.Start + hit.Length;
            _ = CopyText(EntryBody.Text!.Substring(hit.Start, hit.Length), "문장");
            return;
        }
        var any = false;
        foreach (var h in hop) any |= h.Mark.IsVisible = h.Label.StartsWith(_hopTyped, StringComparison.Ordinal);
        if (!any) EndHop();
    }

    /// Single-key shortcuts (and the two-key gx / ]p / y*), ignored while typing in a text box.
    void OnShortcut(object? sender, KeyEventArgs e)
    {
        LookupKeyDown(e);
        if (_hop != null)
        {
            HopKey(e);
            e.Handled = true;
            return;
        }
        if (GoogleShortcut(e))
        {
            e.Handled = true;
            return;
        }
        if (PaletteGesture.Matches(e) && _tab == 0) // RSS commands only; other tabs are Google pages
        {
            OpenPalette();
            e.Handled = true;
            return;
        }
        if (e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift) || FocusManager?.GetFocusedElement() is TextBox) return;
        if (e.Key == Key.Escape && SummaryView.IsVisible)
        {
            ShowAiPanel(false);
            e.Handled = true;
            return;
        }
        if (RunShortcut(ShiftedSymbol(e))) e.Handled = true;
    }
}
