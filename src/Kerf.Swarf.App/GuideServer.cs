using System.Net;

namespace Kerf.Swarf.App;

/// <summary>
/// The user guide the desktop app carries (docs/user-guide.md, decided: help works offline, and is always this version's),
/// served on this machine only, under /swarf/ as it's published, on a free port, from the first time it's asked for. A
/// web server rather than files: the guide's search and links need http, not file://.
/// </summary>
public sealed class GuideServer : IDisposable
{
    private readonly string _root;
    private HttpListener? _listener;
    private Uri? _address;

    private GuideServer(string root) => _root = root;

    /// <summary>The guide in a folder (the desktop's: guide/ beside the program), if it's there; null where it isn't (a
    /// build that didn't make the guide).</summary>
    public static GuideServer? In(string folder)
    {
        var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        return File.Exists(Path.Combine(root, "index.html")) ? new GuideServer(root) : null;
    }

    /// <summary>The guide's address, starting the server the first time.</summary>
    public Uri Address()
    {
        if (_address is not null)
        {
            return _address;
        }

        // A free port, then listen there. Another program could take it between the two, so try a few.
        for (var attempt = 0; ; attempt++)
        {
            var port = FreePort();
            var listener = new HttpListener();
            listener.Prefixes.Add($"http://localhost:{port}/swarf/");
            try
            {
                listener.Start();
            }
            catch (HttpListenerException) when (attempt < 4)
            {
                listener.Close();
                continue;
            }

            _listener = listener;
            _address = new Uri($"http://localhost:{port}/swarf/");
            // Not awaited: the server runs for the whole run. What it fails at, a browser asking for a page is told (500).
            _ = Task.Run(Serve);
            return _address;
        }
    }

    private static int FreePort()
    {
        using var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private async Task Serve()
    {
        while (_listener is { IsListening: true } listener)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return; // stopped
            }

            _ = Task.Run(() => Answer(context));
        }
    }

    private async Task Answer(HttpListenerContext context)
    {
        var response = context.Response;
        try
        {
            var path = Uri.UnescapeDataString(context.Request.Url!.AbsolutePath);
            var relative = path.StartsWith("/swarf/", StringComparison.Ordinal) ? path["/swarf/".Length..] : path.TrimStart('/');
            var file = Path.GetFullPath(Path.Combine(_root, relative));
            if (Directory.Exists(file))
            {
                file = Path.Combine(file, "index.html");
            }

            // Only files under the guide, nothing else on the machine.
            if (!file.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(file))
            {
                file = Path.Combine(_root, "404.html");
                response.StatusCode = 404;
            }

            response.ContentType = Type(Path.GetExtension(file));
            var body = File.Exists(file) ? await File.ReadAllBytesAsync(file).ConfigureAwait(false) : [];
            response.ContentLength64 = body.Length;
            await response.OutputStream.WriteAsync(body).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or HttpListenerException or UnauthorizedAccessException)
        {
            response.StatusCode = 500;
        }
        finally
        {
            response.Close();
        }
    }

    private static string Type(string extension) => extension.ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".css" => "text/css",
        ".js" or ".mjs" => "text/javascript",
        ".json" => "application/json",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".webp" => "image/webp",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".woff2" => "font/woff2",
        ".wasm" => "application/wasm",
        ".xml" => "application/xml",
        _ => "application/octet-stream",
    };

    public void Dispose()
    {
        _listener?.Close();
        _listener = null;
    }
}
