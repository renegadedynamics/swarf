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

    private static Literal Plain(double n) => new(new NumberValue(n, Dimension.None));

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
        // Turned over and made longer before the turn was worked out, it is compared over both at once, and the turn is said all the same (it
        // went unsaid until 23 December 2026; other such pairs may still, as C34 and the node's help say).
        Assert.Contains(Over, await d.Do(s => Length(74)(Turn(180)(s))));
        // What is doubted stands through any number of them.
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

    // A disc with a bore, a pocket off its middle that says how it lies, and holes round it, the frame on the one furthest along X.
    private static async Task<(Document D, Func<double, Func<AppState, AppState>> From)> Ringed(int count)
    {
        var disc = Assembled.N("part.cylinder", ("diameter", Assembled.Mm(80)), ("height", Assembled.Mm(8)), ("align", Word("centre"))).WithName("disc");
        var pocket = Assembled.Box("pocket", 8, 6, 4).WithArgument("align", Word("centre"));
        var there = Assembled.N("op.move", ("shape", Assembled.Ref(pocket)), ("by", Literals.Vector(0, 16, 4))).WithName("there");
        var pocketed = Assembled.N("op.cut", ("target", Assembled.Ref(disc)), ("tool", Assembled.Ref(there))).WithName("pocketed");
        Way At(double from, int i) => new(31 * Math.Cos((from + (360.0 * i / count)) * Math.PI / 180), 31 * Math.Sin((from + (360.0 * i / count)) * Math.PI / 180));
        Node[] holes = [.. Hole("bore", 0, 0, 16), .. Enumerable.Range(0, count).SelectMany(i => Hole($"ring{i}", At(10, i).X, At(10, i).Y, 5))];
        var cuts = Cut(pocketed, holes);
        var lid = Assembled.Part("lid", cuts[^1]);
        var hinge = Frame(lid, ".Where(GeomType.Cylinder).GroupBy(Axis.X).Last()", "plus-z") with { Id = Hinge.Id };
        var d = await Document.Of(Graph.Of([disc, pocket, there, pocketed, .. holes, .. cuts, Assembled.Assembly("box", lid, hinge)]));
        var moves = holes.Where(h => h.Operation == "op.move").Skip(1).ToArray();
        // Every hole in one edit, as one figure they were all placed by would.
        return (d, from => s => Commands.Edit(s, s.Graph.ReplaceAll([.. moves.Select((m, i) => s.Graph[m.Id].WithArgument("by", Literals.Vector(At(from, i).X, At(from, i).Y, 0)))])));
    }

    private readonly record struct Way(double X, double Y);

    [Fact]
    public async Task A_ring_of_holes_begun_elsewhere_that_leaves_the_frame_on_another_is_said()
    {
        const string moved = "The things like the one it was taken from have moved, and this may now be on another of them";
        var (d, from) = await Ringed(4);
        Assert.Equal("", await d.Do(from(40))); // on the same one, 30° round
        var said = await d.Do(from(70)); // and now on the next, at −20°
        Assert.Contains(moved, said);
        Assert.Contains("the one it was on looks to be at (10.6, 29.13, 0) mm", said);
        await d.Reopen();
        Assert.StartsWith(Standing, await d.Do(from(75)));
        Assert.Equal("", await d.Do(s => Commands.Remember(s, Hinge.Id, SelectorPlace.Taken)));
        Assert.Equal("", await d.Do(from(80)));

        // Turned by more than half the way to the next, the ring is as it would be turned the other way by less: on the nearest, nothing is said.
        (d, from) = await Ringed(4);
        Assert.Equal("", await d.Do(from(70)));
    }

    private static Func<AppState, AppState> In(NumberUnit unit) => s => Commands.Edit(s, s.Graph with { Settings = s.Graph.Settings with { Length = unit } });

    // What was said is written down with its lengths, not only as words: said in the unit the document has when it is read, in a
    // file that holds none of the characters that carry them.
    [Fact]
    public async Task What_was_said_is_in_the_documents_unit_whenever_that_is_changed()
    {
        const string mm = "the one it was on looks to be at (10.6, 29.13, 0) mm", inches = "the one it was on looks to be at (0.4174, 1.1469, 0) in";
        var (d, from) = await Ringed(4);
        await d.Do(from(40));
        await d.Do(from(70));
        var said = await d.Do(from(75));
        Assert.StartsWith(Standing, said);
        Assert.Contains(mm, said);
        var file = GraphFile.Write(d.State.Graph);
        Assert.Contains("\"doubt\": [\"Said after an earlier change", file);
        Assert.DoesNotContain(file, c => c is >= '\uFDD0' and <= '\uFDEF');

        await d.Reopen();
        var now = await d.Do(In(NumberUnit.Inch));
        Assert.StartsWith(Standing, now);
        Assert.Contains(inches, now);
        Assert.DoesNotContain("mm", now);
        await d.Reopen();
        Assert.Equal(now, d.Says());
        Assert.Contains(inches, await d.Do(from(80)));
        Assert.Equal(said, await d.Do(In(NumberUnit.Millimetre))); // to the letter

        // Written down in a document in inches, it is the same.
        (d, from) = await Ringed(4);
        await d.Do(In(NumberUnit.Inch));
        await d.Do(from(40));
        Assert.Contains(inches, await d.Do(from(70)));
        Assert.Contains(inches, await d.Do(from(75)));
        Assert.Equal(said, await d.Do(In(NumberUnit.Millimetre)));
        Assert.Equal("", await d.Do(s => Commands.Remember(s, Hinge.Id, SelectorPlace.Taken)));
    }

    // Remembering the pick still answers what was said of the pick alone, written down with a length in it.
    [Fact]
    public async Task A_picks_doubt_with_a_length_is_known_for_the_picks_and_said_in_the_unit()
    {
        var d = await Document.Of(Model);
        var (then, words) = (d.Held(), $"It was at ({InWords.Figure(25.4, "25.4")}, {InWords.Figure(0, "0")}) mm.");
        var held = FrameMemory.Followed(then, then with { Of = [1, 2, 3], How = ["plus-z", .. then.How.Skip(1)] }, words);
        Assert.Equal(FrameMemory.PickDoubted + words, held.Doubt);
        await d.Do(Length(62)); // the part as it was would answer it
        var graph = d.State.Graph;
        var hinge = graph[Hinge.Id];
        d = await Document.Of(GraphFile.Read(GraphFile.Write(graph.Replace(hinge with { Taken = hinge.Taken!.Paid(hinge.Taken.Expect! with { Framed = held }) }))));
        Assert.Equal(held.Doubt, d.Held().Doubt);
        Assert.EndsWith("It was at (25.4, 0) mm.", d.Says());
        Assert.EndsWith("It was at (1, 0) in.", await d.Do(In(NumberUnit.Inch)));
        await d.Do(s => Commands.Remember(s, Hinge.Id, "pick"));
        Assert.Null(d.Held().Doubt);
    }

    [Fact]
    public async Task What_its_pick_was_warned_of_stands_until_it_is_answered()
    {
        const string pick = "Its face or edge was warned of after an earlier change, and that isn't answered yet: ";
        Task<string> Sets(Document d, string name, double mm) => d.Do(s => Commands.SetArgument(s, s.Graph.EveryNode().Single(n => n.Name == name).Id, name == "disc" ? "height" : "diameter", Assembled.Mm(mm)));
        async Task<(Document, Func<double, Func<AppState, AppState>>)> Warned()
        {
            var (d, from) = await Ringed(8);
            Assert.DoesNotContain(d.State.ResultOf(Hinge.Id)!.Warnings, w => w.Code == BuiltIn.SelectionChanged);
            await d.Do(from(25));
            Assert.Contains(d.State.ResultOf(Hinge.Id)!.Warnings, w => w.Code == BuiltIn.SelectionChanged);
            return (d, from);
        }

        // 10° to 25° puts it on the next hole along, and 40° puts that next to where the first was: its pick alone would say nothing then.
        var (d, from) = await Warned();
        Assert.NotEqual("", await d.Do(from(40)));
        Assert.NotNull(d.Held().Doubt);
        await d.Reopen();
        Assert.NotEqual("", await Sets(d, "disc", 9));
        Assert.Equal("", await d.Do(s => Commands.Remember(s, Hinge.Id, SelectorPlace.Taken)));
        Assert.DoesNotContain(d.State.ResultOf(Hinge.Id)!.Warnings, w => w.Code == BuiltIn.SelectionChanged); // both at once
        Assert.Equal("", await Sets(d, "disc", 10));

        // One of the pick's alone, the frame having nothing to say itself: the bore through a disc's middle goes, and what is nearest there is
        // then the disc's own round side, about the same point.
        var disc = Assembled.N("part.cylinder", ("diameter", Assembled.Mm(60)), ("height", Assembled.Mm(8)), ("align", Word("centre"))).WithName("disc");
        Node[] bored = [.. Hole("bore", 0, 0, 5)];
        var pocket = Assembled.Box("pocket", 8, 6, 20).WithArgument("align", Word("centre"));
        var there = Assembled.N("op.move", ("shape", Assembled.Ref(pocket)), ("by", Literals.Vector(5, 16, 0))).WithName("there");
        var cuts = Cut(disc, [.. bored, there]);
        var lid = Assembled.Part("lid", cuts[^1]);
        var hinge = Frame(lid, ".Where(GeomType.Cylinder).Near(0, 0, 0)", "plus-z") with { Id = Hinge.Id };
        d = await Document.Of(Graph.Of([disc, .. bored, pocket, there, .. cuts, Assembled.Assembly("box", lid, hinge)]));
        Assert.Equal("", d.Says());
        await d.Do(s => Commands.Edit(s, s.Graph.Replace(s.Graph[bored[1].Id].WithArgument("by", Literals.Vector(100, 0, 0)))));
        Assert.Contains(d.State.ResultOf(Hinge.Id)!.Warnings, w => w.Code == BuiltIn.SelectionChanged);
        Assert.StartsWith(pick, await Sets(d, "disc", 9));
        Assert.StartsWith(pick, await Sets(d, "disc", 10));
        // Remembering the pick answers what was only ever said of the pick.
        Assert.Equal("", await d.Do(s => Commands.Remember(s, Hinge.Id, "pick")));
        Assert.Equal("", await Sets(d, "disc", 11));
        Assert.Null(d.Held().Doubt);
    }

    [Fact]
    public async Task Remembering_the_pick_doesnt_answer_that_the_part_was_turned()
    {
        var d = await Document.Of(Model);
        await d.Do(Turn(180));
        Assert.StartsWith(Standing, await d.Do(Length(62)));
        Assert.StartsWith(Standing, await d.Do(s => Commands.Remember(s, Hinge.Id, "pick")));
    }

    [Fact]
    public async Task Remembering_while_the_model_is_worked_out_says_why_it_does_nothing()
    {
        var d = await Document.Of(Model);
        var pending = Commands.Remember(Length(62)(d.State), Hinge.Id, SelectorPlace.Taken);
        Assert.Contains("the model is still being worked out", pending.Refusal);
        Assert.Equal(d.Held(), pending.Graph[Hinge.Id].Taken!.Expect!.Framed);
    }

    [Fact]
    public async Task A_shape_and_its_assembly_copied_together_keep_what_they_had()
    {
        var d = await Document.Of(Model);
        await d.Do(Length(62));
        var clip = Clip.Of(d.State, [.. d.State.Graph.Nodes.Select(n => n.Id)])!;
        await d.Do(Length(64));
        await d.Do(Turn(180));
        await d.Do(s =>
        {
            var (pasted, refused) = Commands.Paste(Commands.Select(s, Box.Id), Assembled.Registry, clip);
            Assert.Null(refused);
            return pasted;
        });
        var copy = d.State.Graph.EveryNode().Last(n => n.Operation == Flow.JointFrame).Id;
        Assert.NotEqual(Hinge.Id, copy);
        Assert.Contains(Over, d.Says());
        Assert.Equal("", d.Says(copy));
        Assert.Equal("", await d.Do(Length(66), copy));
    }

    [Fact]
    public async Task A_part_made_larger_and_turned_at_once_isnt_given_a_turn_it_didnt_make()
    {
        var plate = Assembled.Box("plate", 80, 60, 6).WithArgument("align", Word("centre"));
        Node[] holes = [.. Hole("a", -30, -20, 6), .. Hole("b", 0, -20, 6), .. Hole("c", -30, 20, 6), .. Hole("d", 30, -20, 6)];
        var cuts = Cut(plate, holes);
        var notch = Assembled.Box("notch", 20, 20, 60).WithArgument("align", Word("centre"));
        var there = Assembled.N("op.move", ("shape", Assembled.Ref(notch)), ("by", Literals.Vector(30, 20, 0))).WithName("notch there");
        var notched = Assembled.N("op.cut", ("target", Assembled.Ref(cuts[^1])), ("tool", Assembled.Ref(there))).WithName("notched");
        var scale = Assembled.N("op.scale", ("shape", Assembled.Ref(notched)), ("factor", Plain(1))).WithName("scale");
        var turned = Assembled.N("op.rotate", ("shape", Assembled.Ref(scale)), ("axis", new Literal(AxisValue.Named("Z")!)), ("angle", Assembled.Deg(0))).WithName("turned");
        var lid = Assembled.Part("lid", turned);
        var graph = Graph.Of([plate, .. holes, .. cuts, notch, there, notched, scale, turned, Assembled.Assembly("box", lid, Frame(lid, ".Where(GeomType.Plane).GroupBy(Axis.Z).Last()") with { Id = Hinge.Id })]);
        AppState Larger(AppState s) => Commands.SetArgument(s, scale.Id, "factor", Plain(1.5));
        AppState Quarter(AppState s) => Commands.SetArgument(s, turned.Id, "angle", Assembled.Deg(-90));

        // Two changes seen as one: that it was turned is said, and not about which axis, which would be a guess and was the wrong one.
        var d = await Document.Of(graph);
        var said = await d.Do(s => Quarter(Larger(s)));
        Assert.Contains("turned or mirrored", said);
        Assert.DoesNotContain("about X", said);

        // Each by itself is told.
        d = await Document.Of(graph);
        Assert.Equal("", await d.Do(Larger));
        Assert.Contains("90° about Z", await d.Do(Quarter));
    }
}
