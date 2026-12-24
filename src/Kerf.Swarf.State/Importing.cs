using System.Text;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// Bringing a file in (the roadmap's "Import"; D19 of docs/format-4.md): the import node a file's kind calls for, added
/// after the selected node and named after the file, its file set, as one edit (one undo step); a file taken anew; a file
/// kept by path brought into the document. Every head (the app, the command line, the assistants) imports through these,
/// so each does the same. Reading the file is the head's, off the UI thread; nothing here touches a disk.
/// </summary>
public static class Importing
{
    /// <summary>How a file is kept where the maker hasn't chosen: in the document up to this size, so a document travels
    /// whole; by path beyond it, so a large STEP doesn't swell every save.</summary>
    public const long EmbedUpTo = ImportFiles.LargeEmbedded;

    /// <summary>
    /// The state with a node importing a file, after the selected node (or at the end of what is being edited), named
    /// after the file, selected: one edit. Refused, saying why, for a kind of file Swarf doesn't import.
    /// </summary>
    /// <param name="units">An STL's unit, by key (mm, cm, m, in), as the maker answered or the caller gave it; null where
    /// none was given, and the mesh is then read as millimetres and warned of (C28). Refused for any other kind of file.</param>
    public static AppState Import(AppState s, Registry registry, FileValue file, string? units = null)
    {
        if (ImportFiles.OperationFor(file.Name) is not { } operation)
        {
            return s with { Refusal = $"{file.Name} isn't a kind of file Swarf imports: it imports {ImportFiles.KindsSaid}. (swarf.import-wrong-kind)" };
        }

        if (units is not null && UnitsRefused(file.Name, units) is { } refused)
        {
            return s with { Refusal = refused };
        }

        var added = Commands.AddNode(s, registry, operation, settle: false);
        if (added.Selected is not { } id || ReferenceEquals(added.Graph, s.Graph))
        {
            return added;
        }

        // The file set, its unit if given, and the node named after it, in the same step as the add: the step before is
        // what undo returns to.
        var made = added.Graph[id].WithArgument("file", new Literal(file));
        if (Uses(registry, operation) is var (choice, option))
        {
            made = made.WithArgument(choice, new Literal(new ChoiceValue(option)));
        }

        if (units is not null)
        {
            made = made.WithArgument("unit", new Literal(new ChoiceValue(units)));
        }

        var graph = added.Graph.Replace(made);
        var stem = Stem(file.Name);
        graph = graph[id].Name is null && !graph.NameNeighbours(id).Any(n => string.Equals(n.Name, stem, StringComparison.OrdinalIgnoreCase))
            ? graph.Replace(graph[id].WithName(stem))
            : graph.EnsureNamed(id, stem);
        return added with { Graph = graph };
    }

    /// <summary>
    /// Why a file can't be imported, or null where it can: its import worked out on its own, with every other input at its
    /// default, so that a file that doesn't parse as its kind is never added to the document, never kept in it, and its
    /// bytes never held (C28). Slow work (a large STEP): run it off the UI thread. Its error is in Swarf's words and never
    /// quotes the file.
    /// </summary>
    public static ErrorValue? Unreadable(FileValue file, Registry registry, CancellationToken cancellationToken = default) =>
        Unread(Read(file, registry, cancellationToken));

    /// <summary>What of a file's <see cref="Read"/> says the file can't be read. A font without the letters of the words a new
    /// Text starts with (one of symbols) was read, and the node says which it hasn't got.</summary>
    public static ErrorValue? Unread(Value read) => read is ErrorValue error && error.Code != Kerf.Fonts.FontDiagnostics.MissingGlyph.Value ? error : null;

