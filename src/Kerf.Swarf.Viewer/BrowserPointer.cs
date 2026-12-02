namespace Kerf.Swarf.Viewer;

/// <summary>
/// The browser's pointer events, as webgl.js packs them, handed to the session: kind (0 down, 1 move, 2 up, 3 leave, 4 the
/// capture lost) |
/// button &lt;&lt; 4 | modifiers &lt;&lt; 8. Here rather than in the browser's head, so it is tested: the buttons are 0 left, 1
/// middle, 2 right, 3 a mouse's back button and 4 its forward button, which step through the camera's history as the
/// desktop's do, and 15 any other (a pen's eraser), which is ignored rather than taken for the right button.
/// </summary>
public static class BrowserPointer
{
    /// <summary>The button code for one webgl.js doesn't name.</summary>
    public const int Other = 15;

    public static void Apply(ViewerSession session, int code, double x, double y)
    {
        var keys = (Modifiers)((code >> 8) & 0xF);
        var kind = code & 0xF;
        var button = (code >> 4) & 0xF;
        if (kind == 1)
        {
            session.PointerMove(x, y, keys);
            return;
        }

        if (kind == 3)
        {
            session.PointerLeave();
            return;
        }

        if (kind == 4)
        {
            session.CancelPointer();
            return;
        }

        switch (button)
        {
            case 0 or 1 or 2:
                var b = button switch { 0 => PointerButton.Left, 1 => PointerButton.Middle, _ => PointerButton.Right };
                if (kind == 0)
                {
                    session.PointerDown(x, y, b, keys);
                }
                else if (kind == 2)
                {
                    session.PointerUp(x, y, b, keys);
                }

                break;
            case 3 when kind == 0:
                session.Back();
                break;
            case 4 when kind == 0:
                session.Forward();
                break;
        }
    }
}
