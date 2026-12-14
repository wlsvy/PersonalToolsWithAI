using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace EditorDesktop;

// Copied from rss/desk/MacAppIcon.cs (editor shares no code with rss); only the asset URI differs.

/// macOS Dock and Cmd+Tab show the process icon, not Window.Icon; under `dotnet run` that is dotnet's, so set it at runtime.
/// Elsewhere Window.Icon already covers the taskbar and Alt+Tab, and libobjc is never loaded (DllImport binds on first call).
static class MacAppIcon
{
    const string ObjC = "/usr/lib/libobjc.dylib";

    /// Call on the UI thread (AppKit's main thread).
    public static void Apply()
    {
        if (!OperatingSystem.IsMacOS()) return;
        using var asset = AssetLoader.Open(new Uri("avares://editor-desktop/Assets/icon.png"));
        using var buffer = new MemoryStream();
        asset.CopyTo(buffer);
        var bytes = buffer.ToArray();
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            // NSData copies the bytes, so the pin only has to outlive this call.
            var data = Send(Class("NSData"), Sel("dataWithBytes:length:"), pin.AddrOfPinnedObject(), bytes.Length);
            var image = Send(Send(Class("NSImage"), Sel("alloc")), Sel("initWithData:"), data);
            Send(Send(Class("NSApplication"), Sel("sharedApplication")), Sel("setApplicationIconImage:"), image);
        }
        finally
        {
            pin.Free();
        }
    }

    static nint Class(string name) => objc_getClass(name);
    static nint Sel(string name) => sel_registerName(name);
    static nint Send(nint receiver, nint sel) => objc_msgSend(receiver, sel);
    static nint Send(nint receiver, nint sel, nint arg) => objc_msgSend(receiver, sel, arg);
    static nint Send(nint receiver, nint sel, nint a, nint b) => objc_msgSend(receiver, sel, a, b);

    [DllImport(ObjC)] static extern nint objc_getClass(string name);
    [DllImport(ObjC)] static extern nint sel_registerName(string name);
    [DllImport(ObjC)] static extern nint objc_msgSend(nint receiver, nint sel);
    [DllImport(ObjC)] static extern nint objc_msgSend(nint receiver, nint sel, nint arg);
    [DllImport(ObjC)] static extern nint objc_msgSend(nint receiver, nint sel, nint a, nint b);
}
