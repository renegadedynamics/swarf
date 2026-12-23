using Kerf.Measurement;
using Kerf.Meshing;
using System.Net;
using System.Net.Sockets;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Xunit;
using Kerf.Geometry;
using Kerf.Topology;

namespace Kerf.Swarf.Show.Tests;

/// <summary>Show(part) (docs/vscode-extension.md, part 1): scenes as bytes, where they're sent, and warnings, never
/// silence, when they can't be.</summary>
public sealed class ShowTests
{
    [Fact]
    public void A_scene_reads_back_as_written_its_numbering_kept_and_a_failed_body_kept_as_an_error()
    {
        var box = SceneItem.FromShape("box", new Box(30, 20, 10));
        var bytes = SceneFile.Write([SceneBody.Of("plate", box), SceneBody.Failed("boss", "The fillet is too large.")]);

        var bodies = SceneFile.Read(bytes);
        Assert.Equal(["plate", "boss"], bodies.Select(b => b.Name));
        var item = Assert.IsType<SceneItem>(bodies[0].Item);
        Assert.Equal("0", item.Id); // by place: names may repeat
        Assert.Equal(box.Vertices, item.Vertices);
        Assert.Equal(box.Indices, item.Indices);
        Assert.Equal(box.FaceTriangles, item.FaceTriangles);
        Assert.Equal(box.EdgePoints, item.EdgePoints);
        Assert.Equal(box.EdgeSegments, item.EdgeSegments);
        Assert.Equal(box.Points, item.Points);
        Assert.Equal((6, 12, 8), (item.FaceCount, item.EdgeCount, item.VertexCount));
        Assert.Null(bodies[1].Item);
        Assert.Equal("The fillet is too large.", bodies[1].Error);
    }

    [Fact]
    public void A_scene_too_new_damaged_or_not_one_at_all_is_refused_saying_which()
    {
        var bytes = SceneFile.Write([SceneBody.Of("plate", SceneItem.FromShape("box", new Box(10, 10, 10)))]);

        var newer = (byte[])bytes.Clone();
        newer[4] = SceneFile.Version + 1;
        Assert.Contains("newer than this viewer reads", Assert.Throws<SceneFileException>(() => SceneFile.Read(newer)).Message);
        Assert.Contains("cut short", Assert.Throws<SceneFileException>(() => SceneFile.Read(bytes.AsSpan(0, bytes.Length - 5))).Message);
        Assert.Contains("isn't a Swarf scene", Assert.Throws<SceneFileException>(() => SceneFile.Read("hello, world"u8)).Message);
        Assert.Contains("more after", Assert.Throws<SceneFileException>(() => SceneFile.Read([.. bytes, 0])).Message);
    }

    [Fact]
    public void The_address_is_the_variables_on_this_computer_only_else_the_default()
    {
        Assert.Equal(Viewer.DefaultAddress, ShowClient.AddressFrom(null).Address);
        Assert.Equal(new Uri("http://127.0.0.1:41234/abc/scene"), ShowClient.AddressFrom("http://127.0.0.1:41234/abc/scene").Address);

        var remote = ShowClient.AddressFrom("http://example.com:3940/scene");
        Assert.Null(remote.Address);
        Assert.Contains("isn't on this computer", remote.Problem);
        Assert.Contains("isn't an http:// address", ShowClient.AddressFrom("ftp://127.0.0.1/").Problem);
    }

    [Fact]
    public async Task Shapes_are_sent_to_the_viewer_meshed_and_named()
    {
        using var listener = Listen(out var address);
        var received = Respond(listener, HttpStatusCode.OK, "");
        var warnings = new StringWriter();
        Part plate = new Box(80, 50, 6);

        var shown = await Task.Run(() => new ShowClient((address, null), null, warnings).Show([("plate", plate), ("boss", new Cylinder(8, 20))]),
                                   TestContext.Current.CancellationToken);

        Assert.True(shown);
        Assert.Empty(warnings.ToString());
        var (body, version) = await received;
        Assert.Equal(ShowClient.Version, version);
        var bodies = SceneFile.Read(body);
        Assert.Equal(["plate", "boss"], bodies.Select(b => b.Name));
        Assert.Equal(6, bodies[0].Item!.FaceCount);
    }

