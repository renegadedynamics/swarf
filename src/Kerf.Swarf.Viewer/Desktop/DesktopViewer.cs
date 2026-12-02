using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Rendering;
using static Avalonia.OpenGL.GlConsts;

namespace Kerf.Swarf.Viewer.Desktop;

/// <summary>
/// The desktop's viewer (C19, A2): Avalonia's OpenGL control. It draws into a framebuffer of its own, 4× multisampled
/// with a 24-bit depth and 8-bit stencil buffer (Avalonia's has 16-bit depth and no stencil, spike B), and copies the
/// result into Avalonia's. Draws only when the session asks for a frame.
/// </summary>
public sealed class DesktopViewer : OpenGlControlBase, ICustomHitTest
{
    private const int Samples = 4;
    private const int DepthStencilAttachment = 0x821A;
    private readonly ViewerSession _session;
    private DesktopGl? _gl;
    private int _fbo, _colour, _depthStencil, _fbWidth, _fbHeight;

    public DesktopViewer(ViewerSession session)
    {
        _session = session;
        Focusable = true;
        ClipToBounds = true;
        session.FrameRequested += RequestNextFrameRendering;
        // Two fingers on a touch screen pinch (Avalonia's recogniser turns the two touches into one gesture); a Mac's
        // touchpad magnifies, which Avalonia.Native raises as an event of its own. Either zooms about the fingers. A Mac's
        // rotation rolls the view (the roll ruling in C15).
        GestureRecognizers.Add(new PinchGestureRecognizer());
        AddHandler(PinchEvent, (_, e) => Pinched(e));
        AddHandler(PinchEndedEvent, (_, _) => _pinch = null);
        AddHandler(PointerTouchPadGestureMagnifyEvent, (_, e) => Magnified(e));
        AddHandler(PointerTouchPadGestureRotateEvent, (_, e) => Rotated(e));
    }

    /// <summary>A Mac's touchpad rotating: its delta is taken as degrees, anticlockwise positive as macOS gives them, and
    /// the model turns with the fingers. Not tried on a real touchpad (none here): raised headlessly only.</summary>
    public void Rotated(PointerDeltaEventArgs e)
    {
        if (e.Delta.X is var degrees && degrees != 0 && !double.IsNaN(degrees))
        {
            _session.Roll(-(float)degrees);
        }

        e.Handled = true;
    }

    // The scale the pinch under way had reached at its last event (Avalonia gives it from the pinch's start).
    private double? _pinch;

    /// <summary>A pinch on a touch screen, by its scale since it began: zooms by what it grew since its last event.</summary>
    public void Pinched(PinchEventArgs e)
    {
        var before = _pinch ?? 1;
        _pinch = e.Scale;
        if (before > 0 && e.Scale > 0)
        {
            _session.Magnify(e.ScaleOrigin.X * Scale, e.ScaleOrigin.Y * Scale, e.Scale / before - 1);
        }

        e.Handled = true;
    }

    /// <summary>A Mac's touchpad magnifying (a pinch): its delta is how much larger, 0.1 a tenth.</summary>
    public void Magnified(PointerDeltaEventArgs e)
    {
        var p = e.GetPosition(this);
        _session.Magnify(p.X * Scale, p.Y * Scale, e.Delta.X);
        e.Handled = true;
    }

    public ViewerSession Session => _session;

    /// <summary>The whole control takes the pointer. With no background of Avalonia's own, it would otherwise not be
    /// hit at all, and the view would never see a click, a drag or the wheel.</summary>
    public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    private double Scale => TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;

    private (int W, int H) PixelSize => (Math.Max(1, (int)(Bounds.Width * Scale)), Math.Max(1, (int)(Bounds.Height * Scale)));

    /// <summary>The OpenGL context the view draws with ("OpenGL 4.5 (llvmpipe)"), once it has one; null until then, and
    /// for good where the platform gives none (Avalonia drawing in software can't host an OpenGL control). For the
    /// packaged app's start-up check.</summary>
    public string? Context { get; private set; }

    protected override void OnOpenGlInit(GlInterface gl)
    {
        var version = gl.ContextInfo.Version;
        Context = $"{(version.Type == GlProfileType.OpenGL ? "OpenGL" : "OpenGL ES")} {version.Major}.{version.Minor} ({gl.GetString(GL_RENDERER)})";
        _gl = new DesktopGl(gl);
        _session.GlReady(_gl);
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        DeleteFramebuffer(gl);
        _session.GlLost();
        _gl = null;
    }

