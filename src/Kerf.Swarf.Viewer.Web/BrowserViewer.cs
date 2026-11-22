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
/// <remarks>
/// C# drives the frames: a loop awaits each animation frame from webgl.js, then takes the pointer's events queued since
/// and draws. webgl.js never calls C#, which the multithreaded build forbids (its .NET runs on a worker and the page's
/// main thread may not call it synchronously); the same loop runs on one thread in the single-threaded build.
/// </remarks>
public sealed class BrowserViewer : NativeControlHost
{
    private readonly ViewerSession _session;
    private JSObject? _canvas;
    private BrowserGl? _gl;
    private bool _ready;

    public BrowserViewer(ViewerSession session)
    {
        _session = session;
        // Focusable, as the desktop's view is, so a press on the view can take the keyboard's focus from a text box
        // (ViewerSession.Pressed): the press itself reaches only the canvas, never Avalonia.
        Focusable = true;
    }

    public ViewerSession Session => _session;

    /// <summary>Loads webgl.js, which the Razor SDK serves from this library's wwwroot. The URL is relative to the
    /// .NET runtime's own scripts in _framework/.</summary>
    public static Task LoadAsync() => JSHost.ImportAsync(Js.Module, "../_content/Kerf.Swarf.Viewer.Web/webgl.js");

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        var canvas = Js.CreateCanvas();
        _canvas = canvas;
        _ = RunAsync(canvas);
        return new JSObjectControlHandle(canvas);
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        _session.GlLost();
        (_ready, _canvas, _gl) = (false, null, null);
        base.DestroyNativeControlCore(control);
    }

    /// <summary>Draws on every animation frame until the canvas leaves the page or this control lets it go. The
    /// awaits come back to Avalonia's UI thread, where the session lives.</summary>
    private async Task RunAsync(JSObject canvas)
    {
        try
        {
            while (ReferenceEquals(canvas, _canvas))
            {
                var state = await Js.NextFrame(canvas);
                if (state < 0 || !ReferenceEquals(canvas, _canvas))
                {
                    return;
                }

                // The context is made on the first animation frame with the canvas in the page.
                if (state > 0)
                {
                    Events(Js.TakeEvents(canvas));
                    Frame(canvas);
                }
            }
        }
        catch (Exception e) when (e is JSException or InvalidOperationException)
        {
            // Wrong must be loud: a viewer that stops drawing says why in the console, rather than freezing silently.
            Console.Error.WriteLine($"Swarf viewer: stopped drawing: {e}");
        }
    }

    private void Events(double[] events)
    {
        for (var i = 0; i + 3 < events.Length; i += 4)
        {
            if (events[i] == 0)
            {
                OnPointer((int)events[i + 1], events[i + 2], events[i + 3]);
            }
            else if (events[i] == 2)
            {
                _sideways = events[i + 3]; // the steps sideways of the wheel event that follows
            }
            else
            {
                OnWheel(events[i + 1], events[i + 2], events[i + 3]);
            }
        }
    }

    private void Frame(JSObject canvas)
    {
        if (!_ready)
        {
            Console.WriteLine("Swarf viewer: WebGL2 on " + Js.Init(canvas));
            _gl = new BrowserGl(canvas);
            _session.GlReady(_gl);
            _ready = true;
        }

        var size = Js.Resize(canvas);
        _session.Resize(size >> 16, size & 0xFFFF, Js.DevicePixelRatio());
        if (_session.FramePending)
        {
            Js.MakeCurrent(canvas);
            try
            {
                _session.Render();
            }
            finally
            {
                // The frame, drawn in one call (BrowserGl).
                _gl?.Flush();
            }
        }
    }

    // Steps and keys, packed by webgl.js as steps + 1000 * modifiers, the steps within ±50.
    private void OnWheel(double x, double y, double packed)
    {
        var modifiers = (int)Math.Floor((packed + 500) / 1000);
        var sideways = _sideways;
        _sideways = 0;
        _session.Wheel(x, y, packed - 1000 * modifiers, (Modifiers)modifiers, sideways);
    }

    private double _sideways;

    private void OnPointer(int code, double x, double y)
    {
        var button = ((code >> 4) & 0xF) switch { 0 => PointerButton.Left, 1 => PointerButton.Middle, _ => PointerButton.Right };
        switch (code & 0xF)
        {
            case 0:
                _session.PointerDown(x, y, button, (Modifiers)((code >> 8) & 0xF));
                break;
            case 1:
                _session.PointerMove(x, y, (Modifiers)((code >> 8) & 0xF));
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