    [Fact]
    public async Task An_assembly_is_a_body_for_each_part_by_its_names()
    {
        using var listener = Listen(out var address);
        var received = Respond(listener, HttpStatusCode.OK, "");
        var (tray, pin) = (new Box(40, 30, 20), new Cylinder(1, 10));
        var inner = new Assembly(new ModelShape[] { pin.WithLabel("pin"), pin.WithLabel("") }, "hinge");
        var box = new Assembly(new ModelShape[] { tray.WithLabel("tray"), pin.WithLabel("pin"), pin.WithLabel("pin"), inner }, "box");
        await Task.Run(() => new ShowClient((address, null), null, new StringWriter()).Show([("box", box), ("beside", pin), ("empty", new Assembly(Array.Empty<ModelShape>(), "none"))]),
                       TestContext.Current.CancellationToken);
        var bodies = SceneFile.Read((await received).Item1);
        Assert.Equal(["box / tray", "box / pin", "box / pin 2", "box / hinge / pin", "box / hinge / part 2", "beside", "empty"], bodies.Select(b => b.Name));
        Assert.Equal(6, bodies[0].Item!.FaceCount);
    }

    [Theory]
    [InlineData("as drawn")]
    [InlineData("moved")]
    [InlineData("turned")]
    [InlineData("located")]
    [InlineData("moved twice")]
    public async Task A_part_of_an_assembly_moved_or_turned_is_shown_where_it_is_however_deep(string how)
    {
        static Placement To(double x, double y, double z) => Placement.Translation(new Vector3D(x, y, z));
        var turn = Placement.Rotation(new Axis3D(new Point3D(0, 0, 0), new Direction3D(0, 0, 1)), Angle.FromDegrees(90));
        ModelShape Put(ModelShape of) => how switch
        {
            "moved" => To(100, 0, 0) * of, "turned" => turn * of, "located" => of.Located(To(0, 50, 7)), "moved twice" => turn * (To(100, 0, 0) * of), _ => of,
        };
        var pin = new Box(2, 4, 10).WithLabel("pin");
        var hinge = Put(new Assembly(new ModelShape[] { pin, (To(10, 0, 0) * pin).WithLabel("other") }, "hinge")).WithLabel("hinge");
        // Placed at each level: the assembly in the assembly, and the whole.
        var box = Put(new Assembly(new ModelShape[] { hinge }, "box")).WithLabel("box");

        using var listener = Listen(out var address);
        var received = Respond(listener, HttpStatusCode.OK, "");
        await Task.Run(() => new ShowClient((address, null), null, new StringWriter()).Show([("box", box)]), TestContext.Current.CancellationToken);
        var bodies = SceneFile.Read((await received).Item1);
        Assert.Equal(["box / hinge / pin", "box / hinge / other"], bodies.Select(b => b.Name));

        // Against Kerf's own mesh of the whole, which places every level itself.
        var whole = Scene.SceneItem.FromShape("whole", box).Bounds;
        var (low, high) = (bodies.Select(b => b.Item!.Bounds.Min).Aggregate(System.Numerics.Vector3.Min), bodies.Select(b => b.Item!.Bounds.Max).Aggregate(System.Numerics.Vector3.Max));
        Assert.True(System.Numerics.Vector3.Distance(low, whole.Min) < 1e-3f && System.Numerics.Vector3.Distance(high, whole.Max) < 1e-3f, $"{low} to {high}, not {whole}");
    }

    [Fact]
    public async Task A_viewer_that_refuses_the_scene_is_warned_of_with_its_reason()
    {
        using var listener = Listen(out var address);
        _ = Respond(listener, HttpStatusCode.Conflict, "This viewer is Swarf 0.3: use Kerf.Swarf.Show 0.3.");
        var warnings = new StringWriter();

        var shown = await Task.Run(() => new ShowClient((address, null), null, warnings).Show([("box", new Box(5, 5, 5))]),
                                   TestContext.Current.CancellationToken);

        Assert.False(shown);
        Assert.Contains("refused the scene (409): This viewer is Swarf 0.3", warnings.ToString());
        Assert.DoesNotContain("secret", warnings.ToString()); // the token in the path isn't repeated
    }

    [Fact]
    public void With_no_viewer_listening_it_warns_and_the_program_carries_on()
    {
        var port = FreePort();
        var warnings = new StringWriter();
        var shown = new ShowClient((new Uri($"http://127.0.0.1:{port}/secret/scene"), null), null, warnings).Show([("box", new Box(5, 5, 5))]);

        Assert.False(shown);
        Assert.Contains($"No Swarf viewer is listening at http://127.0.0.1:{port}", warnings.ToString());
        Assert.DoesNotContain("secret", warnings.ToString());
    }

