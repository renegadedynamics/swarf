using System.Net;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The guide the desktop app carries, served on this machine (docs/user-guide.md): its pages under /swarf/ as
/// published, a missing page as the guide's 404, and nothing outside its folder.</summary>
public sealed class GuideServerTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "swarf-guide-" + Guid.NewGuid().ToString("N"));

    public GuideServerTests()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "start"));
        File.WriteAllText(Path.Combine(_folder, "index.html"), "<p>the front page</p>");
        File.WriteAllText(Path.Combine(_folder, "404.html"), "<p>not here</p>");
        File.WriteAllText(Path.Combine(_folder, "start", "index.html"), "<p>getting started</p>");
        File.WriteAllText(Path.Combine(_folder, "..", Path.GetFileName(_folder) + "-secret.txt"), "private");
    }

    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
        File.Delete(Path.Combine(_folder, "..", Path.GetFileName(_folder) + "-secret.txt"));
    }

    [Fact]
    public async Task It_serves_the_guides_pages_under_swarf_and_nothing_else()
    {
        Assert.Null(GuideServer.In(Path.Combine(_folder, "start", "nothing"))); // no guide there
        using var server = GuideServer.In(_folder)!;
        var address = server.Address();
        Assert.Equal("localhost", address.Host);
        Assert.Equal("/swarf/", address.AbsolutePath);
        Assert.Same(address, server.Address()); // started once

        using var http = new HttpClient();
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal("<p>the front page</p>", await http.GetStringAsync(address, ct));
        Assert.Equal("<p>getting started</p>", await http.GetStringAsync(new Uri(address, "start/"), ct));

        var missing = await http.GetAsync(new Uri(address, "tutorials/nothing/"), ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("<p>not here</p>", await missing.Content.ReadAsStringAsync(ct));

        // Up and out of the guide's folder: refused, however it's written.
        var name = Path.GetFileName(_folder) + "-secret.txt";
        foreach (var path in new[] { $"../{name}", $"..%2F{name}", $"%2E%2E/{name}" })
        {
            var outside = await http.GetAsync(new Uri($"{address}{path}"), ct);
            Assert.NotEqual("private", await outside.Content.ReadAsStringAsync(ct));
        }
    }
}
