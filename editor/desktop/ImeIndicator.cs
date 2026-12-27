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
    static readonly Typeface BadgeTypeface = new("Pretendard, Apple SD Gothic Neo, Malgun Gothic, Segoe UI", weight: FontWeight.SemiBold);
    static readonly IBrush KoreanBrush = new SolidColorBrush(Color.Parse("#2E8B57"));
    static readonly IBrush EnglishBrush = new SolidColorBrush(Color.Parse("#64748B"));

    readonly TextArea _area;
    readonly DispatcherTimer _timer;
    bool? _korean;
    string? _lastSource;

    public ImeIndicator(TextArea area)
    {
        _area = area;
        area.TextView.BackgroundRenderers.Add(this);
        area.Caret.PositionChanged += (_, _) => area.TextView.InvalidateLayer(Layer);
        area.GotFocus += (_, _) =>
        {
            Refresh();
            area.TextView.InvalidateLayer(Layer);
        };
        area.LostFocus += (_, _) => area.TextView.InvalidateLayer(Layer);
        area.KeyUp += (_, _) => Refresh();
        area.TextInput += (_, _) => Refresh();
        ImeState.EnsureMacObserver(() => Dispatcher.UIThread.Post(Refresh, DispatcherPriority.Normal));
        // Normal priority (not Background) so continuous backdrop/glow timers cannot starve IME polling.
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Normal, (_, _) => Refresh());
        area.AttachedToVisualTree += (_, _) =>
        {
            Refresh();
            _timer.Start();
        };
        area.DetachedFromVisualTree += (_, _) => _timer.Stop();
        if (TopLevel.GetTopLevel(area) != null)
        {
            Refresh();
            _timer.Start();
        }
    }

    /// Raised with the new state (true = Korean) whenever it changes.
    public event Action<bool>? Changed;
    /// Raised with raw diagnostic info whenever the underlying OS input source ID string changes.
    public event Action<string>? SourceChanged;

    public KnownLayer Layer => KnownLayer.Caret;

    void Refresh()
    {
        var korean = ImeState.IsKorean(TopLevel.GetTopLevel(_area));
        var source = ImeState.LastSourceDebug;
        if (source != _lastSource)
        {
            _lastSource = source;
            if (source != null) SourceChanged?.Invoke(source);
        }
        if (korean == _korean) return;
        _korean = korean;
        _area.TextView.InvalidateLayer(Layer);
        if (korean is { } k) Changed?.Invoke(k);
    }

    public void Draw(TextView textView, DrawingContext context)
    {
        if (_korean is not { } korean || !_area.IsFocused || !textView.VisualLinesValid) return;
        var caret = _area.Caret.CalculateCaretRectangle();
        if (caret.Height <= 0) return;
        var fontSize = Math.Max(9, _area.FontSize * 0.6);
        var text = new FormattedText(korean ? "한" : "A", System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, BadgeTypeface, fontSize, Brushes.White);
        const double padX = 4, padY = 1;
        var boxW = text.Width + padX * 2;
        var boxH = text.Height + padY * 2;
        var origin = new Point(
            caret.Right + 3 - textView.ScrollOffset.X,
            caret.Top - textView.ScrollOffset.Y + (caret.Height - boxH) / 2);
        var box = new Rect(origin, new Size(boxW, boxH));
        context.DrawRectangle(korean ? KoreanBrush : EnglishBrush, null, box, 3, 3);
        context.DrawText(text, origin + new Point(padX, padY));
    }
}

/// true = Korean (native) input, false = English, null = unknown on this OS.
static class ImeState
{
    public static string? LastSourceDebug { get; private set; }

    public static bool? IsKorean(TopLevel? top)
    {
        if (OperatingSystem.IsWindows()) return top?.TryGetPlatformHandle()?.Handle is { } hwnd ? Windows(hwnd) : null;
        if (OperatingSystem.IsMacOS()) return Mac();
        return null;
    }

