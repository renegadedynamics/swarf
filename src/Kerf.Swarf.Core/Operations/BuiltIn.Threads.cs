using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// A thread cut on a cylinder (proposed, 22 November 2026): a bolt, a stud, a bottle's neck. Not a hole, so its own
/// operation, sharing the Hole's thread table and the form and checks (<see cref="Threads"/>): picked on the cylinder's
/// round face, as a Shell's openings are, which says which solid it cuts.
/// </summary>
public static partial class BuiltIn
{
    /// <summary>The warning of a Scale of a solid with threads: they are no standard size any more.</summary>
    public const string ScaleThread = "swarf.scale-thread";

    /// <summary>A fillet or a chamfer too large for a threaded hole's mouth with no lead-in (round 5 of the review).</summary>
    public const string ThreadMouth = "swarf.thread-mouth";

    /// <summary>The warning of a mirror of a solid with threads: their hand is turned.</summary>
    public const string MirrorThread = "swarf.mirror-thread";

    /// <summary>
    /// A mirror's warning where a thread was cut upstream (proposed, 22 November 2026): a mirror turns a right-hand thread
    /// into a left-hand one, so the mirrored copy of a threaded hole takes no right-hand screw, and nothing about the solid
    /// says so. Said rather than mended: re-making the thread in the copy would make the mirror something other than a
    /// mirror, and a left-hand copy may be meant. Known from the threads the mirrored solid carries
    /// (<see cref="PartValue.Threads"/>), as the solid's faces can't tell: so a Kind chosen by a Choice node, a thread made in
    /// a function or a loop, and a pattern of threaded parts are all seen, and a plain solid mirrored onto a threaded target
    /// says nothing. <paramref name="threads"/> are the mirrored copies' threads, their hand as mirrored.
    /// </summary>
    public static Notice MirroredThreads(string doing, IReadOnlyList<ThreadMark> threads)
    {
        var groups = threads.GroupBy(t => (t.Node, t.Size, t.LeftHanded)).Select(g =>
            $"{(g.Count() == 1 ? "the" : $"{g.Count()}")} {g.Key.Size} thread{(g.Count() == 1 ? "" : "s")} of {g.Key.Node}, now {(g.Key.LeftHanded ? "left" : "right")}-hand").ToList();
        var left = threads.Any(t => t.LeftHanded);
        return new(MirrorThread,
            $"The {doing.ToLowerInvariant()} turns the hand of what it mirrors: {Telling(groups)}." +
            (left ? " A left-hand thread takes no ordinary screw or nut." : " Mirrored twice, they are right-hand again."))
        {
            Try = left
                ? "Mirror the part before its threads are cut, then cut them in the whole part with their own Hole or Thread; or, if a left-hand thread " +
                  "is meant in the copy, keep it."
                : "Nothing need change if right-hand threads are meant.",
        };
    }

    // A thread's size as a mark names it: a row's key, or "custom" for one typed.
    private static string ThreadName(string size) => size == "this size" ? "custom" : size;

    /// <summary>
    /// A thread's place (<see cref="ThreadPlace"/>) from where <see cref="Threads"/> cut it: its frame, its turn about the
    /// axis and where the screw's form is anchored along it (the crest at the turn's angle half a pitch above the screw's
    /// bottom, as <see cref="Threads.Measure"/> finds it), and the span its whole form fills.
    /// </summary>
    internal static ThreadPlace PlaceOf((Kerf.Modeling.Location Frame, double Phase, double Bottom, double From, double To, double Major, double Minor) w,
                                        double pitch, bool inside)
    {
        var p = new Kerf.Modeling.Plane(w.Frame);
        var z0 = w.Bottom + pitch / 2;
        var o = p.Origin + p.ZDir * z0;
        var across = p.XDir * Math.Cos(w.Phase) + p.YDir * Math.Sin(w.Phase);
        return new ThreadPlace((o.X, o.Y, o.Z), (p.ZDir.X, p.ZDir.Y, p.ZDir.Z), (across.X, across.Y, across.Z), w.From - z0, w.To - z0,
                               pitch, w.Major, w.Minor, inside);
    }

    private static string Telling(IReadOnlyList<string> names) =>
        names.Count == 1 ? names[0] : $"{string.Join("; ", names.Take(names.Count - 1))}; and {names[^1]}";

    private static ChoiceOption[] ThreadLengths => [new("whole", "Whole face"), new("to-length", "To a length")];

