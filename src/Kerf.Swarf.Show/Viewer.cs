using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Kerf.Topology;

namespace Kerf.Swarf.Show;

/// <summary>
/// Shows Kerf models from a C# program in the Swarf viewer in VS Code (docs/vscode-extension.md):
/// <c>Viewer.Show(part)</c>, or several named, <c>Viewer.Show(("plate", plate), ("boss", boss))</c>. Each call replaces
/// what the viewer shows. The shapes are meshed here, where Kerf is, keeping Kerf's numbering of faces, edges and
/// vertices (C17), and sent to the viewer the Swarf extension runs: the address in <c>SWARF_VIEWER</c>, which the
/// extension sets in VS Code's terminals and debug sessions, or else <see cref="DefaultAddress"/>.
/// </summary>
/// <remarks>
/// Showing is a side effect, not a program's result, so it never throws for want of a viewer: with none listening, or
/// one that refuses the scene, it writes a warning saying why to the standard error and returns false. A shape that
/// can't be meshed is sent as an error, which the viewer shows in its list, rather than left out.
/// </remarks>
public static class Viewer
{
    /// <summary>Where to send scenes when <c>SWARF_VIEWER</c> isn't set: the extension's usual port on this computer.</summary>
    public static Uri DefaultAddress { get; } = new("http://127.0.0.1:3940/scene");

    /// <summary>The environment variable the extension sets to the address it listens at, with its token.</summary>
    public const string AddressVariable = "SWARF_VIEWER";

    private static readonly Lazy<ShowClient> Client = new(() => new ShowClient(ShowClient.AddressFrom(Environment.GetEnvironmentVariable(AddressVariable)), null, Console.Error));

    /// <summary>Shows one shape, named "shape".</summary>
    public static bool Show(IShape shape) => Show(("shape", shape));

    /// <summary>Shows one shape by name.</summary>
    public static bool Show(string name, IShape shape) => Show((name, shape));

    /// <summary>Shows shapes by name, each its own body in the viewer's list, in this order. A Kerf <see cref="Assembly"/> is a body for each of its parts: "box / lid".</summary>
    public static bool Show(params (string Name, IShape Shape)[] shapes) => Client.Value.Show(shapes);

    /// <summary>Shows shapes by name, each its own body in the viewer's list, in this order.</summary>
    public static bool Show(IEnumerable<(string Name, IShape Shape)> shapes) => Client.Value.Show([.. shapes]);

    /// <summary>Shows shapes, named by their place: "1", "2" and so on.</summary>
    public static bool Show(IEnumerable<IShape> shapes) => Client.Value.Show([.. shapes.Select((s, i) => ((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), s))]);
}

/// <summary>Sends scenes to one viewer address, warning where it can't (the work behind <see cref="Viewer"/>).</summary>
internal sealed class ShowClient
{
    private readonly Uri? _address;
    private readonly string? _problem;
    private readonly HttpClient _http;
    private readonly TextWriter _warnings;

    /// <summary>A client for an address, or for none, with the problem to warn of on each show.</summary>
    public ShowClient((Uri? Address, string? Problem) address, HttpMessageHandler? handler, TextWriter warnings)
    {
        (_address, _problem) = address;
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(30);
        _warnings = warnings;
    }

