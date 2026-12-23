using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What a Joint frame remembers, followed from edit to edit (C34; <see cref="Takings"/>): its places go with the part while nothing is said of it,
/// and once something is, that is written down beside them and stands until it is answered. Every step here is looked at twice, as the document
/// open says it, and as it says it saved and opened again.
/// </summary>
public sealed class FrameFollowTests
{
    private const string Over = "turned over, about Y", Standing = "Said after an earlier change, and not answered yet: ";

    // The reviewer's plate: three holes of 5 mm and one of 6, then turned.
    private static readonly Node Plate = Assembled.Box("plate", 60, 40, 10).WithArgument("align", Word("centre"));
    private static readonly Node[] Holes = [.. new[] { (-20, -10, 5), (20, -10, 5), (-20, 10, 5), (20, 10, 6) }.SelectMany((h, i) => Hole($"hole{i}", h.Item1, h.Item2, h.Item3))];
    private static readonly Node[] Cuts = Cut(Plate, Holes);
    private static readonly Node Turned = Assembled.N("op.rotate", ("shape", Assembled.Ref(Cuts[^1])), ("axis", new Literal(AxisValue.Named("Y")!)), ("angle", Assembled.Deg(0))).WithName("turned");
    private static readonly Node Lid = Assembled.Part("lid", Turned);
    private static readonly Node Hinge = Frame(Lid, ".Where(GeomType.Plane).GroupBy(Axis.Z).Last()");
    private static readonly Node Box = Assembled.Assembly("box", Lid, Hinge);
    private static readonly Graph Model = Graph.Of([Plate, .. Holes, .. Cuts, Turned, Box]);

    private static Literal Word(string choice) => new(new ChoiceValue(choice));

    private static Node[] Hole(string name, double x, double y, double diameter)
    {
        var pin = Assembled.N("part.cylinder", ("diameter", Assembled.Mm(diameter)), ("height", Assembled.Mm(50)), ("align", Word("centre"))).WithName(name + " pin");
        return [pin, Assembled.N("op.move", ("shape", Assembled.Ref(pin)), ("by", Literals.Vector(x, y, 0))).WithName(name)];
    }

    private static Node[] Cut(Node from, Node[] holes)
    {
        var made = new List<Node>();
        foreach (var hole in holes.Where(h => h.Operation == "op.move"))
        {
            made.Add(Assembled.N("op.cut", ("target", Assembled.Ref(made.Count == 0 ? from : made[^1])), ("tool", Assembled.Ref(hole))).WithName("cut " + hole.Name));
        }

        return [.. made];
    }

    private static Node Frame(Node part, string rule, string points = "out") =>
        Assembled.N(Flow.JointFrame, ("pick", new Selector(Selects.Faces, Assembled.Ref(part), SelectorSteps.Parse(rule), null)), ("points", Word(points))).WithName("hinge");

    private static Func<AppState, AppState> Turn(double angle) => s => Commands.SetArgument(s, Turned.Id, "angle", Assembled.Deg(angle));

    private static Func<AppState, AppState> Length(double length) => s => Commands.SetArgument(s, Plate.Id, "length", Assembled.Mm(length));

    private static Func<AppState, AppState> Zero(string from) => s => Commands.SetArgument(s, Hinge.Id, "zero", Word(from));

    // A document in a store, worked out after each change.
    private sealed class Document
    {
        private AppStore _store = new(a => a());

        public AppState State => _store.State;

        public static async Task<Document> Of(Graph graph)
        {
            var d = new Document();
            await d.Open(graph);
            return d;
        }

        private async Task Open(Graph graph)
        {
            _store = new AppStore(a => a());
            _store.Dispatch(_ => Commands.Opened(graph, "followed.swarf"));
            await FrameSweepTests.Settled(_store);
        }

        public Task Reopen() => Open(GraphFile.Read(GraphFile.Write(State.Graph)));

        public FrameMemory.Held Held(NodeId? frame = null) => State.Graph[frame ?? Hinge.Id].Taken!.Expect!.Framed!;

        // What the frame itself says, not its selector.
        public string Says(NodeId? frame = null) => Says(_store, frame);

        private static string Says(AppStore store, NodeId? frame) => store.State.ResultOf(frame ?? Hinge.Id) switch
        {
            JointFrameValue f => string.Join(" | ", f.Warnings.Select(w => w.Message).Where(m => !m.StartsWith("Face or edge: ", StringComparison.Ordinal))),
            ErrorValue => "an error",
            _ => "gone",
        };