    /// <summary>
    /// A file's import worked out on its own, with every other input at its default (an STL's unit not given, so read as
    /// millimetres): what <see cref="Unreadable"/> judges, and what an STL's question reads its size from. Slow work: run
    /// it off the UI thread. An error is in Swarf's words and never quotes the file.
    /// </summary>
    public static Value Read(FileValue file, Registry registry, CancellationToken cancellationToken = default)
    {
        if (ImportFiles.OperationFor(file.Name) is not { } id || registry.Find(id) is not { } op)
        {
            return new ErrorValue("swarf.import-wrong-kind", $"{file.Name} isn't a kind of file Swarf imports: it imports {ImportFiles.KindsSaid}.");
        }

        var inputs = op.Parameters.Where(p => p.Name == "file" || p.Default is not null)
                       .ToDictionary(p => p.Name, p => p.Name == "file" ? file : p.Default!, StringComparer.Ordinal);
        if (Uses(registry, id) is var (choice, option))
        {
            inputs[choice] = new ChoiceValue(option);
        }

        using (Kerf.Cancellation.Use(cancellationToken))
        {
            try
            {
                return op.Evaluate(new Inputs(inputs));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e) when (e is Core.Refused || Core.KerfFaults.Threw(e) == Core.KerfThrew.Refusal && Core.KerfMarks.Refusal(e))
            {
                // Refused as a node's work is, by Swarf's rule or Kerf's marked failure (a font's): said as the node would say it.
                return Explain.Value(op.Id, op.DisplayName, new Inputs(inputs), e is Core.Refused refused ? ErrorValue.Of(refused) : ErrorValue.From(Core.KerfMarks.DiagnosticOf(e)));
            }
            catch (Exception e) when (Core.KerfFaults.Threw(e, asWas: true) == Core.KerfThrew.Bug)
            {
                // A bug in Kerf is said as Kerf's (C10), never as a file Swarf can't read: one Kerf marks, or one of a bug's kind
                // thrown inside Kerf (a null reference, a bad cast, an index, a division). Only an argument exception Kerf
                // doesn't mark stays as it was, as Kerf's readers may refuse with one (KerfFaults.Threw).
                // Said as a node's error is (Explain), so the words name the bug in Kerf, never only "Kerf couldn't do this".
                return Explain.Value(op.Id, op.DisplayName, new Inputs(inputs), ErrorValue.Of(Core.KerfFaults.Of(e, $"reading {file.Name}", asked: true)));
            }
            catch (Exception)
            {
                return new ErrorValue("swarf.import-unreadable", $"{file.Name} couldn't be read as {Parameter.Describe(op.Output)}.");
            }
        }
    }

    // ----- An STL's unit (C28; the owner's ruling of 2 December 2026): asked on every import, where someone can be asked.

    /// <summary>The preference that remembers the unit last chosen for an STL, by key: the next import's default.</summary>
    public const string UnitsKey = "import.stl-units";

    /// <summary>Whether a file's import asks its unit: an STL, which says none. A 3MF says its own, and a glTF is always in metres.</summary>
    public static bool AsksUnits(string fileName) => fileName.EndsWith(".stl", StringComparison.OrdinalIgnoreCase);

    /// <summary>The unit last chosen for an STL on this machine, by key, or null where none has been (or the preference
    /// holds what isn't one of those asked): read as kept at this moment, so an answer given in another Swarf running at
    /// once is the default here too.</summary>
    public static string? LastUnits(IPreferences? preferences) =>
        preferences?.Edit(p => p.Get(UnitsKey)) is { } key && MeshImport.Asked.Contains(key) ? key : null;

    /// <summary>Remembers the unit just chosen for an STL, as the next import's default.</summary>
    public static void RememberUnits(IPreferences? preferences, string key)
    {
        if (MeshImport.Asked.Contains(key))
        {
            preferences?.Set(UnitsKey, key);
        }
    }

    /// <summary>
    /// What an STL's import asks, and the unit offered first: its largest side read as millimetres (<paramref name="read"/>,
    /// the import worked out alone, <see cref="Read"/>) said in every unit offered, so no reading hides behind the guess;
    /// then the guess, from that and the last unit chosen, with why. A file chosen again for a node that has a unit
    /// (<paramref name="own"/>) offers that unit first, saying so. Null where the file isn't an STL, or didn't read as a mesh
    /// (its error is said instead). Its lengths are in the document's unit, <paramref name="unit"/>.
    /// </summary>
    public static (string Question, MeshImport.UnitGuess Guess)? UnitsQuestion(FileValue file, Value read, string? last, string? own = null, NumberUnit? unit = null)
    {
        if (!AsksUnits(file.Name) || read is not MeshValue mesh)
        {
            return null;
        }

        var size = mesh.Health.Size;
        var across = Math.Max(size.X, Math.Max(size.Y, size.Z));
        var guess = own is not null && MeshImport.Units.Any(u => u.Key == own)
            ? new MeshImport.UnitGuess(own, $"The node it replaces the file of is in {MeshImport.NameOf(own)}.")
            : MeshImport.Guess(across, last);
        return ($"What unit is {file.Name} in? STL says none. Its largest side is {MeshImport.SizesSaid(across, unit ?? NumberUnit.Millimetre)}. {InWords.In(guess.Why, unit ?? NumberUnit.Millimetre)}", guess);
    }

