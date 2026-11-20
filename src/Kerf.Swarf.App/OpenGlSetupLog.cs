using Avalonia.Logging;

namespace Kerf.Swarf.App;

/// <summary>
/// Avalonia's log, passed on as before, with its report that the OpenGL control couldn't be set up kept: that is how
/// Swarf knows, rather than guesses, that the view has no OpenGL (BlankViewWatch). Avalonia 12.1.6's OpenGlControlBase
/// logs one of three errors in its "OpenGL" area when it gives up for good (it doesn't try again while the control
/// stays in the window): "Compositor backend doesn't support GPU interop" (the window is drawn in software, as when
/// the platform had no OpenGL, or refused the renderer it found), "Unable to initialize OpenGL: …", or "Unable to
/// obtain Compositor instance". The platform's own reason, logged before it, is kept beside it, and is found in the same
/// area: Avalonia 12.1.6 logs every platform's OpenGL set-up failure under "OpenGL" too. On Linux that is GLX's
/// ("Unable to initialize GLX-based rendering: … is blacklisted", GlxPlatformFeature) or EGL's (EglPlatformGraphics), and
/// on Windows ANGLE's ("Unable to load ANGLE", AngleWin32PlatformGraphicsFactory, D3D11AngleWin32PlatformGraphics). On a
/// Mac, AvaloniaNativePlatform catches its OpenGL failure and logs nothing, so there only Avalonia's giving up is said.
/// </summary>
public sealed class OpenGlSetupLog(ILogSink? inner) : ILogSink
{
    private const string Area = "OpenGL";
    private static readonly string[] GivingUp = ["Compositor backend doesn't support GPU interop", "Unable to initialize OpenGL", "Unable to obtain Compositor instance"];
    private volatile string? _failure, _platform;

    /// <summary>Avalonia's words when the view's OpenGL couldn't be set up, with the platform's reason if it gave one;
    /// null while it hasn't said so.</summary>
    public string? Failure => _failure is { } failure ? _platform is { } platform ? $"{failure}; before that: {platform}" : failure : null;

    public bool IsEnabled(LogEventLevel level, string area) => (area == Area && level >= LogEventLevel.Error) || inner?.IsEnabled(level, area) == true;

    public void Log(LogEventLevel level, string area, object? source, string messageTemplate) => Log(level, area, source, messageTemplate, []);

    public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
    {
        if (area == Area && level >= LogEventLevel.Error)
        {
            var words = Fill(messageTemplate, propertyValues);
            if (GivingUp.Any(g => messageTemplate.StartsWith(g, StringComparison.Ordinal)))
            {
                _failure = words;
            }
            else
            {
                _platform = words;
            }
        }

        if (inner?.IsEnabled(level, area) == true)
        {
            inner.Log(level, area, source, messageTemplate, propertyValues);
        }
    }

    /// <summary>The template with its values in order, each value's first line only (an exception's message, not its
    /// type or stack), and the whole cut to a length that reads in a banner.</summary>
    private static string Fill(string template, object?[] values)
    {
        var s = new System.Text.StringBuilder();
        var next = 0;
        for (var i = 0; i < template.Length; i++)
        {
            var close = template[i] == '{' ? template.IndexOf('}', i) : -1;
            if (close > i)
            {
                var value = next < values.Length ? values[next++] switch { Exception e => e.Message, var v => v?.ToString() ?? "" } : "";
                s.Append(value.Split('\n')[0].TrimEnd('\r'));
                i = close;
            }
            else
            {
                s.Append(template[i]);
            }
        }

        var said = s.ToString().Trim();
        return said.Length > 300 ? said[..300] + "…" : said;
    }
}