    /// <summary>
    /// The address to send to: <c>SWARF_VIEWER</c>'s, or the default without it. Only this computer: a viewer is on the
    /// maker's own machine, and a model isn't sent elsewhere because a variable says so.
    /// </summary>
    public static (Uri? Address, string? Problem) AddressFrom(string? variable)
    {
        if (string.IsNullOrWhiteSpace(variable))
        {
            return (Viewer.DefaultAddress, null);
        }

        if (!Uri.TryCreate(variable.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttp)
        {
            return (null, $"{Viewer.AddressVariable} is \"{variable}\", which isn't an http:// address, so nothing was shown.");
        }

        if (!uri.IsLoopback)
        {
            return (null, $"{Viewer.AddressVariable} is {uri}, which isn't on this computer, so nothing was sent there.");
        }

        return (uri, null);
    }

    public bool Show(IReadOnlyList<(string Name, IShape Shape)> shapes)
    {
        if (_address is not { } address)
        {
            return Warn(_problem!);
        }

        var parts = new List<(string Name, IShape Shape)>();
        foreach (var (name, shape) in shapes.Select((s, i) => (string.IsNullOrWhiteSpace(s.Name) ? $"{i + 1}" : s.Name, s.Shape)))
        {
            Parts(name, shape, parts);
        }

        var bodies = parts.Select(p => Body(p.Name, p.Shape)).ToList();
        foreach (var failed in bodies.Where(b => b.Error is not null))
        {
            Warn($"{failed.Name} couldn't be meshed, so the viewer shows it as an error: {failed.Error}");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, address) { Content = new ByteArrayContent(SceneFile.Write(bodies)) };
        request.Content.Headers.ContentType = new("application/x-swarf-scene");
        request.Headers.Add("X-Swarf-Show", Version);
        try
        {
            using var response = _http.Send(request);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            var why = new StreamReader(response.Content.ReadAsStream()).ReadToEnd().Trim();
            return Warn($"The Swarf viewer at {Shown(address)} refused the scene ({(int)response.StatusCode}){(why.Length > 0 ? $": {why}" : ".")}");
        }
        catch (HttpRequestException e) when (e.HttpRequestError == HttpRequestError.ConnectionError || e.InnerException is System.Net.Sockets.SocketException)
        {
            return Warn($"No Swarf viewer is listening at {Shown(address)}, so nothing was shown. Open VS Code with the Swarf extension, " +
                        $"and run the program from its terminal (which sets {Viewer.AddressVariable}).");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            return Warn($"The scene couldn't be sent to the Swarf viewer at {Shown(address)}: {e.Message}");
        }
    }

    /// <summary>This package's version, which the viewer checks against its own.</summary>
    public static string Version { get; } =
        typeof(ShowClient).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "0.0.0";

    /// <summary>An address as a warning shows it: without its path, which holds the extension's token.</summary>
    private static string Shown(Uri address) => address.GetLeftPart(UriPartial.Authority);

    // An assembly's parts, each a body of its own by the names it has there ("box / lid"), so each can be hidden, focused and exploded:
    // the viewer keeps those by name, so two of one name are told apart by a number. Anything else is one body.
    private static void Parts(string name, IShape shape, List<(string Name, IShape Shape)> into)
    {
        if (shape is not Assembly { Children: { Count: > 0 } children } assembly)
        {
            into.Add((name, shape));
            return;
        }

        var taken = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < children.Count; i++)
        {
            var own = string.IsNullOrWhiteSpace(children[i].Label) ? $"part {i + 1}" : children[i].Label;
            var called = own;
            for (var n = 2; !taken.Add(called); n++)
            {
                called = $"{own} {n}";
            }

            // A child's own place is in the assembly's axes, so the assembly's moves it too, and so on down.
            Parts($"{name} / {called}", assembly.Shape.Placement * children[i], into);
        }
    }

    private SceneBody Body(string name, IShape shape)
    {
        try
        {
            // A shape Kerf can't bound is meshed by its edges' extent (ViewTolerances), and said, as its size isn't known.
            // Said in the viewer beside the body, and on the program's standard error.
            var (tolerances, bounded) = ViewTolerances.For(shape);
            var said = bounded ? null : ViewTolerances.Said(shape);
            if (said is not null)
            {
                Warn($"{name}: {said}.");
            }

            return SceneBody.Of(name, SceneItem.FromShape(name, shape, tolerances)) with { Warning = said is null ? null : said + "." };
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return SceneBody.Failed(name, e.Message);
        }
    }

    private bool Warn(string message)
    {
        _warnings.WriteLine($"Swarf: {message}");
        return false;
    }
}
