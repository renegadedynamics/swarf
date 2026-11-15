using System.Runtime.InteropServices.JavaScript;
using Avalonia.Browser;
using Avalonia.Controls;
using Avalonia.Platform;

namespace Kerf.Swarf.Viewer.Web;

/// <summary>
/// The browser's viewer (C19, A2): Avalonia hosts a canvas of the viewer's own, and the session draws into its WebGL2
/// context through webgl.js. The canvas's pointer events come through webgl.js too, as Avalonia doesn't see them
/// (airspace). Call <see cref="LoadAsync"/> once before making one.
/// </summary>
public sealed class BrowserViewer : NativeControlHost
{
    private readonly ViewerSession _session;
    private JSObject? _canvas;
    private bool _ready;

    public BrowserViewer(ViewerSession session) => _session = session;

    public ViewerSession Session => _session;

    /// <summary>Loads webgl.js, which the Razor SDK serves from this library's wwwroot. The URL is relative to the
    /// .NET runtime's own scripts in _framework/.</summary>
    public static Task LoadAsync() => JSHost.ImportAsync(Js.Module, "../_content/Kerf.Swarf.Viewer.Web/webgl.js");

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        var canvas = Js.CreateCanvas(OnPointer, OnWheel);
        _canvas = canvas;
        // The context is made on the first animation frame with the canvas in the page.
        Js.StartLoop(canvas, () => Frame(canvas));
        return new JSObjectControlHandle(canvas);
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        _session.GlLost();
        (_ready, _canvas) = (false, null);
        base.DestroyNativeControlCore(control);
    }

    private void Frame(JSObject canvas)
    {
        if (!ReferenceEquals(canvas, _canvas))
        {
            return; // a canvas this control has let go of
        }

        if (!_ready)
        {
            Console.WriteLine("Swarf viewer: WebGL2 on " + Js.Init(canvas));
            _session.GlReady(new BrowserGl());
            _ready = true;
        }

        var size = Js.Resize(canvas);
        _session.Resize(size >> 16, size & 0xFFFF, Js.DevicePixelRatio());
        if (_session.FramePending)
        {
            Js.MakeCurrent(canvas);
            _session.Render();
        }
    }

    // Steps and keys, packed by webgl.js as steps + 1000 * modifiers, the steps within ±50.
    private void OnWheel(double x, double y, double packed)
    {
        var modifiers = (int)Math.Floor((packed + 500) / 1000);
        _session.Wheel(x, y, packed - 1000 * modifiers, (Modifiers)modifiers);
    }

    private void OnPointer(int code, double x, double y)
    {
        var button = ((code >> 4) & 0xF) switch { 0 => PointerButton.Left, 1 => PointerButton.Middle, _ => PointerButton.Right };
        switch (code & 0xF)
        {
            case 0:
                _session.PointerDown(x, y, button, (Modifiers)((code >> 8) & 0xF));
                break;
            case 1:
                _session.PointerMove(x, y);
                break;
            case 2:
                _session.PointerUp(x, y, button, (Modifiers)((code >> 8) & 0xF));
                break;
            case 3:
                _session.PointerLeave();
                break;
        }
    }
}
