using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Selection;

/// <summary>
/// What a Joint frame remembers of the part it is taken from (C14, C34; docs/assemblies.md), and what it says once that has changed.
/// <para>
/// It remembers the part's own <b>places</b> (<see cref="Mark"/>): its corners and the centres of its round edges, how each looks, which
/// way round each was made, and which of them the pick was. Everything it says comes of one question: which motion puts those places
/// where the part has them now? If staying as it was, or going with the frame, answers best, nothing was turned. If some other turn or
/// mirroring answers better, the part was turned under its frame. And with the part laid on itself, where the picked thing was and where
/// it is say whether it is the same thing.
/// </para>
/// <para>
/// A place's <i>made</i> way (where a circle starts, which way an edge runs) is no part of where a frame is. It is here because it
/// tells a hole that moved from a part that turned where their places can't: a moved hole starts where it did, and a turned one doesn't.
/// </para>
/// </summary>
public abstract class FrameMemory : PartPlaces
{
    // <exported>
    /// <summary>The code of what is said (C14), the same as a selection's that changed.</summary>
    public const string Changed = "swarf.selection-changed";

    /// <summary>How far a frame's Z or X may turn on its part, in degrees, before it is said.</summary>
    public const double TurnAllowed = 5;

    /// <summary>
    /// A frame as it is remembered.
    /// </summary>
    /// <param name="Origin">Where it is, before it is moved or turned by its own figures.</param>
    /// <param name="X">Which way its X points.</param>
    /// <param name="Z">Which way its Z points.</param>
    /// <param name="Of">The size, along its own X, Y and Z, of what its origin is the middle or an end of.</param>
    /// <param name="Centre">The middle of the box round the shape.</param>
    /// <param name="Size">That box's size.</param>
    /// <param name="How">How it was set: Points, Where, and Zero from with what that is picked from.</param>
    /// <param name="Marks">The places remembered, <see cref="Most"/> at most.</param>
    public sealed record Held(double[] Origin, double[] X, double[] Z, double[] Of, double[] Centre, double[] Size, System.Collections.Generic.IReadOnlyList<string> How, System.Collections.Generic.IReadOnlyList<Mark> Marks)
    {
        /// <summary>Every place of the shape, for one worked out now: what is remembered is looked for among them all, so which are
        /// remembered can't matter to where they are found. Never stored.</summary>
        public System.Collections.Generic.IReadOnlyList<Mark>? All { get; init; }

        /// <summary>Which way its X pointed when it was made or last remembered by the maker, where that isn't <see cref="X"/>: the places
        /// follow the part from edit to edit, and small turns that add up are still measured from the first.</summary>
        public double[]? FirstX { get; init; }

        /// <summary>The same of its Z.</summary>
        public double[]? FirstZ { get; init; }

        /// <summary>What was said of it after an earlier edit and hasn't been answered, or null. The places are then as they were before that,
        /// and only the part being so again clears it, but for the maker's answer.
        /// In the app its lengths are carried, so it is said in the document's unit, whatever that is by then; the file keeps them
        /// (<c>InWords.Pieces</c>).</summary>
        public string? Doubt { get; init; }

        public bool Equals(Held? other) => other is not null && ToString() == other.ToString();

        public override int GetHashCode() => ToString().GetHashCode(System.StringComparison.Ordinal);