    protected override void OnOpenGlLost()
    {
        _session.GlLost();
        (_gl, _fbo) = (null, 0);
    }

    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        var (w, h) = PixelSize;
        _session.Resize(w, h, Scale);
        EnsureFramebuffer(gl, w, h);
        gl.BindFramebuffer(GL_FRAMEBUFFER, _fbo);
        _gl?.BeginFrame();
        _session.Render();
        gl.BindFramebuffer(GL_READ_FRAMEBUFFER, _fbo);
        gl.BindFramebuffer(GL_DRAW_FRAMEBUFFER, fb);
        gl.BlitFramebuffer(0, 0, w, h, 0, 0, w, h, GL_COLOR_BUFFER_BIT, GL_NEAREST);
        gl.BindFramebuffer(GL_FRAMEBUFFER, fb);
        if (_session.FramePending)
        {
            RequestNextFrameRendering();
        }
    }

    private void EnsureFramebuffer(GlInterface gl, int w, int h)
    {
        if (_fbo != 0 && w == _fbWidth && h == _fbHeight)
        {
            return;
        }

        DeleteFramebuffer(gl);
        _fbo = gl.GenFramebuffer();
        _colour = gl.GenRenderbuffer();
        _depthStencil = gl.GenRenderbuffer();
        gl.BindRenderbuffer(GL_RENDERBUFFER, _colour);
        _gl!.RenderbufferStorageMultisample(Samples, DesktopGl.ColourFormat, w, h);
        gl.BindRenderbuffer(GL_RENDERBUFFER, _depthStencil);
        _gl.RenderbufferStorageMultisample(Samples, GL_DEPTH24_STENCIL8, w, h);
        gl.BindFramebuffer(GL_FRAMEBUFFER, _fbo);
        gl.FramebufferRenderbuffer(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_RENDERBUFFER, _colour);
        gl.FramebufferRenderbuffer(GL_FRAMEBUFFER, DepthStencilAttachment, GL_RENDERBUFFER, _depthStencil);
        var status = gl.CheckFramebufferStatus(GL_FRAMEBUFFER);
        if (status != GL_FRAMEBUFFER_COMPLETE)
        {
            throw new InvalidOperationException($"The viewer's framebuffer is incomplete: 0x{status:X}.");
        }

        (_fbWidth, _fbHeight) = (w, h);
    }

    private void DeleteFramebuffer(GlInterface gl)
    {
        if (_fbo != 0)
        {
            gl.DeleteFramebuffer(_fbo);
            gl.DeleteRenderbuffer(_colour);
            gl.DeleteRenderbuffer(_depthStencil);
            _fbo = 0;
        }
    }

    // ----- Input: Avalonia's pointer events, turned into device pixels.

    private static PointerButton? ButtonOf(PointerUpdateKind kind) => kind switch
    {
        PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.LeftButtonReleased => PointerButton.Left,
        PointerUpdateKind.MiddleButtonPressed or PointerUpdateKind.MiddleButtonReleased => PointerButton.Middle,
        PointerUpdateKind.RightButtonPressed or PointerUpdateKind.RightButtonReleased => PointerButton.Right,
        _ => null,
    };

    private static Modifiers ModifiersOf(KeyModifiers k) =>
        (k.HasFlag(KeyModifiers.Shift) ? Modifiers.Shift : 0) |
        (k.HasFlag(KeyModifiers.Control) || k.HasFlag(KeyModifiers.Meta) ? Modifiers.Control : 0) |
        (k.HasFlag(KeyModifiers.Alt) ? Modifiers.Alt : 0) |
        // On a Mac, Ctrl with the main button is the platform's right-click (Cmd is the command key there, Meta to
        // Avalonia, which reaches the view as Control as before).
        (CtrlClickIsMenu && k.HasFlag(KeyModifiers.Control) ? Modifiers.Menu : 0);

    /// <summary>Whether Ctrl with the main button asks for the menu: where the command key is Cmd (a Mac), as Avalonia's
    /// hotkey settings say, as the app's own rule does.</summary>
    public static bool CtrlClickIsMenu =>
        Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers == KeyModifiers.Meta;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetCurrentPoint(this);
        // A mouse's back and forward buttons step through the camera's history, as they do a browser's.
        if (p.Properties.PointerUpdateKind is PointerUpdateKind.XButton1Pressed or PointerUpdateKind.XButton2Pressed)
        {
            if (p.Properties.PointerUpdateKind == PointerUpdateKind.XButton1Pressed)
            {
                _session.Back();
            }
            else
            {
                _session.Forward();
            }

            e.Handled = true;
            return;
        }

        if (ButtonOf(p.Properties.PointerUpdateKind) is { } button)
        {
            e.Pointer.Capture(this);
            _session.PointerDown(p.Position.X * Scale, p.Position.Y * Scale, button, ModifiersOf(e.KeyModifiers));
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        _session.PointerMove(p.X * Scale, p.Y * Scale, ModifiersOf(e.KeyModifiers));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var p = e.GetCurrentPoint(this);
        if (ButtonOf(p.Properties.PointerUpdateKind) is { } button)
        {
            // The release first, then the capture let go (held until the last button of a chord is let go): letting go of
            // it first would cancel the drag (OnPointerCaptureLost) before its release was seen.
            _session.PointerUp(p.Position.X * Scale, p.Position.Y * Scale, button, ModifiersOf(e.KeyModifiers));
            if (!p.Properties.IsLeftButtonPressed && !p.Properties.IsMiddleButtonPressed && !p.Properties.IsRightButtonPressed)
            {
                e.Pointer.Capture(null);
            }

            e.Handled = true;
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        // Lost to something else (another window, the system), the drag under way ends rather than staying held. After a
        // release, which lets go of the capture itself, there is nothing to end.
        _session.CancelPointer();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _session.PointerLeave();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var p = e.GetPosition(this);
        // Both ways: a trackpad's two fingers scroll sideways too, which orbit or pan where the maker has one (NavigationSettings).
        _session.Wheel(p.X * Scale, p.Y * Scale, e.Delta.Y, ModifiersOf(e.KeyModifiers), e.Delta.X);
        e.Handled = true;
    }
}