        // Changed, and what every frame then says, which a copy saved and opened says too.
        public async Task<string> Do(Func<AppState, AppState> edit, NodeId? frame = null)
        {
            _store.Dispatch(edit);
            await FrameSweepTests.Settled(_store);
            var opened = await Opened(State.Graph);
            foreach (var f in State.Graph.EveryNode().Where(n => n.Operation == Flow.JointFrame))
            {
                Assert.Equal(Says(f.Id), Says(opened, f.Id));
                Assert.Equal(State.Graph[f.Id].Taken, opened.State.Graph[f.Id].Taken);
            }

            return Says(frame);
        }

        private static async Task<AppStore> Opened(Graph graph)
        {
            var store = new AppStore(a => a());
            store.Dispatch(_ => Commands.Opened(GraphFile.Read(GraphFile.Write(graph)), "again.swarf"));
            await FrameSweepTests.Settled(store);
            return store;
        }
    }

    [Fact]
    public async Task A_part_turned_over_goes_on_being_said_whatever_is_changed_next()
    {
        var d = await Document.Of(Model);
        Assert.Contains(Over, await d.Do(Turn(180)));
        Assert.Null(d.Held().Doubt); // said of what is remembered, and so not written yet
        foreach (var next in new[] { Length(62), Zero("y"), Zero("x"), s => Commands.SetArgument(s, Plate.Id, "width", Assembled.Mm(44)), Length(70) })
        {
            var said = await d.Do(next);
            Assert.StartsWith(Standing, said);
            Assert.Contains(Over, said);
            Assert.Contains(Over, d.Held().Doubt);
            await d.Reopen();
        }

        // The part back as it was answers it, and only that: turned back alone, it is still another size than it was.
        Assert.StartsWith(Standing, await d.Do(Turn(0)));
        Assert.StartsWith(Standing, await d.Do(Length(60)));
        Assert.Equal("", await d.Do(s => Commands.SetArgument(s, Plate.Id, "width", Assembled.Mm(40))));
        // It is gone from the file at the edit after.
        Assert.Equal("", await d.Do(Length(61)));
        Assert.Null(d.Held().Doubt);

        // And remembering it, or another pick.
        await d.Do(Turn(180));
        Assert.StartsWith(Standing, await d.Do(Length(62)));
        Assert.Equal("", await d.Do(s => Commands.Remember(s, Hinge.Id, SelectorPlace.Taken)));
        Assert.Equal("", await d.Do(Length(64)));
        Assert.Contains(Over, await d.Do(Turn(0)));
        Assert.StartsWith(Standing, await d.Do(Length(66)));
        Assert.Equal("", await d.Do(s => Commands.SetArgument(s, Hinge.Id, "pick", new Selector(Selects.Faces, Assembled.Ref(Lid), SelectorSteps.Parse(".Where(GeomType.Plane).GroupBy(Axis.Z).First()"), null))));
        Assert.Equal("", await d.Do(Length(68)));
    }

    [Fact]
    public async Task A_hole_gone_from_under_its_frame_goes_on_being_said()
    {
        var plate = Assembled.Box("plate", 40, 25, 8).WithArgument("align", Word("centre"));
        Node[] holes = [.. Hole("left", -10, 0, 5), .. Hole("right", 10, 0, 5)];
        var cuts = Cut(plate, holes);
        var lid = Assembled.Part("lid", cuts[^1]);
        var graph = Graph.Of([plate, .. holes, .. cuts, Assembled.Assembly("box", lid, Frame(lid, ".Where(GeomType.Cylinder).GroupBy(Axis.X).Last()", "plus-z") with { Id = Hinge.Id })]);
        foreach (var (node, input, was, now) in new[]
        {
            (plate.Id, "height", (Argument)Assembled.Mm(8), (Argument)Assembled.Mm(10)), (plate.Id, "length", Assembled.Mm(40), Assembled.Mm(44)), (plate.Id, "width", Assembled.Mm(25), Assembled.Mm(27)),
            (holes[1].Id, "by", Literals.Vector(-10, 0, 0), Literals.Vector(-8, 0, 0)),
        })
        {
            var d = await Document.Of(graph);
            Assert.NotEqual("", await d.Do(s => Commands.Suppress(s, cuts[^1].Id, true)));
            await d.Reopen();
            Assert.StartsWith(Standing, await d.Do(s => Commands.SetArgument(s, node, input, now)));
            Assert.StartsWith(Standing, await d.Do(s => Commands.Suppress(s, cuts[^1].Id, false)));
            Assert.Equal("", await d.Do(s => Commands.SetArgument(s, node, input, was)));
        }
    }