    private static Operation Thread() => new()
    {
        Id = "op.thread", DisplayName = "Thread", Category = "Features", Icon = "tornado", NameStem = "thread",
        Documentation = "A real thread cut on a solid's round face, for a printed bolt, a stud or a bottle's neck: from the face's free end, the " +
                        "standard's form made a little smaller (its Allowance) so it turns into a nut, with a chamfer to start it. For a thread " +
                        "inside a hole, use a Hole of the Kind Threaded. A thread takes a few seconds to cut; suppress it to work fastest on the rest of a part.",
        Parameters =
        [
            new Parameter("face", "Face", ValueKind.Faces)
            {
                Verb = "thread", NothingChosen = "nothing is threaded", Picking = "to thread",
                Documentation = "The cylinder's round face to cut the thread on, and so the solid to cut it into.",
            },
            ChoiceOf("thread", "Thread", HoleSizes, FirstThread) with
            {
                Table = TableKind.Threads,
                Documentation = "The thread (M5, M5x0.5, 1/4-20): its major diameter and pitch are read from the document's thread table, which a size " +
                                "is copied into from Swarf's when chosen. Custom gives them by hand.",
            },
            Length("major", "Major diameter", 3) with
            {
                OnlyWhen = new UsedWhen("thread", [CustomSize]),
                Documentation = "The thread's major diameter, its nominal size: 3 mm for an M3.",
            },
            Length("pitch", "Pitch", 0.5) with
            {
                OnlyWhen = new UsedWhen("thread", [CustomSize]),
                Documentation = "How far the thread rises in a turn: 0.5 mm for an M3.",
            },
            Length("allowance", "Allowance", FirstAllowance) with
            {
                MinimumExclusive = false,
                Documentation = "How much smaller than the standard the thread is cut, on its diameter, so a printed bolt turns into a nut: 0.2 mm " +
                                "suits most FDM printers, 0 the standard's own size.",
            },
            ChoiceOf("extent", "Extent", ThreadLengths, "whole") with
            {
                Documentation = "How far the thread goes from the face's free end: the whole face, or a length.",
            },
            Length("length", "Length", 10) with
            {
                OnlyWhen = new UsedWhen("extent", ["to-length"]),
                Documentation = "How long the thread is, from the face's free end: at least three turns, and no longer than the face.",
            },
            ChoiceOf("hand", "Hand", Hands, "right") with
            {
                Tucked = true,
                Documentation = "Which way the thread turns: right-hand, as nearly every screw is, or left-hand.",
            },
            new Parameter("chamfer", "Chamfered start", ValueKind.Boolean)
            {
                Default = new BooleanValue(true), Tucked = true,
                Documentation = "A 45° chamfer at the free end, down to the thread's root, so a nut starts straight.",
            },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("face", carriesOn: "face"),
        Evaluate = i => OfSolid(i.Faces("face"), "A thread is cut on", solid =>
        {
            var (size, major, pitch) = ThreadOf(i);
            double? length = i.Choice("extent") == "to-length" ? i.Number("length") : null;
            var said = new List<Threads.Finding>();
            var where = new List<(Kerf.Modeling.Location Frame, double Phase, double Bottom, double From, double To, double Major, double Minor)>();
            try
            {
                var cut = Threads.Threaded(solid, i.Faces("face").Faces, size, major, pitch, i.Number("allowance"), length, i.Choice("hand") == "left",
                    ((BooleanValue)i["chamfer"]).Boolean, said, where);
                var result = new PartValue(cut)
                {
                    Warnings = [.. said.Select(f => new Notice(f.Code, f.Said) { Try = f.Try })],
                    Threads = [.. where.Select(w => new ThreadMark("", ThreadName(size), i.Choice("hand") == "left", 0, PlaceOf(w, pitch, inside: false)))],
                };
                return WithRowDoubts(result, i, "thread");
            }
            catch (Refused refused)
            {
                return new ErrorValue(refused.Code, refused.Said) { Try = refused.Try.Length > 0 ? refused.Try : null, Detail = refused.Detail };
            }
        }),
        Export = e =>
        {
            var thread = (ChoiceValue)e.Literal("thread")!;
            string name, major, pitch;
            if (thread.Choice == CustomSize)
            {
                (name, major, pitch) = ("this size", e["major"], e["pitch"]);
            }
            else
            {
                var row = thread.Row ?? throw new InvalidOperationException($"The thread {thread.Choice} reached the export without its row.");
                (name, major, pitch) = (row.Key, $"{Results.CSharp(row.Number("major"))} /* {row.Key} */", Results.CSharp(row.Number("pitch")));
            }

            var length = (e.Literal("extent") as ChoiceValue)?.Choice == "to-length" ? e["length"] : "null";
            var left = (e.Literal("hand") as ChoiceValue)?.Choice == "left" ? "true" : "false";
            return $"Threads.Threaded({e.Of("face")}, {e["face"]}, {Results.String(name)}, {major}, {pitch}, {e["allowance"]}, {length}, {left}, {e["chamfer"]})";
        },
    };
}