        public override string ToString()
        {
            static string J(double[] xs) => string.Join(",", xs.Select(x => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
            return $"{(Doubt is null ? "" : $"{Doubt};")}{(FirstX is null ? "" : $"fx={J(FirstX)};")}{(FirstZ is null ? "" : $"fz={J(FirstZ)};")}{J(Origin)};{J(X)};{J(Z)};{J(Of)};{J(Centre)};{J(Size)};{string.Join("/", How)};" +
                   string.Join("|", Marks.Select(m => $"{m.Kind},{m.Outline},{m.Picked},{J(m.At)},{J([m.Size])},{J(m.Look)},{J(m.Made)},{J(m.Run)}"));
        }
    }

    /// <summary>A frame to be remembered, or compared with one that is.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="of">The size of what its origin is the middle or an end of.</param>
    /// <param name="item">The face or the edge it is taken from.</param>
    /// <param name="shape">The shape that is of.</param>
    /// <param name="how">How it is set.</param>
    public static Held Take(Frame3D frame, double[] of, object item, ModelShape shape, params string[] how)
    {
        var box = Boxes.Of(shape).Known;
        double[] centre = box is { IsEmpty: false } b ? [b.Center.X, b.Center.Y, b.Center.Z] : [0, 0, 0];
        double[] size = box is { IsEmpty: false } s ? [s.Maximum.X - s.Minimum.X, s.Maximum.Y - s.Minimum.Y, s.Maximum.Z - s.Minimum.Z] : [0, 0, 0];
        double[] At(double[] p) => To(p, size);
        double[] Way(double[] d) => To(d);
        var origin = Xyz(frame.Origin);
        var all = MarksOf(shape, item, size);
        return new Held(At(origin), Way(Xyz(frame.XDirection)), Way(Xyz(frame.ZDirection)), At(of), At(centre), At(size), how, Chosen(all, origin, Most)) { All = all };
    }

    /// <summary>In the exported code, a frame checked against what its node remembers, and warned of as the node is.</summary>
    public static void Checked(Held now, Held then)
    {
        if (Differences(then, now) is { } said)
        {
            Warned.Add(Changed, said);
        }
    }

    // ----- What is said

    /// <summary>What is to be said of a frame that was remembered as <paramref name="then"/> and is now <paramref name="now"/>; null where it went where its part did.</summary>
    public static string? Differences(Held then, Held now)
    {
        if (then.Doubt is { } doubt)
        {
            return Back(then, now) ? null : doubt;
        }

        var said = new System.Collections.Generic.List<string>();
        var (sameWay, sameZero) = (then.How[0] == now.How[0], then.How[0] == now.How[0] && then.How[2] == now.How[2]);
        // Set to point another way since, its Z is compared as the line it is along.
        double[] Along(double[] was) => !sameWay && Dot(was, now.Z) < 0 ? Times(was, -1) : was;
        var (z, first) = (Along(then.Z), Along(then.FirstZ ?? then.Z));
        if (Angle(first, now.Z) is var tipped && tipped > TurnAllowed)
        {
            said.Add($"The way it points has turned by {Degrees(tipped)} in its part, as that is drawn: it now points along {Way(now.Z)}, where it pointed along {Way(then.FirstZ ?? then.Z)} when this was made.");
        }
        else if (sameZero && Spun(then, now) is var spun && spun > TurnAllowed)
        {
            said.Add($"Its X, where a turn is counted from, has turned by {Degrees(spun)} in its part, as that is drawn: it is now along {Way(now.X)}, where it was along {Way(then.FirstX ?? then.X)} when this was made.");
        }

        var part = new Laying(then, now, sameZero ? Turning(then.X, then.Z, now.X, now.Z) : Turning(z, now.Z), said.Count == 0);
        if (said.Count == 0 && part.Turned is { } turned)
        {
            said.Add($"{(part.Swapped is { } swapped ? $"{swapped}, or it was turned or mirrored where it is drawn. This points as it did." : $"Its part now lies as if it had been {turned} where it is drawn, and this points as it did.")} {part.Elsewhere ?? "So it may be on another side of the part, or the other way round on it."}");
        }
        else if (part.Elsewhere is { } elsewhere)
        {
            said.Insert(0, elsewhere);
        }
        else if (then.How[1] == now.How[1] && Slid(then, now) is { } slid)
        {
            said.Add(slid);
        }

        return said.Count > 0 ? string.Join(" ", said) : null;
    }

    // <not-exported>
    /// <summary>How a doubt begins that is of the pick alone, which remembering the pick answers too.</summary>
    public const string PickDoubted = "Its face or edge was warned of after an earlier change, and that isn't answered yet: ";

    /// <summary>
    /// What is to be remembered as the next edit is made, of a frame remembered as <paramref name="then"/> and worked out since as
    /// <paramref name="now"/>. With nothing to say of it, its places as they are now, so each comparison is over one edit; only the first ways
    /// it pointed are kept, so small turns still add up. With something to say, that, beside the places as they were: it stands until it is
    /// answered, whatever is changed next.
    /// </summary>
    /// <param name="then">What was remembered.</param>
    /// <param name="now">The frame since.</param>
    /// <param name="ofPick">What is said of the face or the edge it is taken from, by the selector that picks it: that is measured from when it
    /// was picked, so a later change could quieten it with nothing answered. Null where nothing is.</param>
    public static Held Followed(Held then, Held now, string? ofPick = null)
    {
        if (then with { FirstX = null, FirstZ = null } is var bare && bare.Equals(now))
        {
            return then;
        }

        if (Differences(then, now) is { } said)
        {
            return then.Doubt is null ? then with { Doubt = $"Said after an earlier change, and not answered yet: {said}", All = null } : then;
        }

        if (ofPick is not null)
        {
            return then with { Doubt = $"{PickDoubted}{ofPick}", All = null };
        }

        var sameWay = then.How[0] == now.How[0];
        if (then.Doubt is null && new Laying(then, now, Turning(then.X, then.Z, now.X, now.Z), false).Barely)
        {
            return then; // turned by less than is ever said: measured from where it was, so many of those add up too
        }

        double[]? First(double[] was, double[] isNow) => was.SequenceEqual(isNow) ? null : was;
        return now with
        {
            All = null, FirstZ = sameWay ? First(then.FirstZ ?? then.Z, now.Z) : null, FirstX = sameWay && then.How[2] == now.How[2] ? First(then.FirstX ?? then.X, now.X) : null,
        };
    }

    /// <summary>A frame put in from a copy whose original isn't there to say what its part has been through: if the part isn't as it was when
    /// that was remembered, one comparison can't be trusted, so it is said.</summary>
    public static Held Pasted(Held then) => then.Doubt is not null ? then : then with
    {
        Doubt = "It was pasted from a copy, and its part isn't now as it was when that was remembered. So it may be taken from another place on it.",
    };

    // </not-exported>
    // Whether the part, and the frame on it, are as they were: every place remembered, looking and made as it was, and no more of them.
    private static bool Back(Held then, Held now)
    {
        var fine = Fine(then, now);
        bool Near(double[] a, double[] b) => Length(Minus(a, b)) <= fine;
        bool Way(double[] a, double[] b) => Length(Minus(a, b)) < 1e-3;
        return then.Marks.Count == now.Marks.Count && Near(then.Centre, now.Centre) && Near(then.Size, now.Size) &&
               (then.How[1] != now.How[1] || Near(then.Origin, now.Origin)) && (then.How[0] != now.How[0] || (Way(then.Z, now.Z) && (then.How[2] != now.How[2] || Way(then.X, now.X)))) &&
               then.Marks.All(m => now.Marks.Any(n => n.Kind == m.Kind && n.Picked == m.Picked && Near(n.At, m.At) && System.Math.Abs(n.Size - m.Size) <= fine && Way(n.Look, m.Look) && Way(n.Made, m.Made) && Way(n.Run, m.Run)));
    }

    // Whether the part has the same things on it, each looking and made as it was, however they were moved or resized.
    private static bool SameThings(Held then, Held now)
    {
        string Thing(Mark m) => $"{m.Kind},{m.Outline},{m.Picked},{string.Join(",", m.Look.Concat(m.Made).Concat(m.Run).Select(x => System.Math.Round(x, 2) + 0.0))}";
        return then.Marks.Count == now.Marks.Count && then.Marks.Count < Most && then.Marks.Select(Thing).Order(System.StringComparer.Ordinal).SequenceEqual(now.Marks.Select(Thing).Order(System.StringComparer.Ordinal));
    }

    // How far a frame's X has turned about its Z since it was made, once its Z is laid where it is now.
    private static double Spun(Held then, Held now) => Angle(Applied(Turning(then.FirstZ ?? then.Z, now.Z), then.FirstX ?? then.X), now.X);

    // Whether the origin has moved on the part because what it is the middle or an end of was made longer or shorter. Along an axis
    // where that size is what it was, the origin went where the whole face or edge went, which is what a frame is for. Where the
    // part was resized, the origin is where it was from one of the part's sides, from its middle, or at the same part of the way.
    private static string? Slid(Held then, Held now)
    {
        // The same things on it as before, so the face or edge is the one it was, longer or shorter: a step made thicker.
        if (SameThings(then, now))
        {
            return null;
        }

        var fine = Fine(then, now);
        // Measured along the frame's own ways, so tilting the part changes no size; then which of the part's X, Y and Z a change is along.
        double[][] ways = [now.X, Cross(now.Z, now.X), now.Z];
        var by = new double[3];
        for (var i = 0; i < 3; i++)
        {
            var grown = Enumerable.Range(0, 3).Sum(k => System.Math.Abs((now.Of[k] - then.Of[k]) * ways[k][i]));
            if (grown <= fine)
            {
                continue;
            }

            var (from, fromNow, grew) = (then.Origin[i] - then.Centre[i], now.Origin[i] - now.Centre[i], (now.Size[i] - then.Size[i]) / 2);
            double[] kept = [now.Origin[i] - then.Origin[i], fromNow - from, fromNow - from + grew, fromNow - from - grew, then.Size[i] > fine ? fromNow - from * now.Size[i] / then.Size[i] : double.MaxValue];
            // Its middle, or an end, moves no further than the size did: one that went further went with the whole face, as a slope's does that is made steeper.
            by[i] = kept.Min(System.Math.Abs) is var slid && slid <= grown + fine ? slid : 0;
        }

        string Long(double[] size) => size.Where(s => s > fine).ToArray() is { Length: > 0 } some ? $"{string.Join(" × ", some.Select(x => Figure(x, now)))} mm{(some.Length == 1 ? " long" : "")}" : "a point";
        return Length(by) <= fine ? null
            : $"Its origin has moved {Figure(Length(by), now)} mm on its part, as what it is the middle or the end of is now {Long(now.Of)}, where it was {Long(then.Of)} when this was made.";
    }

    // How near two places are to be one: finer than anything a maker would mean, and coarser than what is remembered.
    private static double Fine(Held then, Held now) => 3e-5 * System.Math.Max(Length(then.Size), Length(now.Size));

    /// <summary>The part as it was, laid on the part as it is: whether it was turned under its frame, and whether what is picked is what was.</summary>
    private sealed class Laying : Laid
    {
        private readonly Held _then, _now;

        /// <summary>How the part was turned, in words, or null.</summary>
        public string? Turned { get; }

        /// <summary>With <see cref="Turned"/>, that two of its sizes look swapped, in words, where nothing on it was made another way round.</summary>
        public string? Swapped { get; }

        /// <summary>That what is picked isn't what was, in words, or null: words that follow <see cref="Turned"/>'s where that is said too.</summary>
        public string? Elsewhere { get; }

        public Laying(Held then, Held now, double[][] frame, bool tellTurned)
            // A tilted part's frame, whose X is laid flat across its Z, turns on it a little of itself.
            : base(then.Marks, then.Origin, Length(then.Size), now.All ?? now.Marks, now.Origin, Fine(then, now), frame, LeastTurn + (0.03 * Angle(then.Z, now.Z)))
        {
            (_then, _now) = (then, now);
            if (Best is not { } best)
            {
                return;
            }

            if (Turns is [var found, ..])
            {
                // With less than half back of the places there still are the like of, which turn it was is a guess: made larger and turned at once, say.
                Turned = !found.Fit.Most ? "turned or mirrored" : found.Mirrored ? "mirrored" : TurnWords(Times(found.Fit.Turn, Undone(frame)), found.Angle);
                Swapped = Exchanged(then.Marks.Select((m, i) => (m.Outline, Made: Stills.Any(s => s.Found[i].Made))).Where(m => m.Outline).All(m => m.Made));
            }

            Elsewhere = Gone(best, tellTurned && Turned is not null);
        }

        // Two of the box's sizes changed for each other, and its corners made the way they were: more likely that than a turn.
        private string? Exchanged(bool madeSo)
        {
            for (var i = 0; madeSo && i < 3; i++)
            {
                var (j, k) = ((i + 1) % 3, (i + 2) % 3);
                var (a, b) = (System.Math.Min(i, j), System.Math.Max(i, j));
                if (System.Math.Abs(_then.Size[i] - _now.Size[j]) <= Near && System.Math.Abs(_then.Size[j] - _now.Size[i]) <= Near && System.Math.Abs(_then.Size[k] - _now.Size[k]) <= Near &&
                    System.Math.Abs(_then.Size[i] - _then.Size[j]) > Near)
                {
                    return $"Its part's sizes along {"XYZ"[a]} and {"XYZ"[b]} look swapped, {Figure(_then.Size[a], _now)} × {Figure(_then.Size[b], _now)} mm to {Figure(_now.Size[a], _now)} × {Figure(_now.Size[b], _now)} mm";
                }
            }

            return null;
        }

        // Whether, the part laid on itself, what is picked is somewhere else than it was, and another thing is or was concerned: the
        // like of what was picked is still where that was; or what is picked now is where something else was. A thing that only
        // moved is followed, and nothing is said.
        private string? Gone(Fit fit, bool afterTurned)
        {
            double[] There(Mark m) => Plus(Applied(fit.Turn, m.At), fit.By);
            Mark[] was = [.. _then.Marks.Where(m => m.Picked)], now = [.. All.Where(m => m.Picked)];
            if (was.Length == 0 || now.Length == 0 || was.Any(m => Around(There(m), m.Kind).Any(n => n.Picked)))
            {
                return null;
            }

            var others = _then.Marks.Where(m => !m.Picked).Select(m => (m.Kind, At: There(m))).ToArray();
            var stillThere = 2 * was.Count(m => Find(fit.Turn, m, There(m), Applied(fit.Turn, m.Look)).Place == 3) > was.Length;
            var anothers = 2 * now.Count(m => others.Any(o => Kin(o.Kind, m.Kind) && Length(Minus(o.At, m.At)) <= Near)) > now.Length;
            var (from, to) = (Said(Plus(Applied(fit.Turn, _then.Origin), fit.By)), Said(_now.Origin));
            if (afterTurned)
            {
                return stillThere ? $"If it was, this is now taken from another place on it: what it was taken from is at {from}."
                    : anothers ? $"If it was, this is now taken from where another thing was, at {to}: what it was taken from, at {from}, isn't there now."
                    : null;
            }

            return stillThere ? $"It is now taken from another place on its part, at {to}: there is still one like the one it was taken from where that was, at {from}."
                : anothers ? $"It is now taken from where another thing was when this was made, at {to}: what it was taken from, at {from}, isn't there now."
                : Shifted(fit, was, now);
        }

        // Whether, the part itself having stayed, the things like what was picked have all moved and the frame has gone to another of them: a
        // ring of holes begun at another angle. Each is taken to have gone as little as may be, all of them together, which is right of any
        // made further apart, nearer, along or out from a middle, however far; and of a ring turned by up to half the way to its next.
        private string? Shifted(Fit fit, Mark[] was, Mark[] now)
        {
            // A part with more places than are remembered doesn't say where every one of them was.
            if (_then.Marks.Count >= Most || was.FirstOrDefault(m => now.Any(n => Likes(n, m, fit))) is not { } mine)
            {
                return null;
            }

            var like = _then.Marks.Select(m => Likes(m with { Look = Applied(fit.Turn, m.Look) }, mine, fit)).ToArray();
            Mark[] olds = [.. _then.Marks.Where((_, i) => like[i])], news = [.. All.Where(n => Likes(n, mine, fit))];
            bool[] rest = [.. fit.Found.Where((_, i) => !like[i]).Select(f => f.Place == 3)];
            if (news.Length is < 2 or > 200 || 2 * rest.Count(f => f) <= rest.Length)
            {
                return null;
            }

            double[] There(Mark m) => Plus(Applied(fit.Turn, m.At), fit.By);
            double[][] cost = [.. olds.Select(o => news.Select(n => Minus(n.At, There(o)) is var d ? Dot(d, d) : 0).ToArray())];
            var at = System.Array.IndexOf(olds, mine);
            var (least, goes) = Cheapest(cost, at);
            // The least it could be with the frame on the one it was on: every other way for it costs more than all the rest together.
            var never = 1e3 * (olds.Length + 1) * cost.Max(row => row.Max());
            var kept = Enumerable.Range(0, news.Length).Where(j => news[j].Picked)
                .Min(j => Cheapest([.. cost.Select((row, i) => row.Select((c, k) => (i == at) == (k == j) ? c : never).ToArray())], at).Cost);
            if (kept - least <= 1e-3 * kept)
            {
                return null;
            }

            var instead = goes < 0 ? "" : $", and the one it was on looks to be at {Said(Plus(Plus(Applied(fit.Turn, _then.Origin), fit.By), Minus(news[goes].At, There(mine))))}";
            return $"The things like the one it was taken from have moved, and this may now be on another of them: it is at {Said(_now.Origin)}{instead}.";
        }

        private bool Likes(Mark m, Mark was, Fit fit) => Kin(m.Kind, was.Kind) && Alike(m, was, Applied(fit.Turn, was.Look));

        // The least that pairs can cost, each of the fewer with one of the more, and which one a row is given; -1 for none.
        private static (double Cost, int Of) Cheapest(double[][] cost, int of)
        {
            var (n, m) = (cost.Length, cost[0].Length);
            if (n > m)
            {
                double[][] over = [.. Enumerable.Range(0, m).Select(j => cost.Select(row => row[j]).ToArray())];
                var turned = Pairs(over);
                return (turned.Select((i, j) => cost[i][j]).Sum(), System.Array.IndexOf(turned, of));
            }

            var pairs = Pairs(cost);
            return (pairs.Select((j, i) => cost[i][j]).Sum(), pairs[of]);
        }

        // Which column each row is given, for the least sum: a row at a time, each moving those before it along where that costs less.
        private static int[] Pairs(double[][] cost)
        {
            var (n, m) = (cost.Length, cost[0].Length);
            var (rows, columns, held, from) = (new double[n + 1], new double[m + 1], new int[m + 1], new int[m + 1]);
            for (var i = 1; i <= n; i++)
            {
                held[0] = i;
                var (at, least, done) = (0, Enumerable.Repeat(double.MaxValue, m + 1).ToArray(), new bool[m + 1]);
                do
                {
                    done[at] = true;
                    var (row, by, next) = (held[at], double.MaxValue, 0);
                    for (var j = 1; j <= m; j++)
                    {
                        if (done[j])
                        {
                            continue;
                        }

                        var over = cost[row - 1][j - 1] - rows[row] - columns[j];
                        if (over < least[j])
                        {
                            (least[j], from[j]) = (over, at);
                        }

                        if (least[j] < by)
                        {
                            (by, next) = (least[j], j);
                        }
                    }

                    for (var j = 0; j <= m; j++)
                    {
                        if (done[j])
                        {
                            rows[held[j]] += by;
                            columns[j] -= by;
                        }
                        else
                        {
                            least[j] -= by;
                        }
                    }

                    at = next;
                }
                while (held[at] != 0);

                for (; at != 0; at = from[at])
                {
                    held[at] = held[from[at]];
                }
            }

            var given = new int[n];
            for (var j = 1; j <= m; j++)
            {
                if (held[j] > 0)
                {
                    given[held[j] - 1] = j - 1;
                }
            }

            return given;
        }

        private string Said(double[] p) => $"({string.Join(", ", p.Select(x => Figure(x, _now)))}) mm";
    }

    // ----- Figures

    // To a hundredth of a millimetre, or as much finer as the part is small.
    private static string Figure(double x, Held of)
    {
        var places = System.Math.Clamp(3 - (int)System.Math.Floor(System.Math.Log10(System.Math.Max(Length(of.Size), 1e-9))), 2, 12);
        return /*<*/InWords.Figure(x, /*>*/(System.Math.Round(x, places) + 0.0).ToString("0.############", System.Globalization.CultureInfo.InvariantCulture)/*<*/, places)/*>*/;
    }

    // The turn that takes one X and Z to another.
    private static double[][] Turning(double[] x, double[] z, double[] nowX, double[] nowZ)
    {
        var (p, q) = (Basis(z, x), Basis(nowZ, nowX));
        return [.. Enumerable.Range(0, 3).Select(i => Enumerable.Range(0, 3).Select(j => Enumerable.Range(0, 3).Sum(k => q[k][i] * p[k][j])).ToArray())];
    }

    // The least turn that takes one direction to another.
    private static double[][] Turning(double[] z, double[] nowZ)
    {
        var across = Cross(z, nowZ);
        if (Length(across) < 1e-9)
        {
            // Along each other, or against: then about whichever axis is most nearly square to it.
            across = Cross(z, Same.MinBy(a => System.Math.Abs(Dot(a, z)))!);
        }

        return Turning(across, z, across, nowZ);
    }

    // </exported>
}