    /// <summary>Why a unit given for a file's import is refused, in words with the code; null where it is taken: a unit
    /// Swarf knows (by its key or name), for an STL.</summary>
    public static string? UnitsRefused(string fileName, string units) =>
        !AsksUnits(fileName)
            ? $"{fileName} isn't an STL: units are for an STL, which says none, and {(ImportFiles.OperationFor(fileName) == BuiltIn.ImportBrepId ? "a BREP is always read as millimetres (Scale it where it isn't)" : "this file says its own size")}. Nothing was imported. (swarf.import-units-not-stl)"
            : MeshImport.UnitKey(units) != units
                ? $"\"{units}\" isn't a unit an STL is read in: give {MeshImport.UnitKeysSaid}. Nothing was imported. (swarf.mesh-unit-unknown)"
                : null;

    /// <summary>The preference that remembers the files outside a document's folder the maker chose to read for it.</summary>
    public const string ChosenKey = "import.chosen";

    /// <summary>The most choices remembered: the oldest go first.</summary>
    public const int MaxChosen = 1000;

    /// <summary>
    /// Whether the maker chose to read a file outside a document's folder for that document (C28): remembered on this
    /// machine, by the document's real path and the file's, never in the document, so a document moved or sent elsewhere
    /// asks again.
    /// </summary>
    public static bool IsChosen(IPreferences? preferences, string? documentPath, string realFile) =>
        documentPath is not null && Chosen(preferences).Contains((Document(documentPath), realFile));

    /// <summary>Remembers that the maker chose to read a file outside a document's folder for it.</summary>
    public static void Choose(IPreferences? preferences, string? documentPath, string realFile)
    {
        if (preferences is null || documentPath is null || IsChosen(preferences, documentPath, realFile))
        {
            return;
        }

        var all = Chosen(preferences).Append((Document(documentPath), realFile)).TakeLast(MaxChosen);
        preferences.Set(ChosenKey, string.Join("\n", all.Select(c => $"{c.Item1}\t{c.Item2}")));
    }

    private static string Document(string path) => ImportFiles.RealPath(path) ?? Path.GetFullPath(path);

    private static List<(string, string)> Chosen(IPreferences? preferences) =>
        [.. (preferences?.Get(ChosenKey) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)
             .Select(l => l.Split('\t')).Where(p => p.Length == 2).Select(p => (p[0], p[1]))];

    /// <summary>A name from a file's: its letters and digits, words joined by underscores, never starting with a digit
    /// (<c>Motor mount v2.step</c> → <c>Motor_mount_v2</c>).</summary>
    public static string Stem(string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var name = new StringBuilder();
        foreach (var c in stem)
        {
            name.Append(char.IsLetterOrDigit(c) ? c : '_');
        }

        var made = string.Join('_', name.ToString().Split('_', StringSplitOptions.RemoveEmptyEntries));
        return made.Length == 0 ? "imported" : char.IsDigit(made[0]) ? "file_" + made : made;
    }

    // The choice that has an operation use its file, where it may do without one (a Text, whose font is a computer's by
    // default): made with the file, or the file would be kept and never read.
    private static (string Choice, string Option)? Uses(Registry registry, string operation) =>
        registry.Find(operation)?.Parameter("file")?.OnlyWhen is { } when ? (when.Choice, when.Options[0]) : null;

    /// <summary>The file of an import node, or null.</summary>
    public static FileValue? FileOf(Node node) => node.Arguments.GetValueOrDefault("file") is Literal { Value: FileValue file } ? file : null;

    /// <summary>The state with a node's file taken as it now is (D19: the warning that it changed goes); unchanged where it
    /// hasn't changed. One edit.</summary>
    public static AppState TakeNew(AppState s, NodeId id) =>
        s.Graph.Find(id)?.Node is { } node && FileOf(node) is { Changed: true } file
            ? Commands.Edit(s, s.Graph.Replace(node.WithArgument("file", new Literal(ImportFiles.Retaken(file)))), id)
            : s;

    /// <summary>The state with a node's file, kept by path, brought into the document itself, as it is now (refused, saying
    /// why, where it can't be read or is too large). One edit.</summary>
    public static AppState Embed(AppState s, NodeId id)
    {
        if (s.Graph.Find(id)?.Node is not { } node || FileOf(node) is not { IsEmbedded: false } file)
        {
            return s;
        }

        // Only what Swarf could read is kept in the document (C28): never bytes that didn't parse as their kind.
        if (s.ResultOf(id) is null or ErrorValue)
        {
            return s with { Refusal = $"{file.Name} can't be kept in the document: only a file Swarf has read as its kind is. (swarf.import-not-read-to-embed)" };
        }

        try
        {
            return Commands.Edit(s, s.Graph.Replace(node.WithArgument("file", new Literal(ImportFiles.Embed(ImportFiles.Retaken(file))))), id);
        }
        catch (ImportException e)
        {
            return s with { Refusal = $"{e.Carrying.Words} ({e.Code})" };
        }
    }

    /// <summary>The state with a node given another file (chosen again): of the same kind of import, one edit; refused for a
    /// file of another kind.</summary>
    /// <param name="units">An STL's unit as the maker answered, set with the file in the same edit; null leaves the
    /// node's as it is, but lets go of an STL's where the new file has a unit of its own.</param>
    public static AppState Replace(AppState s, NodeId id, FileValue file, string? units = null)
    {
        if (s.Graph.Find(id)?.Node is not { } node)
        {
            return s;
        }

        if (ImportFiles.OperationFor(file.Name) != node.Operation)
        {
            return s with { Refusal = $"{file.Name} isn't a kind of file this node imports; import it as a new node instead. (swarf.import-wrong-kind)" };
        }

        var changed = node.WithArgument("file", new Literal(file));
        if (units is not null)
        {
            changed = changed.WithArgument("unit", new Literal(new ChoiceValue(units)));
        }
        else if (MeshImport.HoldsBodies(file.Name) && node.Arguments.GetValueOrDefault("unit") is Literal && FileOf(node) is { } was && AsksUnits(was.Name))
        {
            // The unit was the maker's answer for the STL it held: a 3MF or a glTF has its own, so it isn't kept to be warned of.
            changed = changed with { Arguments = changed.Arguments.Remove("unit") };
        }

        return Commands.Edit(s, s.Graph.Replace(changed), id);
    }

    /// <summary>
    /// A file brought in as the maker hasn't chosen otherwise (C27's simple case: nothing asked): in the document where it
    /// can't be kept by path (the browser, a file with no path), or where it is no larger than <see cref="EmbedUpTo"/>;
    /// by path, relative to the document's folder, where it is larger. Throws <see cref="ImportException"/>, saying why,
    /// where it can't be either.
    /// </summary>
    /// <param name="name">The file's name.</param>
    /// <param name="path">Where it is on this machine, if it is on a disk.</param>
    /// <param name="bytes">Its content, as read.</param>
    /// <param name="documentFolder">The document's folder, if it has one.</param>
    /// <param name="embed">The maker's choice, if made: true in the document, false by path.</param>
    public static FileValue Brought(string name, string? path, byte[] bytes, string? documentFolder, bool? embed = null)
    {
        var inDocument = path is null || (embed ?? bytes.LongLength <= EmbedUpTo);
        if (inDocument)
        {
            return ImportFiles.Embedded(name, bytes);
        }

        var read = new FileRead(bytes, ImportFiles.Hash(bytes), null, path!);
        return new FileValue(ImportFiles.NameOf(name), read.Hash!, bytes.LongLength) { Path = ImportFiles.Kept(path!, documentFolder), Read = read };
    }

    /// <summary>What to say once a file is brought in: what it became, and how it is kept.</summary>
    public static string Said(FileValue file, string node) =>
        file.IsEmbedded
            ? $"Imported {file.Name} as {node}, kept in the document ({FileValue.Bytes(file.Size)}){(file.Size > ImportFiles.LargeEmbedded ? ", which makes the document that much larger" : "")}."
            : $"Imported {file.Name} as {node}, kept by its path ({file.Path}): the document expects it there.";

    /// <summary>A document's files kept by path whose paths are relative, rewritten to be relative to another folder (a
    /// Save As elsewhere), each from where it was read; the same graph where there are none.</summary>
    public static Graph Rebased(Graph graph, string? from, string to)
    {
        var rebased = graph;
        foreach (var (node, parameter, file) in ImportFiles.Files(graph))
        {
            if (file.Path is { } kept && ImportFiles.Resolve(kept, from) is { } full)
            {
                var again = ImportFiles.Kept(full, to);
                if (again != kept)
                {
                    rebased = rebased.Replace(rebased[node.Id].WithArgument(parameter, new Literal(file with { Path = again })));
                }
            }
        }

        return rebased;
    }
}