    [Fact]
    public async Task Undo_and_redo_bring_what_was_remembered_and_what_was_doubted()
    {
        var d = await Document.Of(Model);
        var first = d.Held();
        Assert.Equal("", await d.Do(Length(62)));
        Assert.Equal(first, d.Held()); // where it was before the last edit
        Assert.Equal("", await d.Do(Length(64)));
        Assert.NotEqual(first, d.Held());
        Assert.Contains(Over, await d.Do(Turn(180)));
        Assert.StartsWith(Standing, await d.Do(Length(66)));
        var doubted = d.Held();
        // An edit is one step, with what it wrote down.
        Assert.StartsWith("Its part now lies", await d.Do(Commands.Undo));
        Assert.Null(d.Held().Doubt);
        Assert.Equal("", await d.Do(Commands.Undo));
        Assert.Equal("", await d.Do(Commands.Undo));
        Assert.Equal(first, d.Held());
        Assert.Equal("", await d.Do(Commands.Redo));
        Assert.StartsWith("Its part now lies", await d.Do(Commands.Redo));
        Assert.StartsWith(Standing, await d.Do(Commands.Redo));
        Assert.Equal(doubted, d.Held());
        // Undone to where it was said and gone on from there, it is written all the same.
        await d.Do(Commands.Undo);
        Assert.StartsWith(Standing, await d.Do(Length(50)));
    }

    [Fact]
    public async Task An_edit_made_before_the_last_was_worked_out_keeps_what_was_remembered()
    {
        // Two edits with nothing worked out between them, as a drag or a quick second change makes.
        var d = await Document.Of(Model);
        await d.Do(Length(62));
        await d.Do(Length(64));
        var held = d.Held();
        await d.Do(s => Length(68)(Length(66)(s)));
        var at64 = d.Held(); // the first of the two was made with the plate at 64 worked out; the second had nothing of 66
        Assert.NotEqual(held, at64);
        await d.Do(s => Length(72)(Length(70)(s)));
        Assert.NotEqual(at64, d.Held());
        // The gap C34 names: turned over and made longer before the turn was worked out, it is compared over both at once, and here that says
        // nothing. (Said one day, so much the better: C34 and the node's help then say less.)
        Assert.Equal("", await d.Do(s => Length(74)(Turn(180)(s))));
        // What is doubted stands through any number of them.
        Assert.Contains(Over, await d.Do(Turn(0)));
        Assert.StartsWith(Standing, await d.Do(Length(76)));
        var doubted = d.Held();
        Assert.StartsWith(Standing, await d.Do(s => Zero("y")(Length(80)(Length(78)(s)))));
        Assert.Equal(doubted, d.Held());
        // And an error between keeps both.
        Assert.Equal("an error", await d.Do(s => Commands.SetArgument(s, Plate.Id, "length", Assembled.Mm(-1))));
        Assert.Equal(doubted, d.Held());
        Assert.StartsWith(Standing, await d.Do(Length(80)));
        Assert.Equal(doubted, d.Held());
    }

    [Fact]
    public async Task Looking_and_naming_answer_nothing()
    {
        var d = await Document.Of(Model);
        var first = d.Held();
        Func<AppState, AppState>[] looks =
        [
            s => Commands.Select(s, Hinge.Id), s => Commands.Rename(s, Hinge.Id, "axis"), s => Commands.Rename(s, Lid.Id, "cover"), s => Commands.Rename(s, Turned.Id, "laid"), s => Commands.Select(s, Plate.Id),
            s => Commands.View(s, v => v with { HiddenEdges = !v.HiddenEdges }), s => Commands.SetArgument(s, Lid.Id, "grounded", new Literal(new BooleanValue(true))),
            s => Commands.SetArgument(s, Lid.Id, "offset", Literals.Vector(5, 0, 0)), s => Commands.Rename(s, Hinge.Id, "hinge"),
        ];
        Assert.Contains(Over, await d.Do(Turn(180)));
        foreach (var look in looks)
        {
            Assert.Contains(Over, await d.Do(look));
            Assert.Equal(first with { Doubt = d.Held().Doubt }, d.Held());
        }

        await d.Reopen();
        foreach (var look in looks)
        {
            Assert.StartsWith(Standing, await d.Do(look));
        }

        Assert.StartsWith(Standing, await d.Do(Length(62)));
    }

