using System.Diagnostics;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Cli;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using Kerf.Geometry;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// The print checks as a maker and an assistant meet them: which way up the part prints, kept in the document; the export
/// turning the part so and saying it; the command line's <c>print-check</c> and the assistants' <c>print_check</c> saying
/// the same findings with the same figures; an export of a part with findings saying so, once; a mesh said, not checked.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(101, "A turned mesh measured against the one as drawn: 1 min 41 s alone, 171 s in all, on a loaded machine (26 November 2026).")]
public sealed class PrintCheckTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("swarf-print-").FullName;

    private string Data => Path.Combine(_folder, "data");

    private int _bumped;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string File(string name) => Path.Combine(_folder, name);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<AppState> Worked(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    // A block 20 × 20 × 10 with a shelf 10 × 20 × 2 at its top sticking out 10 mm: one overhang of 200 mm².
    private async Task<string> Ledge()
    {
        var graph = File("ledge.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Box", "length=20 mm", "width=20 mm", "height=10 mm", "--name", "block"], Data);
        await Program.Run(["add", graph, "Box", "length=10 mm", "width=20 mm", "height=2 mm", "--name", "shelf"], Data);
        await Program.Run(["add", graph, "op.move", "shape=@shelf", "by=(15 mm, 0 mm, 8 mm)", "--name", "out"], Data);
        await Program.Run(["add", graph, "op.join", "target=@block", "tool=@out", "--name", "ledge"], Data);
        return graph;
    }

    // The face of a state's result facing a way, of an area: its number among the result's faces.
    private static int FaceOf(AppState s, System.Numerics.Vector3 facing, double area)
    {
        var part = PrintFace.Printed(s)!.Value.Shape;
        return part.Faces().Select((f, i) => (f, i)).First(x => x.f.TryGetPlane(out _) && Math.Abs(x.f.Area - area) < 1e-6 &&
                                                                   System.Numerics.Vector3.Distance(Normal(x.f), facing) < 1e-6f).i;
    }

    private static System.Numerics.Vector3 Normal(Face f) => f.NormalAt() is var n ? new((float)n.X, (float)n.Y, (float)n.Z) : default;

    private async Task<AppState> Read(string path) => await Worked(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token)));

    // A plate 40 × 20 × 10 with a 5 mm bump at one corner of its top (so its sides can be told apart), joined.
    private async Task<string> Bumped()
    {
        var graph = File($"bumped{++_bumped}.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Box", "length=40 mm", "width=20 mm", "height=10 mm", "--name", "plate"], Data);
        await Program.Run(["add", graph, "Box", "length=5 mm", "width=5 mm", "height=5 mm", "--name", "bump"], Data);
        await Program.Run(["add", graph, "op.move", "shape=@bump", "by=(15 mm, 5 mm, 10 mm)", "--name", "placed"], Data);
        await Program.Run(["add", graph, "op.join", "target=@plate", "tool=@placed", "--name", "part"], Data);
        return graph;
    }

    private async Task PutOn(string graph, System.Numerics.Vector3 facing, double area)
    {
        var face = FaceOf(await Read(graph), facing, area);
        await Program.Run(["print-check", graph, $"face={face}"], Data);
    }

    [Fact]
    public async Task The_face_on_the_bed_is_kept_as_a_selector_and_reads_back_byte_for_byte()
    {
        var plain = GraphFile.Write(Examples.Bracket());
        Assert.DoesNotContain("\"print\"", plain);
        Assert.Equal(PrintSettings.AsDrawn, GraphFile.Read(plain).Settings.Print);

        var graph = await Bumped();
        await PutOn(graph, -System.Numerics.Vector3.UnitY, 400);
        var text = await System.IO.File.ReadAllTextAsync(graph, Token);
        Assert.Contains("\"print\"", text);
        Assert.Contains("\"select\": \"faces\"", text[text.IndexOf("\"print\"", StringComparison.Ordinal)..]);
        var read = GraphFile.Read(text);
        Assert.NotNull(read.Settings.Print.Face);
        Assert.Equal(text, GraphFile.Write(read)); // byte for byte
        var s = await Read(graph);
        var wayUp = PrintFace.Of(s);
        Assert.True(wayUp.Turned);
        Assert.Equal(-System.Numerics.Vector3.UnitY, wayUp.Down);
    }

    [Theory]
    [InlineData("\"print\": {\"turn-exports\": true}", "\"face\" is missing")]
    [InlineData("\"print\": {\"face\": {\"select\": \"faces\", \"of\": {\"node\": \"x\"}, \"steps\": \"unset\", \"expect\": \"unset\"}}", "turn-exports")]
    [InlineData("\"print\": {\"down\": [0, -1, 0], \"turn-exports\": true}", "unknown field \"down\"")]
    public void A_print_orientation_that_does_not_read_is_refused_saying_why(string print, string said)
    {
        var text = GraphFile.Write(Examples.Bracket());
        var at = text.IndexOf("\"settings\": {", StringComparison.Ordinal) + "\"settings\": {".Length;
        var broken = text[..at] + print + ", " + text[at..];
        var refused = Assert.Throws<GraphFileException>(() => GraphFile.Read(broken));
        Assert.Contains(said, refused.Message);
    }

    [Fact]
    public async Task An_export_turns_the_part_onto_its_face_rests_it_on_the_bed_and_says_so()
    {
        var graph = await Bumped();
        var drawn = Exports.Write(await Read(graph), ShapeFormat.Stl, cancellationToken: Token);
        Assert.DoesNotContain(drawn.Warnings, w => w.Code == "swarf.export-turned-for-print");
        Assert.Equal((0, 15), Heights(drawn.Data), Within);

        await PutOn(graph, -System.Numerics.Vector3.UnitY, 400);
        var turned = Exports.Write(await Read(graph), ShapeFormat.Stl, cancellationToken: Token);
        Assert.Single(turned.Warnings, w => w.Code == "swarf.export-turned-for-print");
        Assert.True(turned.Turned);
        // On its 400 mm² side: 20 tall, its lowest point on the bed.
        Assert.Equal((0, 20), Heights(turned.Data), Within);

        // Exports as drawn again, the face kept for the checks: the same bytes as before it was turned.
        await Program.Run(["print-check", graph, "turn-exports=no"], Data);
        Assert.Equal(drawn.Data, Exports.Write(await Read(graph), ShapeFormat.Stl, cancellationToken: Token).Data);
        // And Export again as drawn, the banner's: the same.
        await Program.Run(["print-check", graph, "turn-exports=yes"], Data);
        Assert.Equal(drawn.Data, Exports.Write(await Read(graph), ShapeFormat.Stl, cancellationToken: Token, asDrawn: true).Data);
    }

    private static readonly IEqualityComparer<(double, double)> Within = EqualityComparer<(double, double)>.Create(
        (a, b) => Math.Abs(a.Item1 - b.Item1) < 1e-3 && Math.Abs(a.Item2 - b.Item2) < 1e-3, _ => 0);

    [Fact]
    public async Task A_rotate_added_after_keeps_the_same_face_down_or_says_it_cant_never_another()
    {
        // The reviewer's case: on its −Y side, then a Rotate of 90° about Z at the end.
        var graph = await Bumped();
        await PutOn(graph, -System.Numerics.Vector3.UnitY, 400);
        await Program.Run(["add", graph, "op.rotate", "shape=@part", "axis=Z", "angle=90 deg", "--name", "turned"], Data);
        var s = await Read(graph);
        var printed = PrintFace.Printed(s)!.Value.Shape;
        var wayUp = PrintFace.Of(s);
        var file = Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token);
        if (wayUp.Turned)
        {
            // The same face, turned with the part: 400 mm², facing +X now, and it is what rests on the bed.
            var face = printed.Faces()[wayUp.Face!.Value];
            Assert.Equal(400, face.Area, 6);
            Assert.True(System.Numerics.Vector3.Distance(System.Numerics.Vector3.UnitX, wayUp.Down) < 1e-5f, $"{wayUp.Down}");
            Assert.Equal((0, 20), Heights(file.Data), Within);
        }
        else
        {
            // Said, and never turned onto another face: as drawn.
            Assert.NotNull(wayUp.Doubt);
            Assert.Single(file.Warnings, w => w.Code == "swarf.export-not-turned");
            Assert.Equal((0, 15), Heights(file.Data), Within);
        }

        Assert.DoesNotContain(file.Warnings, w => w.Code == "swarf.export-turned-for-print" && !wayUp.Turned);
    }

    // A plate with bumps where given, 40 × 20 × 10 (or 20 × 20 × 10), joined as "part", then "last", a Move of nothing,
    // the node the face is picked on; its −Y side put on the bed; then the edits given.
    private async Task<(PrintWayUp WayUp, ShapeFile File, ModelShape Printed)> AfterEdits(double length, (double X, double Y)[] bumps, params string[][] edits)
    {
        var graph = File($"bumps{++_bumped}.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Box", $"length={length} mm", "width=20 mm", "height=10 mm", "--name", "plate"], Data);
        var target = "plate";
        for (var i = 0; i < bumps.Length; i++)
        {
            FormattableString by = $"by=({bumps[i].X} mm, {bumps[i].Y} mm, 10 mm)";
            await Program.Run(["add", graph, "Box", "length=5 mm", "width=5 mm", "height=5 mm", "--name", $"bump{i}"], Data);
            await Program.Run(["add", graph, "op.move", $"shape=@bump{i}", FormattableString.Invariant(by), "--name", $"placed{i}"], Data);
            await Program.Run(["add", graph, "op.join", $"target=@{target}", $"tool=@placed{i}", "--name", $"joined{i}"], Data);
            target = $"joined{i}";
        }

        await Program.Run(["add", graph, "op.move", $"shape=@{target}", "by=(0 mm, 0 mm, 0 mm)", "--name", "last"], Data);
        await PutOn(graph, -System.Numerics.Vector3.UnitY, 10 * length);
        foreach (var edit in edits)
        {
            await Program.Run([edit[0], graph, .. edit[1..].Select(e => e.Replace("@part", "@" + target, StringComparison.Ordinal))], Data);
        }

        var s = await Read(graph);
        var printed = PrintFace.Printed(s)!.Value.Shape;
        return (PrintFace.Of(s), Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token), printed);
    }

    // A step inserted before "last", the node the face was picked on: added at the end, moved up above it, and given to it.
    private static string[][] Before(params string[] add) =>
        [["add", .. add, "--name", "inserted"], ["move", "inserted", "up"], ["set", "last", "shape=@inserted"]];

    private static readonly (double, double)[] OneBump = [(15, 1.5)];
    private static readonly (double, double)[] TwoBumps = [(15, 5), (5, -5)];

    // In doubt: said, and the STL as drawn, never on another face.
    private static void InDoubt((PrintWayUp WayUp, ShapeFile File, ModelShape Printed) after, string why)
    {
        Assert.True(after.WayUp.Doubt is not null, why);
        Assert.Single(after.File.Warnings, w => w.Code == "swarf.export-not-turned");
        Assert.False(after.File.Turned);
    }

    // Quiet: the chosen face still down, measured: a face of its size, facing down, the part's lowest at z = 0.
    private static void Quiet((PrintWayUp WayUp, ShapeFile File, ModelShape Printed) after, double area, string why)
    {
        Assert.True(after.WayUp.Doubt is null, $"{why}: {after.WayUp.Doubt}");
        Assert.True(after.File.Turned, why);
        Assert.Equal(area, after.Printed.Faces()[after.WayUp.Face!.Value].Area, 3);
        Assert.Equal(0, Heights(after.File.Data).Item1, 3);
    }

    [Fact]
    public async Task A_half_turn_or_a_mirror_after_the_pick_is_followed_and_the_chosen_face_stays_down()
    {
        foreach (var bumps in new[] { OneBump, TwoBumps })
        {
            Quiet(await AfterEdits(40, bumps, ["add", "op.rotate", "shape=@last", "axis=Z", "angle=180 deg"]), 400, "half turn after");
            Quiet(await AfterEdits(40, bumps, ["add", "op.mirror", "shape=@last", "plane=XZ", "result=new"]), 400, "mirror after");
        }
    }

    [Fact]
    public async Task A_half_turn_or_a_mirror_before_the_picked_node_is_in_doubt_by_how_the_part_lies_from_the_face()
    {
        foreach (var bumps in new[] { OneBump, TwoBumps })
        {
            InDoubt(await AfterEdits(40, bumps, Before("op.rotate", "shape=@part", "axis=Z", "angle=180 deg")), "half turn before");
            InDoubt(await AfterEdits(40, bumps, Before("op.mirror", "shape=@part", "plane=XZ", "result=new")), "mirror before");
        }

        // A square part's quarter turn before it, a bump off its diagonal.
        InDoubt(await AfterEdits(20, [(5, -3)], Before("op.rotate", "shape=@part", "axis=Z", "angle=90 deg")), "square quarter turn before");
    }

    [Fact]
    public async Task Rigid_steps_after_are_followed_and_other_steps_after_carry_the_face_or_doubt_it()
    {
        Quiet(await AfterEdits(40, OneBump, ["add", "op.move", "shape=@last", "by=(5 mm, 3 mm, 0 mm)"]), 400, "move");
        Quiet(await AfterEdits(40, OneBump, ["add", "op.mirror", "shape=@last", "plane=YZ", "result=new"]), 400, "mirror across X");
        // Turned about the face's own normal, and a quarter turn of the 40 × 20 plate: the same face down.
        Quiet(await AfterEdits(40, OneBump, ["add", "op.rotate", "shape=@last", "axis=Y", "angle=90 deg"]), 400, "about its normal");
        Quiet(await AfterEdits(40, OneBump, ["add", "op.rotate", "shape=@last", "axis=Z", "angle=90 deg"]), 400, "quarter turn");
        Quiet(await AfterEdits(40, OneBump, ["add", "op.scale", "shape=@last", "factor=2"]), 1600, "scaled");
        // A Ø4 hole through the face, along Y, after: the face, less the hole.
        Quiet(await AfterEdits(40, OneBump, ["add", "part.cylinder", "diameter=4 mm", "height=40 mm", "align=centre", "--name", "drill"],
                               ["add", "op.rotate", "shape=@drill", "axis=X", "angle=90 deg", "--name", "across"],
                               ["add", "op.move", "shape=@across", "by=(0 mm, 0 mm, 5 mm)", "--name", "raised"],
                               ["add", "op.cut", "target=@last", "tool=@raised"]), 400 - Math.PI * 4, "a hole through it");
        // The upright edges rounded after: the face, its corners rounded.
        var rounded = await AfterEdits(40, OneBump, ["add", "op.fillet", "edges=edges(@last: .ParallelTo(Axis.Z))", "radius=1 mm"]);
        Assert.Null(rounded.WayUp.Doubt);
        Assert.True(rounded.File.Turned);
        // A slot splitting it, and a Cut taking it away: in doubt.
        InDoubt(await AfterEdits(40, OneBump, ["add", "Box", "length=2 mm", "width=20 mm", "height=12 mm", "--name", "slot"],
                                 ["add", "op.move", "shape=@slot", "by=(0 mm, -10 mm, 0 mm)", "--name", "edge"],
                                 ["add", "op.cut", "target=@last", "tool=@edge"]), "split");
        InDoubt(await AfterEdits(40, OneBump, ["add", "Box", "length=50 mm", "width=4 mm", "height=30 mm", "align=centre", "--name", "strip"],
                                 ["add", "op.move", "shape=@strip", "by=(0 mm, -10 mm, 5 mm)", "--name", "along"],
                                 ["add", "op.cut", "target=@last", "tool=@along"]), "cut away");
    }

    [Fact]
    public async Task A_chosen_face_that_does_not_touch_the_bed_is_said_so_with_how_far_above_it_is()
    {
        // The bracket's face 13 (320 mm²): a lower face facing the same way is what touches the bed.
        var bracket = await Worked(Examples.Bracket());
        var printed = PrintFace.Printed(bracket)!.Value.Shape;
        Assert.Equal(320, printed.Faces()[13].Area, 0);
        var put = await Worked(PrintFace.PutOnBed(bracket, printed, 13).Graph);
        var wayUp = PrintFace.Of(put);
        Assert.True(wayUp.Turned);
        Assert.True(wayUp.Above > 1);
        Assert.Contains("doesn't touch the bed", wayUp.Said);
        var file = Exports.Write(put, ShapeFormat.Stl, cancellationToken: Token);
        Assert.Contains(file.Warnings, w => w.Code == "swarf.export-turned-for-print" && w.Message.Contains("rests on what lies lower", StringComparison.Ordinal));
        var report = PrintChecks.Run(put, Printer.Default, cancellationToken: Token);
        Assert.Contains("doesn't touch the bed", report.Orientation.Said);
        Assert.DoesNotContain("resting on the bed", file.Warnings.First(w => w.Code == "swarf.export-turned-for-print").Message);
        // The bed is drawn where the part rests: its plane that far below the face chosen, along the way down.
        var d = report.Orientation.Down;
        var f = printed.Faces()[13].Center();
        var below = System.Numerics.Vector3.Dot(report.BedCentre, d) - System.Numerics.Vector3.Dot(new System.Numerics.Vector3((float)f.X, (float)f.Y, (float)f.Z), d);
        Assert.Equal(wayUp.Above, below, 1);
    }

    // The bumped plate with a mark on its −Y side, a Ø3 blind hole 1 mm deep at x = 5, z = 3, then "last"; that side
    // put on the bed; then the edits given.
    private async Task<(PrintWayUp WayUp, ShapeFile File, ModelShape Printed)> Marked(params string[][] edits)
    {
        var graph = File($"marked{++_bumped}.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Box", "length=40 mm", "width=20 mm", "height=10 mm", "--name", "plate"], Data);
        await Program.Run(["add", graph, "Box", "length=5 mm", "width=5 mm", "height=5 mm", "--name", "bump"], Data);
        await Program.Run(["add", graph, "op.move", "shape=@bump", "by=(15 mm, 1.5 mm, 10 mm)", "--name", "placed"], Data);
        await Program.Run(["add", graph, "op.join", "target=@plate", "tool=@placed", "--name", "joined"], Data);
        await Program.Run(["add", graph, "part.cylinder", "diameter=3 mm", "height=2 mm", "align=centre", "--name", "pin"], Data);
        await Program.Run(["add", graph, "op.rotate", "shape=@pin", "axis=X", "angle=90 deg", "--name", "pointed"], Data);
        await Program.Run(["add", graph, "op.move", "shape=@pointed", "by=(5 mm, -10 mm, 3 mm)", "--name", "at"], Data);
        await Program.Run(["add", graph, "op.cut", "target=@joined", "tool=@at", "--name", "markedpart"], Data);
        await Program.Run(["add", graph, "op.move", "shape=@markedpart", "by=(0 mm, 0 mm, 0 mm)", "--name", "last"], Data);
        await PutOn(graph, -System.Numerics.Vector3.UnitY, 400 - Math.PI * 1.5 * 1.5);
        foreach (var edit in edits)
        {
            await Program.Run([edit[0], graph, .. edit[1..]], Data);
        }

        var s = await Read(graph);
        var printed = PrintFace.Printed(s)!.Value.Shape;
        return (PrintFace.Of(s), Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token), printed);
    }

    // The face down is the marked one: it has the mark's round edge, and it is what the part rests on.
    private static void MarkDown((PrintWayUp WayUp, ShapeFile File, ModelShape Printed) after, string why)
    {
        Assert.True(after.WayUp.Doubt is null, $"{why}: {after.WayUp.Doubt}");
        Assert.True(after.File.Turned, why);
        var down = after.Printed.Faces()[after.WayUp.Face!.Value];
        Assert.True(down.Edges().Any(e => e.GeometryKind == GeometryKind.Circle), $"{why}: the face down has no mark");
        Assert.True(after.WayUp.Above <= PrintGeometry.OnBed, $"{why}: the face is {after.WayUp.Above} mm above the bed");
        Assert.Equal(0, Heights(after.File.Data).Item1, 3);
    }

    private static readonly string[][] RigidSteps =
    [
        ["op.rotate", "shape=@last", "axis=Z", "angle=90 deg"], ["op.move", "shape=@last", "by=(5 mm, 0 mm, 0 mm)"],
        ["op.mirror", "shape=@last", "plane=XY", "result=new"], ["op.mirror", "shape=@last", "plane=XZ", "result=new"],
        ["op.mirror", "shape=@last", "plane=YZ", "result=new"], ["op.scale", "shape=@last", "factor=0.5"], ["op.scale", "shape=@last", "factor=2"],
        // About an edge of the part itself, whose way is written in as it is given.
        ["op.rotate", "shape=@last", "axis=edges(@last: .ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First())", "angle=90 deg"],
    ];

    [Fact]
    public async Task A_chiral_part_through_each_rigid_step_keeps_its_marked_face_down()
    {
        foreach (var step in RigidSteps)
        {
            MarkDown(await Marked(["add", .. step]), string.Join(" ", step));
        }
    }

    [Fact]
    public async Task A_chiral_part_placed_against_a_shelf_keeps_its_marked_face_down()
    {
        // Place against is a rigid step: the part put on a shelf by its side, by its top (turned over), and flush with it,
        // turned and slid, still prints on the face chosen for the bed.
        string[] shelf = ["add", "Box", "length=80 mm", "width=60 mm", "height=5 mm", "--name", "shelf"];
        foreach (var place in new[]
                 {
                     new[] { "add", "op.place-against", "face=faces(@last: .GroupBy(Axis.X).Last())", "against=faces(@shelf: .GroupBy(Axis.Z).Last())" },
                     ["add", "op.place-against", "face=faces(@last: .GroupBy(Axis.Z).Last())", "against=faces(@shelf: .GroupBy(Axis.Z).Last())", "turn=30 deg", "slide-x=4 mm"],
                     ["add", "op.place-against", "face=faces(@last: .GroupBy(Axis.Z).Last())", "against=faces(@shelf: .GroupBy(Axis.Z).Last())", "how=flush"],
                 })
        {
            MarkDown(await Marked(shelf, place), string.Join(" ", place));
        }
    }

    [Fact]
    public async Task A_chiral_part_through_rigid_steps_in_pairs_keeps_its_marked_face_down()
    {
        foreach (var (first, second) in new[] { (0, 3), (4, 1), (6, 2), (3, 4), (5, 0) })
        {
            var a = RigidSteps[first];
            var b = RigidSteps[second].Select(x => x.Replace("@last", "@one", StringComparison.Ordinal)).ToArray();
            MarkDown(await Marked(["add", .. a, "--name", "one"], ["add", .. b]), $"{string.Join(" ", a)}, then {string.Join(" ", b)}");
        }
    }

    [Fact]
    public async Task The_reviewers_mirror_and_chain_carry_the_chosen_face_where_it_truly_goes()
    {
        // A Mirror across Y after the pick: the chosen face goes to (0, 10, 5), facing +Y.
        var mirrored = await AfterEdits(40, OneBump, ["add", "op.mirror", "shape=@last", "plane=XZ", "result=new"]);
        Quiet(mirrored, 400, "mirror");
        var c = mirrored.Printed.Faces()[mirrored.WayUp.Face!.Value].Center();
        Assert.Equal((0.0, 10.0, 5.0), (Math.Round(c.X, 6) + 0.0, Math.Round(c.Y, 6) + 0.0, Math.Round(c.Z, 6) + 0.0));

        // Rotate Z 90°, Move (5, 0, 0), Mirror YZ, Rotate Z 90°: it ends at (0, −15, 5).
        var chain = await AfterEdits(40, OneBump, ["add", "op.rotate", "shape=@last", "axis=Z", "angle=90 deg", "--name", "one"],
                                     ["add", "op.move", "shape=@one", "by=(5 mm, 0 mm, 0 mm)", "--name", "two"],
                                     ["add", "op.mirror", "shape=@two", "plane=YZ", "result=new", "--name", "three"],
                                     ["add", "op.rotate", "shape=@three", "axis=Z", "angle=90 deg"]);
        Quiet(chain, 400, "chain");
        var e = chain.Printed.Faces()[chain.WayUp.Face!.Value].Center();
        Assert.Equal((0.0, -15.0, 5.0), (Math.Round(e.X, 6) + 0.0, Math.Round(e.Y, 6) + 0.0, Math.Round(e.Z, 6) + 0.0));
    }

    [Fact]
    public async Task Changes_upstream_that_keep_the_face_are_quiet()
    {
        Quiet(await AfterEdits(40, OneBump, ["set", "plate", "length=50 mm"]), 500, "lengthened");
        Quiet(await AfterEdits(40, OneBump, Before("op.move", "shape=@part", "by=(5 mm, 3 mm, 0 mm)")), 400, "a move before");
    }

    // The kept files (tests/files/4), found from the repository's root.
    private static IEnumerable<string> KeptFiles()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !System.IO.File.Exists(Path.Combine(root.FullName, "Swarf.slnx")))
        {
            root = root.Parent;
        }

        return Directory.EnumerateFiles(Path.Combine(root!.FullName, "tests", "files", "4"), "*.swarf", SearchOption.AllDirectories).Order(StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_turned_mesh_is_the_as_drawn_mesh_moved_closed_the_same_triangles_and_volume_resting_on_the_bed()
    {
        var turnedSome = 0;
        foreach (var path in KeptFiles())
        {
            Graph graph;
            try
            {
                graph = GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token));
            }
            catch (GraphFileException)
            {
                continue; // a kept file of a refusal
            }

            var s = await Worked(graph);
            if (PrintFace.Printed(s) is not var (_, printed))
            {
                continue;
            }

            ShapeFile drawn;
            try
            {
                drawn = Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token);
            }
            catch (ShapeExportException)
            {
                continue;
            }

            // No wall of no thickness: an edge's thin material is said as the edge's, never as a wall of 0 mm.
            PrintReport report;
            try
            {
                report = PrintChecks.Run(s, Printer.Default, cancellationToken: Token);
            }
            catch (ShapeExportException e) when (e.Code == ShapeExport.SurfaceNotWritten)
            {
                continue; // a surface beside the solid: the file leaves it out by name, and the checks refuse it
            }

            Assert.DoesNotContain(report.Findings, f => f.Region is { Kind: PrintRegionKind.ThinWall, Figure: < 0.05 });

            // A sample: the first three flat faces of each.
            foreach (var face in printed.Faces().Select((f, i) => (f, i)).Where(x => x.f.TryGetPlane(out _)).Take(3).Select(x => x.i))
            {
                var put = PrintFace.PutOnBed(s, printed, face);
                if (put.Refusal is not null)
                {
                    continue;
                }

                var turned = Exports.Write(await Worked(put.Graph), ShapeFormat.Stl, cancellationToken: Token);
                var turnedState = await Worked(put.Graph);
                Assert.True(turned.Turned, $"{Path.GetFileName(path)}, face {face}: not turned: {PrintFace.Of(turnedState).Doubt}");
                Assert.DoesNotContain(turned.Warnings, w => w.Code == "swarf.mesh-open");
                Assert.Equal(drawn.Triangles, turned.Triangles);
                Assert.InRange(StlVolume(turned.Data), StlVolume(drawn.Data) * (1 - 1e-5) - 1e-6, StlVolume(drawn.Data) * (1 + 1e-5) + 1e-6);
                Assert.Equal(0, Heights(turned.Data).Item1, 4);
                turnedSome++;
            }
        }

        Assert.True(turnedSome > 50, $"only {turnedSome} turned");
    }

    // A binary STL's enclosed volume, by the divergence theorem.
    private static double StlVolume(byte[] stl)
    {
        var count = BitConverter.ToInt32(stl, 80);
        double volume = 0;
        for (var t = 0; t < count; t++)
        {
            double V(int k, int c) => BitConverter.ToSingle(stl, 84 + 50 * t + 12 + 12 * k + 4 * c);
            var (ax, ay, az, bx, by, bz, cx, cy, cz) = (V(0, 0), V(0, 1), V(0, 2), V(1, 0), V(1, 1), V(1, 2), V(2, 0), V(2, 1), V(2, 2));
            volume += ax * (by * cz - bz * cy) - ay * (bx * cz - bz * cx) + az * (bx * cy - by * cx);
        }

        return volume / 6;
    }

    [Fact]
    public async Task A_plain_box_turned_half_round_is_quiet_as_the_same_shape_is_down()
    {
        var graph = File("plain.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Box", "length=40 mm", "width=20 mm", "height=10 mm", "--name", "plate"], Data);
        await PutOn(graph, -System.Numerics.Vector3.UnitY, 400);
        await Program.Run(["add", graph, "op.rotate", "shape=@plate", "axis=Z", "angle=180 deg"], Data);
        var s = await Read(graph);
        var printed = PrintFace.Printed(s)!.Value.Shape;
        Quiet((PrintFace.Of(s), Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token), printed), 400, "plain box");
    }

    [Fact]
    public async Task A_face_resized_upstream_is_still_that_face_or_said()
    {
        var graph = await Bumped();
        await PutOn(graph, -System.Numerics.Vector3.UnitY, 400);
        await Program.Run(["set", graph, "plate", "length=50 mm"], Data);
        var s = await Read(graph);
        var wayUp = PrintFace.Of(s);
        if (wayUp.Turned)
        {
            Assert.Equal(-System.Numerics.Vector3.UnitY, wayUp.Down);
            Assert.Equal(500, PrintFace.Printed(s)!.Value.Shape.Faces()[wayUp.Face!.Value].Area, 6);
        }
        else
        {
            Assert.Contains("isn't the face it was", wayUp.Doubt);
        }
    }

    [Fact]
    public async Task A_face_taken_away_is_said_and_the_export_goes_out_as_drawn_saying_so()
    {
        // The bump's top on the bed; then the bump suppressed, so its face is gone.
        var graph = await Bumped();
        await PutOn(graph, System.Numerics.Vector3.UnitZ, 25);
        await Program.Run(["suppress", graph, "placed", "on"], Data);
        var s = await Read(graph);
        var wayUp = PrintFace.Of(s);
        Assert.True(wayUp.Doubt is not null, $"{string.Join(" ", s.Graph.Settings.Print.Face!.Steps!.Steps.Select(x => x.Text))} found {wayUp.Face}: {PrintFace.Printed(s)!.Value.Shape.Faces()[wayUp.Face ?? 0].Area}");
        var file = Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token);
        var said = Assert.Single(file.Warnings, w => w.Code == "swarf.export-not-turned");
        Assert.Contains("written as drawn", said.Message);
        Assert.False(file.Turned);
        Assert.Equal((0, 10), Heights(file.Data), Within);
        var checks = await Program.Run(["print-check", graph], Data);
        Assert.Contains("(swarf.print-way-up-in-doubt)", checks);
        // The remedy: keep what the rule finds now, one edit.
        var kept = PrintFace.Remember(s);
        Assert.True(kept.Refusal is not null || PrintFace.Of(await Worked(kept.Graph)).Doubt is null, kept.Refusal ?? PrintFace.Of(await Worked(kept.Graph)).Doubt);
    }

    [Fact]
    public async Task A_pick_on_a_middle_node_is_the_same_face_of_the_result_or_refused_and_undo_puts_it_back()
    {
        var graph = await Bumped();
        await Program.Run(["add", graph, "op.rotate", "shape=@part", "axis=Z", "angle=90 deg", "--name", "turned"], Data);
        var s = await Read(graph);
        // The joined part's −Y side, picked on the node before the Rotate: no face of the result is that face.
        var middle = (PartValue)s.ResultOf(s.Graph.Nodes[3].Id)!;
        var side = middle.Part.Faces().Select((f, i) => (f, i)).First(x => x.f.TryGetPlane(out _) && Math.Abs(x.f.Area - 400) < 1e-6 &&
                                                                         System.Numerics.Vector3.Distance(Normal(x.f), -System.Numerics.Vector3.UnitY) < 1e-6f).i;
        var refused = PrintFace.PutOnBed(s, middle.Part, side);
        Assert.Contains("isn't on the finished part", refused.Refusal);
        Assert.Same(s.Graph, refused.Graph);

        // On the result itself: put, then undone as any edit.
        var result = PrintFace.Printed(s)!.Value.Shape;
        var put = PrintFace.PutOnBed(s, result, FaceOf(s, System.Numerics.Vector3.UnitX, 400));
        Assert.Null(put.Refusal);
        Assert.False(put.Graph.Settings.Print.IsAsDrawn);
        Assert.True(Commands.Undo(put).Graph.Settings.Print.IsAsDrawn);
        // A curved face can't lie on the bed.
        var bracket = await Worked(Examples.Bracket());
        var curved = PrintFace.Printed(bracket)!.Value.Shape.Faces().Select((f, i) => (f, i)).First(x => !x.f.TryGetPlane(out _)).i;
        Assert.NotNull(PrintFace.PutOnBed(bracket, PrintFace.Printed(bracket)!.Value.Shape, curved).Refusal);
    }

    [Fact]
    public async Task A_turned_part_is_the_same_bytes_from_the_app_the_command_line_and_an_assistant()
    {
        var path = await Bumped();
        await PutOn(path, -System.Numerics.Vector3.UnitY, 400);
        var app = await Read(path);
        foreach (var format in new[] { "stl", "3mf", "step" })
        {
            var expected = Exports.Write(app, AssistantTools.Format(format)!.Value, cancellationToken: Token);
            Assert.Single(expected.Warnings, w => w.Code == "swarf.export-turned-for-print");
            var said = await Program.Run(["export", path, format, "--out", File($"cli.{format}")], Data);
            Assert.Contains("swarf.export-turned-for-print", said);
            var tool = File($"tool.{format}");
            await new AssistantTools(new FileWorkspace(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token)))).Export(format, tool, cancellationToken: Token);
            Assert.Equal(expected.Data, await System.IO.File.ReadAllBytesAsync(File($"cli.{format}"), Token));
            Assert.Equal(expected.Data, await System.IO.File.ReadAllBytesAsync(tool, Token));
        }
    }

    // A binary STL's lowest and highest z.
    private static (double, double) Heights(byte[] stl)
    {
        var count = BitConverter.ToInt32(stl, 80);
        var (low, high) = (double.MaxValue, double.MinValue);
        for (var t = 0; t < count; t++)
        {
            for (var k = 0; k < 3; k++)
            {
                var z = BitConverter.ToSingle(stl, 84 + 50 * t + 12 + 12 * k + 8);
                (low, high) = (Math.Min(low, z), Math.Max(high, z));
            }
        }

        return (low, high);
    }

    [Fact]
    public async Task The_command_line_and_an_assistant_say_the_same_findings_and_figures()
    {
        var graph = await Ledge();
        var said = await Program.Run(["print-check", graph], Data);
        Assert.Contains("WARNING An overhang of 200 mm², up to 90° from vertical: steeper than 45°, so likely to need supports.", said);
        Assert.Contains("(swarf.print-overhang)", said);
        Assert.Contains("Found 1 overhang.", said);
        Assert.Contains(PrintChecks.NotCovered, said);
        Assert.DoesNotContain("thin wall", said);

        var workspace = new FileWorkspace(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, Token)));
        var replied = await new AssistantTools(workspace).PrintCheck(cancellationToken: Token);
        // The command line reads the desktop's preferences in its data folder (none here); the tool on this workspace has
        // none: both are checked against Swarf's figures, so both say the same.
        Assert.Equal(said, replied);
    }

    [Fact]
    public async Task An_export_never_runs_the_checks_it_notes_a_fresh_result_or_says_quietly_they_havent_run()
    {
        var ledge = await Read(await Ledge());
        // No result at hand: a quiet word, not a warning, on a mesh only.
        var unchecked_ = Exports.Write(ledge, ShapeFormat.ThreeMf, cancellationToken: Token);
        Assert.Equal([Exports.NotChecked], unchecked_.Remarks);
        Assert.DoesNotContain(unchecked_.Warnings, w => w.Code.StartsWith("swarf.export-print", StringComparison.Ordinal));
        Assert.Empty(Exports.Write(ledge, ShapeFormat.Step, cancellationToken: Token).Remarks);

        // The panel's result for this very state: its findings, once.
        var report = PrintChecks.Run(ledge, Printer.Default, cancellationToken: Token);
        var file = Exports.Write(ledge, ShapeFormat.ThreeMf, cancellationToken: Token, checkedReport: report);
        var note = Assert.Single(file.Warnings, w => w.Code == "swarf.export-print-findings");
        Assert.Contains("found 1 overhang", note.Message);
        Assert.Empty(file.Remarks);
        Assert.Equal(unchecked_.Data, file.Data); // a warning, never a refusal, and the same file

        // A result of another state is no result: the quiet word again.
        var edited = Commands.SetPrint(ledge, ledge.Graph.Settings.Print with { TurnExports = false });
        Assert.Equal([Exports.NotChecked], Exports.Write(edited, ShapeFormat.Stl, cancellationToken: Token, checkedReport: report).Remarks);
    }

    /// <summary>
    /// A duct as a maker draws it: a circle of diameter 20 on XY lofted to a 16 mm square on XY + 20 mm. Kerf meshes it past
    /// the checks' 0.01 mm somewhere, which it warns of (from Kerf 0.10.0-offline.6 every surface is measured, its
    /// decisions 10201 and 10209).
    /// </summary>
    internal static (Node[] Nodes, Node Loft) Duct()
    {
        var disc = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(20));
        var square = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(16, 16));
        var place = Kerf.Swarf.Core.Operations.Registry.Default.Find("sketch.place")!.Version;
        var above = Node.Create("sketch.place", place, ("sketch", new NodeReference(square.Id)),
            ("plane", new Call("plane.offset", 1, Node.Args(("plane", new Literal(PlaneValue.Named("XY")!)), ("distance", new Literal(new NumberValue(20, Dimension.Length)))))));
        var below = Node.Create("sketch.place", place, ("sketch", new NodeReference(disc.Id)), ("plane", new Literal(PlaneValue.Named("XY")!)));
        var list = Node.Create("value.list", Kerf.Swarf.Core.Operations.Registry.Default.Find("value.list")!.Version).WithBlocks(Block.Of("items", [below, above]));
        var loft = Node.Create("op.loft", Kerf.Swarf.Core.Operations.Registry.Default.Find("op.loft")!.Version, ("sections", new NodeReference(list.Id)), ("result", new Literal(new ChoiceValue("new")))).WithName("duct");
        return ([disc, square, list, loft], loft);
    }

    [Fact]
    public async Task A_check_mesh_Kerf_proves_past_its_tolerance_is_said_beside_the_checks()
    {
        // The checks measure their 0.01 mm mesh, so Kerf's warning of it is said with them, in the export's words, among
        // what wasn't checked (swarf.print-unchecked); a box's planes are meshed exactly, and say nothing of it.
        var (nodes, _) = Duct();
        var report = PrintChecks.Run(await Worked(Graph.Of(nodes)), Printer.Default, cancellationToken: Token);
        // Kerf 0.10.0-offline.8 proves a point of the duct's mesh past it (its value `proven`, decision 11301): "is" off.
        var said = Assert.Single(report.Unchecked, u => u.Contains("are meshed further off", StringComparison.Ordinal));
        // Named as the checks name the part's body elsewhere.
        Assert.Matches(@"^Some of .+'s faces are meshed further off the true surface than the tolerance of 0\.01 mm: a point of the mesh is at least [0-9.]+ mm off it, and Kerf bounds it at about [0-9.]+ mm\. ", said);
        Assert.EndsWith("The checks measure that mesh, so overhangs and walls there are no closer than it.", said, StringComparison.Ordinal);
        Assert.Contains($"WARNING {said} (swarf.print-unchecked)", PrintChecks.Text(report, id => id.Value), StringComparison.Ordinal);

        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        var block = Node.Create("part.box", 1, ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10))).WithName("block");
        var box = PrintChecks.Run(await Worked(Graph.Of(block)), Printer.Default, cancellationToken: Token);
        Assert.DoesNotContain(box.Unchecked, u => u.Contains("meshed further off", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_bracket_has_nothing_to_look_at_and_says_what_was_left_out()
    {
        var report = PrintChecks.Run(await Worked(Examples.Bracket()), Printer.Default, cancellationToken: Token);
        Assert.Empty(report.Warnings);
        Assert.True(report.Finished);
        Assert.Equal("nothing to look at", report.Counted);
        Assert.Contains(report.LeftOut, l => l.Contains("rests on the bed", StringComparison.Ordinal));
        Assert.Equal(80, report.Size.X, 2);
        Assert.Equal(50, report.Size.Y, 2);
        Assert.Equal(18, report.Size.Z, 2);
    }

    [Fact]
    public async Task A_part_too_big_for_the_bed_says_by_how_much_the_way_up_it_prints()
    {
        var graph = File("long.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Box", "length=300 mm", "width=20 mm", "height=10 mm"], Data);
        var said = await Program.Run(["print-check", graph], Data);
        Assert.Contains("Too big for the bed (Prusa MK4 or MK4S, 250 × 210 × 220 mm): 300 mm long (the bed is 250 mm)", said);
        // Stood on its end, it is too tall instead.
        var end = FaceOf(await Read(graph), -System.Numerics.Vector3.UnitX, 200);
        var stood = await Program.Run(["print-check", graph, $"face={end}"], Data);
        Assert.Contains("300 mm tall (it prints up to 220 mm)", stood);
    }

    [Fact]
    public async Task A_mesh_is_said_not_checked()
    {
        var box = File("box.swarf");
        await Program.Run(["new", box], Data);
        await Program.Run(["add", box, "Box", "length=10 mm", "width=10 mm", "height=10 mm"], Data);
        await Program.Run(["export", box, "stl", "--out", File("box.stl")], Data);
        var graph = File("mesh.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["import", graph, File("box.stl")], Data);
        var refused = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["print-check", graph], Data));
        Assert.Contains("(swarf.print-mesh)", refused.Message);
        Assert.Contains("Mesh to solid", refused.Message);
    }

    /// <summary>Times of the checks on the kept bracket, a plate of 100 holes and a hollow part, for the report: written
    /// to the file <c>SWARF_PRINT_TIMES</c> names, and nothing checked by them.</summary>
    [Fact]
    public async Task Times_for_the_report()
    {
        if (Environment.GetEnvironmentVariable("SWARF_PRINT_TIMES") is not { Length: > 0 } output)
        {
            return;
        }

        var lines = new List<string>();
        void Time(string name, Func<PrintFound> run)
        {
            var clock = Stopwatch.StartNew();
            var found = run();
            lines.Add($"{name}: {clock.ElapsedMilliseconds} ms, {found.Samples.Measured:N0} points, {found.Regions.Count} regions");
        }

        var bracket = await Worked(Examples.Bracket());
        var shape = (Kerf.Modeling.Part)((PartValue)bracket.ResultOf(GraphResult.Of(bracket)!.Id)!).Part;
        Time("bracket", () => PrintGeometry.Check([new PrintItem(shape, [0])], -System.Numerics.Vector3.UnitZ, PrintLimits.Default, cancellationToken: Token));
        Kerf.Topology.Shape plate = global::Kerf.Construction.Primitives.Box(110, 110, 5).Value.Shape;
        var holes = Enumerable.Range(0, 100).Select(i => (Kerf.Topology.Shape)global::Kerf.Construction.Primitives.Cylinder(1.5, 5, Frame3D.At(new Kerf.Geometry.Point3D(10 + 10 * (i % 10), 10 + 10 * (i / 10), 0))).Value.Shape).ToList();
        plate -= holes;
        Time("100-hole plate", () => PrintGeometry.Check([new PrintItem(new Kerf.Modeling.Part(plate), [0])], -System.Numerics.Vector3.UnitZ, PrintLimits.Default, cancellationToken: Token));
        Kerf.Topology.Shape hollow = global::Kerf.Construction.Primitives.Box(60, 40, 30).Value.Shape - global::Kerf.Construction.Primitives.Box(56, 36, 28).Value.Shape.Moved(Placement.Translation(new Kerf.Geometry.Vector3D(2, 2, 2)));
        Time("open box, walls 2 mm", () => PrintGeometry.Check([new PrintItem(new Kerf.Modeling.Part(hollow), [0])], -System.Numerics.Vector3.UnitZ, PrintLimits.Default, cancellationToken: Token));
        await System.IO.File.WriteAllLinesAsync(output, lines, Token);
    }
}