    [Fact]
    public async Task A_shape_Kerf_cant_bound_is_sent_meshed_by_its_edges_extent_with_its_warning_and_said()
    {
        // The damaged bowl's box is Kerf's whole space: meshed at Kerf's own tolerance it was six triangles, unsaid.
        using var listener = Listen(out var address);
        var received = Respond(listener, HttpStatusCode.OK, "");
        var warnings = new StringWriter();
        var bowl = Kerf.Swarf.Tests.DamagedShapes.UnboundedBowl();

        var shown = await Task.Run(() => new ShowClient((address, null), null, warnings).Show([("bowl", bowl), ("box", new Box(5, 5, 5))]),
                                   TestContext.Current.CancellationToken);

        Assert.True(shown);
        Assert.Contains($"Swarf: bowl: {ViewTolerances.Unbounded}.", warnings.ToString());
        var (body, _) = await received;
        Assert.Equal(2, body[4]); // a scene with a warning is format 2
        var bodies = SceneFile.Read(body);
        Assert.Equal(ViewTolerances.Unbounded + ".", bodies[0].Warning); // said in the viewer, beside the body
        Assert.Null(bodies[1].Warning);
        // Meshed at a thousandth of its edges' extent, exactly as that tolerance meshes it.
        var edges = bowl.Edges().Aggregate(Kerf.Geometry.BoundingBox.Empty, (b, e) => b.Union(((Kerf.Topology.Shape)e).Bounds().Value));
        Assert.Equal(bowl.Triangulate(new MeshOptions { LinearDeflection = edges.Diagonal * 0.1 / 100, AngularDeflection = Angle.FromRadians(0.2) }).TriangleCount, bodies[0].Item!.TriangleCount);
    }

    [Fact]
    public void A_scene_with_no_warning_is_written_as_format_1_for_viewers_that_read_only_that()
    {
        var bytes = SceneFile.Write([SceneBody.Of("box", SceneItem.FromShape("box", new Box(5, 5, 5)))]);
        Assert.Equal(1, bytes[4]);
        var warned = SceneFile.Write([SceneBody.Of("box", SceneItem.FromShape("box", new Box(5, 5, 5))) with { Warning = "Mind it." }]);
        Assert.Equal("Mind it.", SceneFile.Read(warned)[0].Warning);
    }

    [Fact]
    public void A_bad_address_warns_on_each_show_and_sends_nothing()
    {
        var warnings = new StringWriter();
        var client = new ShowClient(ShowClient.AddressFrom("http://192.0.2.1:3940/scene"), null, warnings);
        Assert.False(client.Show([("box", new Box(5, 5, 5))]));
        Assert.Contains("isn't on this computer", warnings.ToString());
    }

    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    // A listener on a plain socket rather than HttpListener, which on Windows goes through http.sys and may need an
    // administrator for a 127.0.0.1 prefix.
    private static TcpListener Listen(out Uri address)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        address = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/secret/scene");
        return listener;
    }

    /// <summary>Answers one request: reads its headers and body, and replies with a status and text.</summary>
    private static async Task<(byte[] Body, string? Version)> Respond(TcpListener listener, HttpStatusCode status, string text)
    {
        using var client = await listener.AcceptTcpClientAsync();
        var stream = client.GetStream();
        var head = new List<byte>();
        while (head.Count < 4 || !head.TakeLast(4).SequenceEqual("\r\n\r\n"u8.ToArray()))
        {
            var b = stream.ReadByte();
            if (b < 0)
            {
                throw new IOException("The request ended in its headers.");
            }

            head.Add((byte)b);
        }

        var headers = System.Text.Encoding.ASCII.GetString([.. head]).Split("\r\n").Skip(1)
            .Where(l => l.Contains(':')).ToDictionary(l => l[..l.IndexOf(':')].Trim(), l => l[(l.IndexOf(':') + 1)..].Trim(), StringComparer.OrdinalIgnoreCase);
        var body = new byte[int.Parse(headers["Content-Length"], System.Globalization.CultureInfo.InvariantCulture)];
        await stream.ReadExactlyAsync(body);
        var reply = System.Text.Encoding.UTF8.GetBytes(text);
        var response = $"HTTP/1.1 {(int)status} {status}\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: {reply.Length}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(response));
        await stream.WriteAsync(reply);
        await stream.FlushAsync();
        return (body, headers.GetValueOrDefault("X-Swarf-Show"));
    }
}
