using System.Security.Cryptography;
using System.Text;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A changed selection travelling (C14, C24, 2 December 2026) is said, never saved: what a file holds and what a model's
/// C# says are as they were before it travelled. The figures were taken on b79924bc, before the change, so a later change
/// that let a warning into the file, or moved what the export writes, fails here (no fix after 1.0 may change a saved
/// model's results, and none should change its file).
/// </summary>
public sealed class TravelFileTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // SHA-256 of the file as written and of the C# as exported with the results Swarf showed, each worked out on its text
    // with every "\r" taken out (Lf), as macOS and Linux write it, so every platform gives the same figure: on Windows the
    // export wrote "\r\n" in places, and "\r\r\n" where a CRLF checkout's text meets an AppendLine, so making "\r\n" "\n"
    // alone isn't enough (the second review of kerf/offline-21). The line endings are held apart, below.
    // Written again on 3 December 2026 (fix/every-call-checked): the files are at draft 35, and the code that checks a
    // selection carries Swarf's Expectation, which no longer holds a pass (C14: each pass remembers its own); nothing of a
    // travelling warning reaches either, as before. The code's figures moved again that day (kerf/offline-18) as the
    // exported code gained the box seam (C32), its text only: what each program builds is as it was.
    // constrained-link's code figure moved again on 3 December 2026 (feat/export-checks-each-call): its header lost the
    // blanket line "None of its selections remembers …" (it has no selector; its sketch's model edges read Edges()), as a
    // selection that remembers nothing is now said beside its own statement and warned as the program runs (C9). Its
    // text only: the program is otherwise as it was.
    // Every code figure moved again in that branch's review: Warned keeps what it is told with the flow of the work, not per
    // thread, and Expectation.Checked refuses a selection of nothing as the node does (swarf.selects-nothing, C9). The files
    // are as they were. The file figures moved on 4 December 2026 (feat/stl-units) with the draft alone, 35 to 36: no
    // example holds an Import mesh, and every code figure is as it was. Again with the draft alone, 36 to 37
    // (feat/pick-by-keys-d, a sketch's own axes): no example names one. Five code figures moved on 4 December 2026
    // (kerf/offline-19), the programs carrying the box seam, which reads Kerf's box as a result and says what is known
    // (C32, amended); the files are as they were. Text only. The file figures moved again with the draft alone, 37 to 38
    // (feat/sketch-copies-in-the-solve, a line pattern's driven spacing): no example holds a pattern in a sketch, and every
    // code figure is as it was. The enclosure's code figure moved on 4 December 2026 (fix/trimmed-browser-publish): its
    // program carries KerfFaults, whose text gained how it reads the frames in a trimmed or ahead-of-time build
    // (DiagnosticMethodInfo, "whose fault can't be told"); a desktop's answers, and what the program builds, are as they
    // were. Text only. Every program carrying KerfFaults moved on 6 December 2026 (kerf/offline-21, its first review's
    // M1): the programs of the bracket, the sketched link and the spacer call KerfFaults.Catches in Expectation's catches,
    // and Refused.cs, which the enclosure's and the flange's carry too, gained Threw, Catches and Caught; constrained-link
    // and hole-plate carry neither and are as they were. The files are as they were. Text only: the exported programs'
    // sweep builds and runs every kept file's program against the graph's result. Worked out on LF text two ways (this
    // test's own method, and an outside SHA-256 of the dumped code with every "\r" taken out), which agreed; Windows' line
    // endings had hidden the move (the second review, M1). The same five moved again that day, in that review's answer:
    // the box seam they carry reads Kerf's marked refusal as an unknown box (Boxes.Refuses, C32's *Amended*), and
    // KerfFaults.Threw keeps only an argument exception Kerf doesn't mark as a refusal (C10). Text only, and worked out the
    // same two ways, which agreed. And once more in the third review's answer: a box Kerf refused gives Kerf's code after
    // Swarf's words, never Kerf's words (Boxed.Said, D17), and Every closed path lets an argument exception Kerf doesn't
    // mark go on. Text only; the same two ways agreed. The file figures moved again with the draft alone, 38 to 39
    // (feat/freecad-documents, Import FreeCAD): no example imports a FreeCAD document. The five programs carrying the box
    // seam moved with it on Kerf 0.10.0-offline.22 (that branch): the seam reads Kerf's ShapeBox, which says itself whether a
    // box is known (Kerf's decision 5051), where it read a result; what each builds is as it was. Text only, worked out on
    // LF text. The same five moved again on 7 December 2026 (kerf/offline-24): the box seam they carry reads a box Kerf
    // measured from a fine mesh as a size, carrying Kerf's note (Boxed.Measured, Warned.KeepOnce, C32's *Amended*); what
    // each builds is as it was. Text only, worked out on LF text. And again that day, in its first review's answer: the seam
    // gained Boxed.Holding, a box read only as how far is far enough, which carries no note. Text only. All seven codes moved
    // on 9 December 2026 (kerf/0.11-early, on Kerf 0.11.0-offline.1): the exported code is written in Kerf 0.11.0's names
    // (R1, ANG, R2, D3) and keeps every Kerf result's warnings (A1b-K's Result, Warned.Kept); the files' figures held, so
    // what each builds is as it was. Text only, worked out on LF text. All seven codes moved again on 10 December 2026
    // (kerf/0.11.0, on the released Kerf 0.11.0): the code they carry reads Kerf's refusals and bugs by Diagnostic.Whose
    // and Kerf's failed results (KerfMarks, KerfRefused, Warned.Value; C10's *Changed*), the nut trap's and the holes'
    // Booleans keep Kerf's result, and an Up-to-face split weighs the warning Kerf 0.11's split now carries
    // (FeatureDepth.UpTo); the files' figures held, and the exported programs' sweeps build and run each, so what each
    // builds is as it was. Text only, worked out on LF text. All seven codes moved again on 14 December 2026: the code they
    // carry tells Kerf's argument errors by their types' names, not by asking a type for its interfaces, which the trimmed
    // browser build refuses (IL2075; KerfMarks.Argument, Boxes' KernelArgument). The files' figures held. Text only. The
    // codes carrying KerfMarks or the box seam (the bracket's, the sketched link's, the spacer's, the enclosure's and the flange's) moved
    // again on 18 December 2026 (kerf/0.12.1): they read Kerf 0.12's own verdict, Whose.Caller, where they named the types.
    // The files' figures held. Text only. The same five moved on 22 December 2026 (release/prep-0.12.0): Expectation no
    // longer names Swarf's own namespace, which a program compiled without Swarf hasn't got, and the program writes its
    // Checks after the comparison of selections, which now takes them by name. The files' figures held. Text only.
    // The file figures moved that day with the draft alone, 39 to 40 (0.13.0's first batch), and every code figure held.
    // The same five codes moved again that day (feat/points-and-curves-in-space): the Expectation they carry can also remember
    // where a curve starts and which meeting was taken, which none of these models has. The files' figures held, and so did
    // every code's without its Expectation (WithoutExpectation, below). Text only.
    // Every code but constrained-link's moved that day too: the Refused they carry says whether the time ran out (RanOutOfTime,
    // C12), which none of them asks. Four (bracket, hole-plate, sketched-link, spacer) were compared line by line with
    // next/0.13's: those lines alone. Text only.
    // Where the two met (next/0.13) the codes that carry an Expectation moved to a figure of their own: hole-plate, which carries
    // none, has the second's, and every code without its Expectation held.
    // The five with an Expectation moved again on 22 December 2026 (feat/where-a-curve-starts): it can also remember a start the
    // maker gave a curve, which none of these models has. Every code without its Expectation held. Text only.
    // The same five moved again on 23 December 2026 (fix/small-faults-0.13-b): the Expectation they carry says nothing of
    // a curve given no start whose outline is put back exactly. The files' figures held, and every code without its Expectation. Text only.
    // The same five moved again on 24 December 2026 (feat/an-axis-keeps-its-way): the Expectation they carry can also remember the
    // line an axis is taken from, which none of these models does. The files' figures held, and every code without its
    // Expectation. Text only.
    // The same five moved again on 24 December 2026 (feat/a-moved-selection-warns, C14): the Expectation they carry compares where
    // the part's marks and the look-alikes left out are too, and beside it the code carries PartPlaces, which finds how the part
    // moved, and each remembered shape once (ShapeN). Every file moved with draft 41, and those with selectors (bracket,
    // sketched-link, spacer) with what they now hold: "shapes", "others", "middle". What each builds is as it was.
    // The same five codes moved once more that day (C14's change after the review): the comparison itself asks more of a turn and can
    // hold what was said and not answered (Doubt), which none of these has. The files' figures held. Text only.
    // And again that day, after its last review: the comparison knows of edits it missed (Missed), says an axis whose line went end for end,
    // and doubts a nearer hole of another size. None of these holds any of that. The files' figures held. Text only.
    // Every code moved later that day (chore/kerf-0.13, on Kerf 0.13.0): the Warned each carries tells which of Kerf's warnings one of Swarf's
    // own stands for (Warned.Instead), and those that round or chamfer edges call Losses, which says what else went. The files' figures held,
    // as did every kept file's results but two, and the exported programs' sweeps build and run each. Text only.
    // These are of both of that day's changes together, as merged: the codes without selections are chore/kerf-0.13's own.
    // The enclosure's code moved on 24 December 2026: its shell goes through Shells.Hollowed, which refuses one whose wall stops short of an
    // opening. Its own reaches, and what it builds is as it was. Text only.
    // And again that day: Shells measures the inside corners of a shell with sharp ones too, and carries the checks of distance and box it does so by.
    // The enclosure's corners are rounded, so nothing of it is measured. Text only.
    // The five with selectors moved on 25 December 2026: Expectation, written with them, also holds which of several curves a node took (Among), which
    // none of these has. Text only.
    // The enclosure's moved again that day: Shells also refuses a shell that holds more than its walls could (Kerf #215). Its own doesn't, and what it
    // builds is as it was; and looks at a face just inside its ends for that. Text only.
    // And again on 25 December 2026, on Kerf 0.13.1: Shells no longer looks for the faults Kerf mended (too much held, a wall short of a flat opening), and looks for a
    // wall that runs on over one. Text only: written with the library as it was, on the same Kerf, the program gives the figure held before, and the
    // two differ within Shells alone.
    // And once more that day: a comment of Shells names Kerf #232. Text only.
    // The codes that join, cut or intersect moved on 26 December 2026 (fix/impossible-booleans): the Booleans they carry refuse a result whose volume
    // can't be right (Booleans.Impossible, Kerf #242), by the box seam, which hole-plate now carries too. None of these has one, and the files' figures held. Text only.
    // The codes with Booleans moved on 27 December 2026 (fix/small-0.13): a cut that took nothing says "doesn't touch" only where the two are clear of
    // each other, and else that Kerf found nothing there (Kerf #233). None of these has such a cut, and the files' figures held. Text only.
    private static readonly Dictionary<string, (string File, string Code)> AtB79924bc = new(StringComparer.Ordinal)
    {
        ["bracket"] = ("B7506A0D170BB86F", "86A1DBC35B3FF99B"),
        ["constrained-link"] = ("349CDE5F37A861C8", "AC16148C53AEB587"),
        ["enclosure, the box 30 → 40 tall"] = ("", "EEE74688964699B7"),
        ["flange, the bolt holes suppressed"] = ("", "E1F80D29D4F4305A"),
        ["hole-plate"] = ("928EB280015DE444", "B15A3F470C762082"),
        ["sketched-link"] = ("FEAC927F2285AFC1", "28910B7351A3748E"),
        ["spacer"] = ("F2275F26EA8F8B22", "EF3C6F5050DE6211"),
    };

    [Fact]
    public async Task Nothing_of_a_travelling_warning_reaches_the_file_or_the_code()
    {
        var found = new SortedDictionary<string, (string File, string Code)>(StringComparer.Ordinal);
        foreach (var name in new[] { "bracket", "hole-plate", "spacer", "sketched-link", "constrained-link" })
        {
            var path = Path.Combine(Root(), name + ".swarf");
            var graph = GraphFile.Read(await File.ReadAllTextAsync(path, Token));
            found[name] = await Figures(graph, name);
        }

        // Models whose selection changed after an early edit, so warnings travel from it. Their nodes' ids are made afresh
        // each run, so their files can't be held to a figure: each is written as it was before it was worked out, holds
        // nothing of what was said, and its code, which names no id, is held to b79924bc's.
        foreach (var (model, label) in new (EarlyModel, string)[]
                 {
                     (new Enclosure(), "the box 30 → 40 tall"),
                     (new Flange(), "the bolt holes suppressed"),
                 })
        {
            var evaluator = new Evaluator();
            var start = await Selectors.Filled(model.Build(model.Start), evaluator, Token);
            var edit = model.Edits().Single(e => e.Label == label);
            var edited = await Selectors.Filled(edit.Apply(start), evaluator, Token);
            var written = GraphFile.Write(edited);
            var results = await evaluator.Evaluate(edited, Token);
            Assert.Contains(results.Values, v => v.Warnings.Any(w => w.Code == Core.Operations.BuiltIn.SelectionChanged));
            Assert.Equal(written, GraphFile.Write(edited));
            Assert.Equal(written, GraphFile.Write(GraphFile.Read(written)));
            Assert.DoesNotContain("selection changed", written, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("now selects", written, StringComparison.Ordinal);
            var code = CSharpExport.Export(edited);
            found[$"{model.Name}, {label}"] = ("", Hash(code));
            Crs($"{model.Name}, {label}", code);
        }

        // Shown apart from the figures written again (the code review): each file is b79924bc's but for its draft, and each
        // code is b79924bc's but for Swarf's Expectation it carries (checked once on 3 December 2026 with Expectation as
        // it was: every code figure that carries it came back as b79924bc's, and those that don't are b79924bc's as they
        // stand), so the code without it is held to its own figure.
        var stripped = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var before = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in new[] { "bracket", "hole-plate", "spacer", "sketched-link", "constrained-link" })
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(Root(), name + ".swarf"), Token));
            before[name] = Hash(GraphFile.Write(graph).Replace($"\"draft\": {GraphFile.Draft}", "\"draft\": 34", StringComparison.Ordinal));
            var results = await new Evaluator().Evaluate(graph, Token);
            var code = CSharpExport.Export(graph, results: results);
            stripped[name] = Hash(Without(Lf(code)));
            Crs(name, code);
        }

        // Every figure, on LF text, held to what is recorded; each that moved named, with the figure it moved to. A change to
        // code the exported programs carry (Refused.cs's KerfFaults, the box seam, Expectation, …) moves the figures of the
        // programs that carry it, on every platform: it must be recorded here, said in the comment above, so it can't hide
        // behind another failure of this test (as it did on Windows behind the line endings, kerf/offline-21).
        var moved = new List<string>();
        foreach (var (name, figure) in before.Where(b => Before[b.Key] != b.Value))
        {
            moved.Add($"{name}'s file, drafted back to 34, moved: held {Before[name]}, now {figure}");
        }

        foreach (var (name, figure) in stripped.Where(p => WithoutExpectation[p.Key] != p.Value))
        {
            moved.Add($"{name}'s code without its Expectation moved: held {WithoutExpectation[name]}, now {figure} ([\"{name}\"] = \"{figure}\")");
        }

        foreach (var (name, figures) in found)
        {
            if (!AtB79924bc.TryGetValue(name, out var was))
            {
                moved.Add($"{name} isn't recorded: [\"{name}\"] = (\"{figures.File}\", \"{figures.Code}\"),");
                continue;
            }

            if (was.File != figures.File)
            {
                moved.Add($"{name}'s file moved: held {was.File}, now {figures.File}");
            }

            if (was.Code != figures.Code)
            {
                moved.Add($"{name}'s code moved: held {was.Code}, now {figures.Code} ([\"{name}\"] = (\"{figures.File}\", \"{figures.Code}\"),)");
            }
        }

        moved.AddRange(AtB79924bc.Keys.Where(k => !found.ContainsKey(k)).Select(k => $"{k} is recorded but wasn't worked out"));

        // The line endings, held apart from the figures: the export writes "\n" alone everywhere (since 23 December 2026; on
        // Windows it wrote "\r" in places). Said on its own, so a figure that moved is never mistaken for it, nor hidden by it.
        var endings = _carriageReturns.Count == 0 ? "" :
            "The exported code isn't written with \"\\n\" alone (not a figure): " +
            string.Join(", ", _carriageReturns.Select(c => $"{c.Key} has {c.Value} \"\\r\"")) + ".";
        Assert.True(moved.Count == 0 && endings.Length == 0,
            (moved.Count == 0
                ? "No figure moved: every file and code figure is as recorded, on LF text."
                : "Figures moved, on LF text (record them, and say why in the comments, if the change is text only):\n" + string.Join("\n", moved)) +
            (endings.Length == 0 ? "" : "\n" + endings));
    }

    // How many "\r" each program's exported code holds: none, where the export writes "\n" alone.
    private readonly SortedDictionary<string, int> _carriageReturns = new(StringComparer.Ordinal);

    private void Crs(string name, string code)
    {
        var count = code.Count(c => c == '\r');
        if (count > 0)
        {
            _carriageReturns[name] = count;
        }
    }

    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "files", "4");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("No tests/files/4 folder above the tests.");
    }

    private async Task<(string File, string Code)> Figures(Graph graph, string name)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        var code = CSharpExport.Export(graph, results: results);
        Crs(name, code);
        return (Hash(GraphFile.Write(graph)), Hash(code));
    }

    // b79924bc's file figures, before draft 35. The three with selectors moved on 24 December 2026 with what draft 41 holds beside
    // its number (above).
    private static readonly Dictionary<string, string> Before = new(StringComparer.Ordinal)
    {
        ["bracket"] = "A6CB29D93A2CECD9", ["constrained-link"] = "FCBE76D46F4B174D", ["hole-plate"] = "F8E0870B79A89C13",
        ["sketched-link"] = "9EEB5CB4893869BD", ["spacer"] = "BCECD1E45BC62AD7",
    };

    // The code's figures without the Expectation class it carries (Without). After kerf/offline-18 (the box seam, C32),
    // 64f5cedf's code without it, worked out there on 3 December 2026: equal, figure for figure. All five moved again that
    // day (feat/export-checks-each-call, its review): Warned, which every program here carries, keeps what it is told with
    // the flow of the work rather than per thread (C9), and constrained-link's header lost a line (above). Text only.
    // Bracket, sketched-link and spacer moved again on 4 December 2026 (kerf/offline-19): the box seam their programs
    // carry reads Kerf's box as a result and says what is known (C32, amended). Text only. The same three moved again on
    // 6 December 2026 (kerf/offline-21): their programs carry KerfFaults (Expectation's catches call KerfFaults.Catches,
    // and Refused.cs gained Threw, Catches and Caught). Text only. And again that day, in the second review's answer: the
    // box seam reads Kerf's marked refusal as an unknown box, and Threw's narrowing is to argument exceptions. Text only.
    // And in the third review's answer (Boxed.Said gives a refused box's code, not Kerf's words). Text only. The same three
    // moved again on 6 December 2026 (feat/freecad-documents, on Kerf 0.10.0-offline.22): the box seam they carry reads
    // Kerf's ShapeBox, which says itself whether a box is known (Kerf's decision 5051), where it read a result. Text only.
    // And again on 7 December 2026 (kerf/offline-24): the seam reads a box Kerf measured as a size with its note, and, in
    // its first review's answer, gained Boxed.Holding. Text only. All five moved on 9 December 2026 (kerf/0.11-early): the
    // code in Kerf 0.11.0's names, Kerf's results kept. Text only. Bracket, sketched-link and spacer moved again on 14
    // December 2026: the code tells Kerf's argument errors by their types' names (trimmed builds, IL2075). Text only. All but
    // constrained-link moved on 22 December 2026 with Refused.RanOutOfTime (above). Text only. Bracket, sketched-link and
    // spacer moved on 24 December 2026: PartPlaces and the remembered shapes stand beside the Expectation class (above), and again
    // with PartPlaces' own part of that day's second change, and of its third (Told, Most). Text only.
    // The four with Booleans moved on 27 December 2026 with the words of a cut that took nothing (above). Text only.
    private static readonly Dictionary<string, string> WithoutExpectation = new(StringComparer.Ordinal)
    {
        ["bracket"] = "AF1EEAA7801A3886", ["constrained-link"] = "AC16148C53AEB587", ["hole-plate"] = "B15A3F470C762082",
        ["sketched-link"] = "424AB484135F89D3", ["spacer"] = "D33F669E96A8EFB4",
    };

    // The exported code without the class that carries Swarf's Expectation (ExportedSource.Nested's "Selections"), where it
    // has one. Given LF text (Lf): it finds the class's end by "\n    }\n".
    private static string Without(string code)
    {
        var at = code.IndexOf("    private static class Selections", StringComparison.Ordinal);
        if (at < 0)
        {
            return code;
        }

        var from = code.LastIndexOf("\n    /// <summary>", at, StringComparison.Ordinal);
        var to = code.IndexOf("\n    }\n", at, StringComparison.Ordinal) + "\n    }\n".Length;
        return code[..from] + code[to..];
    }

    // The text as macOS and Linux write it: every "\r" taken out, as the export holds "\r\r\n" in places on Windows.
    private static string Lf(string text) => text.Replace("\r", "", StringComparison.Ordinal);

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Lf(text))))[..16];
}
