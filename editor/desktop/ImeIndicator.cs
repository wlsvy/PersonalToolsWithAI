using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;

namespace EditorDesktop;

/// Draws a small '한' / 'A' right of the caret showing the OS input source. Avalonia has no API for the
/// input source, so ImeState asks the OS directly.
sealed class ImeIndicator : IBackgroundRenderer
{
    readonly TextArea _area;
    bool? _korean;

    public ImeIndicator(TextArea area)
    {
        _area = area;
        area.TextView.BackgroundRenderers.Add(this);
        area.Caret.PositionChanged += (_, _) => area.TextView.InvalidateLayer(Layer);
        // ponytail: polls because neither OS gives Avalonia a source-changed event; hook WM_IME_NOTIFY /
        // kTISNotifySelectedKeyboardInputSourceChanged if 150 ms lag shows.
        new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background, (_, _) => Refresh()).Start();
    }

    /// Raised with the new state (true = Korean) whenever it changes.
    public event Action<bool>? Changed;

    public KnownLayer Layer => KnownLayer.Caret;

    void Refresh()
    {
        var korean = ImeState.IsKorean(TopLevel.GetTopLevel(_area));
        if (korean == _korean) return;
        _korean = korean;
        _area.TextView.InvalidateLayer(Layer);
        if (korean is { } k) Changed?.Invoke(k);
    }

    public void Draw(TextView textView, DrawingContext context)
    {
        if (_korean is not { } korean || !_area.IsFocused) return;
        var caret = _area.Caret.CalculateCaretRectangle();
        var text = new FormattedText(korean ? "한" : "A", System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, Typeface.Default, Math.Max(9, _area.FontSize * 0.6), Brushes.White); // follows the editor font size
        var origin = new Point(caret.Right + 2 - textView.ScrollOffset.X, caret.Top - textView.ScrollOffset.Y);
        var box = new Rect(origin, new Size(text.Width + 4, text.Height));
        context.DrawRectangle(korean ? Brushes.SeaGreen : Brushes.SlateGray, null, box, 2, 2);
        context.DrawText(text, origin + new Point(2, 0));
    }
}

/// true = Korean (native) input, false = English, null = unknown on this OS.
static class ImeState
{
    public static bool? IsKorean(TopLevel? top)
    {
        if (OperatingSystem.IsWindows()) return top?.TryGetPlatformHandle()?.Handle is { } hwnd ? Windows(hwnd) : null;
        if (OperatingSystem.IsMacOS()) return Mac();
        return null;
    }

    // Windows: IMM32 conversion mode. No IME context (e.g. IME disabled by PhysicalImeOff) means English.
    const int ImeCmodeNative = 1;
    [DllImport("imm32.dll")] static extern IntPtr ImmGetContext(IntPtr hWnd);
    [DllImport("imm32.dll")] static extern bool ImmReleaseContext(IntPtr hWnd, IntPtr hIMC);
    [DllImport("imm32.dll")] static extern bool ImmGetConversionStatus(IntPtr hIMC, out int conversion, out int sentence);

    static bool Windows(IntPtr hwnd)
    {
        var himc = ImmGetContext(hwnd);
        if (himc == IntPtr.Zero) return false;
        try { return ImmGetConversionStatus(himc, out var mode, out _) && (mode & ImeCmodeNative) != 0; }
        finally { ImmReleaseContext(hwnd, himc); }
    }

    // macOS: current input source ID, e.g. com.apple.inputmethod.Korean.2SetKorean vs com.apple.keylayout.ABC.
    const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    [DllImport(Carbon)] static extern IntPtr TISCopyCurrentKeyboardInputSource();
    [DllImport(Carbon)] static extern IntPtr TISGetInputSourceProperty(IntPtr source, IntPtr key);
    [DllImport(CoreFoundation)] static extern void CFRelease(IntPtr cf);
    [DllImport(CoreFoundation)] [return: MarshalAs(UnmanagedType.U1)] static extern bool CFStringGetCString(IntPtr str, byte[] buffer, long size, uint encoding);
    static IntPtr _sourceIdKey;

    static bool? Mac()
    {
        if (_sourceIdKey == IntPtr.Zero)
            _sourceIdKey = Marshal.ReadIntPtr(NativeLibrary.GetExport(NativeLibrary.Load(Carbon), "kTISPropertyInputSourceID"));
        var source = TISCopyCurrentKeyboardInputSource();
        if (source == IntPtr.Zero) return null;
        try
        {
            var id = TISGetInputSourceProperty(source, _sourceIdKey);
            var buffer = new byte[256];
            if (id == IntPtr.Zero || !CFStringGetCString(id, buffer, buffer.Length, 0x08000100 /* UTF-8 */)) return null;
            // ponytail: matches Apple's Korean IMEs; third-party ones (e.g. Gureum) need their IDs added.
            return Encoding.UTF8.GetString(buffer).Contains("Korean", StringComparison.Ordinal);
        }
        finally { CFRelease(source); }
    }
}