    public static void EnsureMacObserver(Action onChanged)
    {
        if (!OperatingSystem.IsMacOS()) return;
        _macObserverCallback = onChanged;
        if (_macObserverRegistered) return;
        _macObserverRegistered = true;
        try
        {
            var carbon = NativeLibrary.Load(Carbon);
            var notifyName = Marshal.ReadIntPtr(NativeLibrary.GetExport(carbon, "kTISNotifySelectedKeyboardInputSourceChanged"));
            var center = CFNotificationCenterGetDistributedCenter();
            if (center != IntPtr.Zero && notifyName != IntPtr.Zero)
                CFNotificationCenterAddObserver(center, IntPtr.Zero, OnTisSourceChanged, notifyName, IntPtr.Zero, 4 /* DeliverImmediately */);
        }
        catch (Exception) { }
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

    // macOS: prefer AppKit's live NSTextInputContext.selectedKeyboardInputSource (avoids stale Carbon cache),
    // falling back to Carbon TISCopyCurrentKeyboardInputSource when no input context is active.
    const string ObjC = "/usr/lib/libobjc.dylib";
    const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    [DllImport(ObjC)] static extern nint objc_getClass(string name);
    [DllImport(ObjC)] static extern nint sel_registerName(string name);
    [DllImport(ObjC)] static extern nint objc_msgSend(nint receiver, nint sel);
    [DllImport(Carbon)] static extern IntPtr TISCopyCurrentKeyboardInputSource();
    [DllImport(Carbon)] static extern IntPtr TISGetInputSourceProperty(IntPtr source, IntPtr key);
    [DllImport(CoreFoundation)] static extern void CFRelease(IntPtr cf);
    [DllImport(CoreFoundation)] [return: MarshalAs(UnmanagedType.U1)] static extern bool CFStringGetCString(IntPtr str, byte[] buffer, long size, uint encoding);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void CFNotificationCallback(IntPtr center, IntPtr observer, IntPtr name, IntPtr obj, IntPtr userInfo);
    [DllImport(CoreFoundation)] static extern IntPtr CFNotificationCenterGetDistributedCenter();
    [DllImport(CoreFoundation)] static extern void CFNotificationCenterAddObserver(IntPtr center, IntPtr observer, CFNotificationCallback callback, IntPtr name, IntPtr obj, long suspensionBehavior);
    static readonly CFNotificationCallback OnTisSourceChanged = (_, _, _, _, _) => _macObserverCallback?.Invoke();
    static Action? _macObserverCallback;
    static bool _macObserverRegistered;
    static IntPtr _sourceIdKey;
    static nint _textInputContextClass, _selCurrentContext, _selSelectedSource, _selUtf8String;

    static string? MacInputSourceIdFromAppKit()
    {
        if (_textInputContextClass == 0)
        {
            _textInputContextClass = objc_getClass("NSTextInputContext");
            _selCurrentContext = sel_registerName("currentInputContext");
            _selSelectedSource = sel_registerName("selectedKeyboardInputSource");
            _selUtf8String = sel_registerName("UTF8String");
        }
        if (_textInputContextClass == 0) return null;
        var ctx = objc_msgSend(_textInputContextClass, _selCurrentContext);
        if (ctx == 0) return null;
        var nsStr = objc_msgSend(ctx, _selSelectedSource);
        if (nsStr == 0) return null;
        var cStr = objc_msgSend(nsStr, _selUtf8String);
        return cStr == 0 ? null : Marshal.PtrToStringUTF8(cStr);
    }

    static string? MacInputSourceIdFromCarbon()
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
            var len = Array.IndexOf(buffer, (byte)0);
            return Encoding.UTF8.GetString(buffer, 0, len >= 0 ? len : buffer.Length);
        }
        finally { CFRelease(source); }
    }

    static bool? Mac()
    {
        var appkit = MacInputSourceIdFromAppKit();
        var carbon = MacInputSourceIdFromCarbon();
        LastSourceDebug = $"appkit={appkit ?? "∅"} carbon={carbon ?? "∅"}";
        // Prefer Carbon after distributed notification is active, or AppKit when Carbon is empty.
        var idStr = carbon ?? appkit;
        if (string.IsNullOrEmpty(idStr)) return null;
        return IsMacKoreanInputSource(idStr);
    }

    internal static bool IsMacKoreanInputSource(string idStr) =>
        idStr.Contains("Korean", StringComparison.OrdinalIgnoreCase)
        || idStr.Contains("Hangul", StringComparison.OrdinalIgnoreCase)
        || idStr.Contains("Hangeul", StringComparison.OrdinalIgnoreCase)
        // Gureum IME: Korean layouts are org.youknowone.inputmethod.Gureum.han2 / .han3* (not .qwerty / .system).
        || (idStr.Contains("Gureum", StringComparison.OrdinalIgnoreCase)
            && idStr.Contains(".han", StringComparison.OrdinalIgnoreCase));
}