    [Fact]
    public async Task A_copy_carries_what_its_frame_remembered_and_doubted()
    {
        async Task<(Document D, Clip Clip)> Copied(params Func<AppState, AppState>[] before)
        {
            var d = await Document.Of(Model);
            foreach (var edit in before)
            {
                await d.Do(edit);
            }

            return (d, Clip.Of(d.State, [Hinge.Id])!);
        }

        // Pasted after the frame's part, or after the frame.
        async Task<NodeId> Paste(Document d, Clip clip)
        {
            await d.Do(s =>
            {
                var (pasted, refused) = Commands.Paste(Commands.Select(s, s.Graph.Find(Hinge.Id) is null ? Lid.Id : Hinge.Id), Assembled.Registry, clip);
                Assert.Null(refused);
                return pasted;
            });
            return d.State.Graph.EveryNode().Last(n => n.Operation == Flow.JointFrame).Id;
        }

        Func<AppState, AppState> cut = s => Commands.DeleteNode(s, Hinge.Id, Assembled.Registry);

        // Nothing doubted: nor is the copy, and each is said of for itself from then on.
        var (d, clip) = await Copied(Length(62), Length(64));
        var copy = await Paste(d, clip);
        Assert.NotEqual(Hinge.Id, copy);
        Assert.Equal(("", ""), (d.Says(), d.Says(copy)));
        await d.Reopen();
        Assert.Contains(Over, await d.Do(Turn(180), copy));
        Assert.StartsWith(Standing, await d.Do(Length(66), copy));
        Assert.StartsWith(Standing, d.Says());
        Assert.Equal("", await d.Do(s => Commands.Remember(s, copy, SelectorPlace.Taken), copy));
        Assert.StartsWith(Standing, d.Says());
        Assert.Equal("", await d.Do(Length(68), copy));
        Assert.StartsWith(Standing, d.Says());

        // Copied, then the part turned over: the copy is of the frame there was, on the part as it is now.
        (d, clip) = await Copied(Length(62));
        await d.Do(Turn(180));
        Assert.Contains(Over, d.Says(await Paste(d, clip)));
        Assert.StartsWith(Standing, await d.Do(Length(66), d.State.Graph.EveryNode().Last(n => n.Operation == Flow.JointFrame).Id));

        // In doubt, and so is the copy; pasted, duplicated, or cut and pasted.
        (d, clip) = await Copied(Turn(180));
        Assert.Contains(Over, d.Says(await Paste(d, clip)));
        Assert.StartsWith(Standing, d.Says(await Paste(d, clip)));
        await d.Reopen();
        Assert.Contains(Over, await d.Do(s => Commands.Duplicate(s, Assembled.Registry, Hinge.Id)));
        Assert.All(d.State.Graph.EveryNode().Where(n => n.Operation == Flow.JointFrame), f => Assert.Contains(Over, d.Says(f.Id)));
        (d, clip) = await Copied(Turn(180));
        Assert.Equal("gone", await d.Do(cut));
        Assert.Contains(Over, d.Says(await Paste(d, clip)));

        // Cut and pasted with nothing else changed, it is as it was; the part changed between, nothing can say what the copy was of.
        (d, clip) = await Copied(Length(62), Length(64));
        Assert.Equal("gone", await d.Do(cut));
        copy = await Paste(d, clip);
        Assert.Equal("", d.Says(copy));
        Assert.Equal("", await d.Do(Length(66), copy));
        Assert.Contains(Over, await d.Do(Turn(180), copy));
        (d, clip) = await Copied(Length(62));
        Assert.Equal("gone", await d.Do(cut));
        await d.Do(Turn(180));
        await d.Do(Length(70));
        copy = await Paste(d, clip);
        Assert.Contains("It was pasted from a copy", d.Says(copy));
        await d.Reopen();
        Assert.Contains("It was pasted from a copy", await d.Do(Length(72), copy));
        Assert.Equal("", await d.Do(s => Commands.Remember(s, copy, SelectorPlace.Taken), copy));
    }

    [Fact]
    public async Task Small_turns_of_its_face_add_up_from_the_first()
    {
        // A face cut at a slope that the frame is on, a degree and a half more at a time.
        var plate = Assembled.Box("plate", 60, 40, 20).WithArgument("align", Word("centre"));
        var tool = Assembled.Box("tool", 200, 200, 40).WithArgument("align", Word("centre"));
        var slope = Assembled.N("op.rotate", ("shape", Assembled.Ref(tool)), ("axis", new Literal(AxisValue.Named("Y")!)), ("angle", Assembled.Deg(0))).WithName("slope");
        var raised = Assembled.N("op.move", ("shape", Assembled.Ref(slope)), ("by", Literals.Vector(0, 0, 25))).WithName("raised");
        var cut = Assembled.N("op.cut", ("target", Assembled.Ref(plate)), ("tool", Assembled.Ref(raised))).WithName("sloped");
        var lid = Assembled.Part("lid", cut);
        var d = await Document.Of(Graph.Of(plate, tool, slope, raised, cut, Assembled.Assembly("box", lid, Frame(lid, ".Where(GeomType.Plane).GroupBy(Axis.Z).Last()") with { Id = Hinge.Id })));
        foreach (var (angle, quiet) in new[] { (1.5, true), (3, true), (4.5, true), (6, false) })
        {
            var said = await d.Do(s => Commands.SetArgument(s, slope.Id, "angle", Assembled.Deg(angle)));
            Assert.True(quiet == (said == ""), $"{angle}: {said}");
            await d.Reopen();
        }

        Assert.StartsWith(Standing, await d.Do(s => Commands.SetArgument(s, plate.Id, "length", Assembled.Mm(62))));
    }
}
