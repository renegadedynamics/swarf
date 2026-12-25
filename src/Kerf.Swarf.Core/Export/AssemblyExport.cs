using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Assembly = Kerf.Modeling.Assembly;

namespace Kerf.Swarf.Core.Export;

/// <summary>One part of an assembly as a file writes it.</summary>
/// <param name="Name">What the part is called.</param>
/// <param name="Placed">Its shape and its place.</param>
/// <param name="ShapeName">What its shape is called, where it has a name.</param>
/// <param name="Kind">Which of the assembly's shapes it is of.</param>
/// <param name="Colour">Its colour, as the view shows it.</param>
/// <param name="Solids">Which of its solids are written, by number, one hidden in the view left out; a mesh is one.</param>
public sealed record ExportPart(string Name, PlacedValue Placed, string? ShapeName, int Kind, string Colour, IReadOnlyList<int> Solids)
{
    /// <summary>Which of the assembly's shapes it is, by the way to it (<see cref="AssemblyLeaf.Id"/>).</summary>
    public required string Id { get; init; }

    /// <summary>What it is called in the assembly it is straight in, however deep that is: "pin", of "left hinge.pin".</summary>
    public required string Short { get; init; }

    /// <summary>How many bodies a mesh file writes for it.</summary>
    public int Bodies => Placed.Placed is MeshValue { Bodies.Count: > 1 and var bodies } ? bodies : Solids.Count;
}

/// <summary>An assembly as a file writes it: its name and its parts, in order, however deep each is in it.</summary>
/// <param name="Name">What it is called.</param>
/// <param name="Parts">What is written of it.</param>
/// <param name="Of">The assembly, which says what is in what.</param>
public sealed record ExportAssembly(string Name, IReadOnlyList<ExportPart> Parts, AssemblyValue Of)
{
    /// <summary>
    /// The parts put together as they are: each part, and each assembly in it round its own (C36), one with nothing written left out.
    /// </summary>
    /// <param name="one">Makes a part, which is given with its place in the assembly it is straight in.</param>
    /// <param name="several">Makes an assembly in it, from the part that places it, its whole name ("left hinge.catch") and what is in it.</param>
    public IReadOnlyList<T> Nested<T>(Func<ExportPart, Placement, T> one, Func<AssemblyPart, string, IReadOnlyList<T>, T> several)
    {
        var written = Parts.ToDictionary(p => p.Id, StringComparer.Ordinal);
        return In(Of, "", "");

        List<T> In(AssemblyValue assembly, string way, string names)
        {
            var made = new List<T>();
            foreach (var part in assembly.Parts)
            {
                if (part.Placed.Inner is not { } inner)
                {
                    if (written.TryGetValue(way + part.Node.Value, out var leaf))
                    {
                        made.Add(one(leaf, part.Placed.Place));
                    }
                }
                else if (In(inner, $"{way}{part.Node.Value}/", $"{names}{part.Name}.") is { Count: > 0 } within)
                {
                    made.Add(several(part, names + part.Name, within));
                }
            }

            return made;
        }
    }
}

/// <summary>
/// An assembly in a file (step 16 of docs/kerf-features.md). A STEP keeps it: the parts by name, in their places and colours, each shape written
/// once however many parts it is. A 3MF has an object for each part, and a glTF a node, so a slicer or a viewer moves each on its own. An
/// STL is one list of triangles and a BREP the solids alone, which is said with the file. An assembly in it (C36) is one in the file too: a STEP's
/// sub-assembly, a 3MF's object of several, a glTF's node round its parts.
/// </summary>
public static class AssemblyExport
{
    /// <summary>What an export of an assembly writes, its parts less what <paramref name="hidden"/> (a part by number, and a solid of it) says is hidden.</summary>
    /// <param name="node">The node that gives it.</param>
    /// <param name="what">How messages name it.</param>
    /// <param name="name">What it is called, for a STEP's own name for it.</param>
    /// <param name="assembly">The assembly.</param>
    /// <param name="hidden">Whether a solid of a part is hidden.</param>
    /// <param name="format">The format.</param>
    /// <param name="notes">What is said with the file already.</param>
    public static ExportTarget Target(NodeId node, string what, string name, AssemblyValue assembly, Func<int, int, bool> hidden, ShapeFormat format, IEnumerable<Notice> notes)
    {
        if (assembly.Every.Count == 0)
        {
            throw new ShapeExportException($"{what} is an assembly with no parts in it{(assembly.LeftOut.Count == 0 ? " yet" : $", as {AssemblyValue.Listed(assembly.LeftOut)} {(assembly.LeftOut.Count == 1 ? "is" : "are")} suppressed")}: there's nothing to export.", "swarf.export-nothing");
        }

        var (parts, bodies, meshes, left) = (new List<ExportPart>(), new List<ExportBody>(), new List<ExportMesh>(), new List<string>());
        for (var p = 0; p < assembly.Every.Count; p++)
        {
            var leaf = assembly.Every[p];
            var part = leaf.Part;
            ExportPart Written(IReadOnlyList<int> solids) => new(part.Name, part.Placed, part.ShapeName, part.Kind, part.Colour, solids)
            {
                Id = leaf.Id, Short = leaf.Own,
            };
            var colour = PartColours.Read(part.Colour) is var (red, green, blue) ? new Kerf.Color(red, green, blue) : (Kerf.Color?)null;
            if (part.Placed.Placed is MeshValue mesh)
            {
                if (hidden(p, 0))
                {
                    left.Add(part.Name);
                    continue;
                }

                parts.Add(Written([0]));
                meshes.AddRange(ShapeExport.MeshesOf(mesh, part.Name, bodies.Count).Select(m => m with { Colour = colour }));
                continue;
            }

            var all = ShapeExport.BodiesOf(part.Placed.Shown, part.Name, (part.Placed.Shape as PartValue)?.BodyNames);
            var shown = Enumerable.Range(0, all.Count).Where(i => !hidden(p, i)).ToList();
            left.AddRange(shown.Count == 0 ? [part.Name] : Enumerable.Range(0, all.Count).Except(shown).Select(i => all[i].Name!));
            if (shown.Count > 0)
            {
                parts.Add(Written(shown));
                bodies.AddRange(shown.Select(i => all[i] with { Colour = colour }));
            }
        }

        if (parts.Count == 0)
        {
            throw new ShapeExportException($"Every part of {ShapeExport.Lower(what)} is hidden in the view, so there's nothing to export.", "swarf.export-all-hidden")
            {
                Try = "Show a part (its eye in the list of bodies, or Show all) and export again.",
            };
        }

        var said = new List<Notice>(notes);
        if (left.Count > 0)
        {
            said.Add(new Notice("swarf.export-hidden-left-out",
                                $"{AssemblyValue.Listed(left)} {(left.Count == 1 ? "is" : "are")} hidden in the view and {(left.Count == 1 ? "was" : "were")} left out: what is shown is what is exported.")
            {
                Try = "Export again with the hidden bodies, or show them (their eyes, or Show all) first.",
            });
        }

        // A free value is only where it is shown: a file has no other way to say the part moves.
        if (assembly.Freedom > 0)
        {
            said.Add(new Notice(AsShown, $"Its joints leave {AssemblyValue.Degrees(assembly.Freedom)}, and the parts are written where they are shown: {assembly.FreeWords()}. The file says nothing of the joints.")
            {
                Try = "Give the joint a value to have the part written there.", Note = true,
            });
        }

        // An assembly in it is held as it is shown, whatever its own joints leave free (C36).
        if (assembly.HeldInside.Count > 0)
        {
            said.Add(new Notice(AsShown, $"The joints of the assemblies in it leave some of their parts free, and those are written where they are shown: {assembly.HeldWords()}. The file says nothing of the joints.")
            {
                Try = "Give the joint a value, in the assembly it is in, to have the part written there.", Note = true,
            });
        }

        if (format is ShapeFormat.Stl or ShapeFormat.Brep && parts.Count > 1)
        {
            said.Add(new Notice(PartsLost, $"The {parts.Count} parts are written in their places, but {(format == ShapeFormat.Stl ? "an STL is one list of triangles, so they are one thing to a slicer" : "a BREP holds the solids alone")}: their names and which is which are lost.")
            {
                Try = format == ShapeFormat.Stl ? "Export as 3MF for each part to be an object of its own, or as STEP for the assembly." : "Export as STEP to keep the assembly.",
            });
        }

        return new ExportTarget(node, what, bodies.Count > 0 ? new Part(bodies.Select(b => b.Solid)) : meshes[0].Source!.Shown, bodies)
        {
            Notes = said, Partial = left.Count > 0, Meshes = meshes, HiddenHeld = left.Count > 0, Assembly = new ExportAssembly(name, parts, assembly),
        };
    }

    /// <summary>What is said where a joint is free, so where its part is written is only where it is shown.</summary>
    public const string AsShown = "swarf.export-free-as-shown";

    /// <summary>What is said where a format loses the parts.</summary>
    public const string PartsLost = "swarf.export-parts-lost";

    /// <summary>What is said where a STEP names parts by their shape, or a shape by another name than its own.</summary>
    public const string StepNames = "swarf.export-step-names";

    /// <summary>
    /// The assembly as Kerf writes it in an exact file, each part a child in its place under its product's name and colour, and what is said of
    /// it. Kerf writes a shape once where its copies are alike in shape, name and colour, so parts of one shape and one colour
    /// share a name, the shape's; a shape placed once has its part's.
    /// </summary>
    public static Assembly Exact(ExportTarget target, ShapeFormat format, List<Notice> notes)
    {
        var assembly = target.Assembly ?? throw new InvalidOperationException("Only an assembly is written as one.");
        // Parts of one kind are written as one: the same shape in the same colour, with the same solids of it hidden.
        var kinds = assembly.Parts.GroupBy(p => (p.Kind, p.Colour, Solids: string.Join(",", p.Solids))).ToList();
        var (shapes, changed, shared) = (new Dictionary<object, ModelShape>(), new List<string>(), new List<string>());
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { assembly.Name };
        foreach (var kind in kinds)
        {
            var parts = kind.ToList();
            var wanted = parts.Count == 1 ? parts[0].Short : parts[0].ShapeName ?? parts[0].Short;
            // A part of several solids is written with each as a child, whose names are as much in the file as its own.
            var drawn = Drawn(parts[0], target, format, notes);
            var (name, bodies) = (wanted, BodiesOf(parts[0], drawn, wanted));
            // One inside an assembly has its whole name where its own is another's: "left hinge.pin" says which as no number does.
            if (parts.Count == 1 && parts[0].Short != parts[0].Name && (taken.Contains(name) || bodies.Any(taken.Contains)))
            {
                name = wanted = parts[0].Name;
                bodies = BodiesOf(parts[0], drawn, name);
            }

            for (var n = 2; taken.Contains(name) || bodies.Any(taken.Contains); n++)
            {
                name = $"{wanted} {n}";
                bodies = BodiesOf(parts[0], drawn, name);
            }

            taken.Add(name);
            taken.UnionWith(bodies);
            shapes[kind.Key] = Named(parts[0], drawn, name, bodies);
            if (name != wanted)
            {
                changed.Add($"{AssemblyValue.Listed(parts.Select(p => p.Name))} {(parts.Count == 1 ? "is" : "are")} written as {name}, as something else in the file has {(bodies.Count > 0 ? "its name, or one of its bodies'" : $"the name {wanted}")}");
            }
            else if (parts.Count > 1)
            {
                shared.Add($"{AssemblyValue.Listed(parts.Select(p => p.Name))} are {(parts.Count == 2 ? "both" : "all")} written as {name}");
            }
        }

        if (format == ShapeFormat.Step && shared.Count > 0)
        {
            notes.Add(new Notice(StepNames, $"{Few(shared)}: a STEP names a shape, not each place it is used in.")
            {
                Try = "Give each part a colour of its own to have it written by its own name, as a shape apart.",
            });
        }

        // An assembly in it is a product of its own, by the name of the part that places it. Two of one name that aren't the same thing, however
        // deep each is, are told apart, as shapes are; the same one in two places is one name.
        var products = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var renamed = new Dictionary<string, (string Wanted, List<string> Places)>(StringComparer.OrdinalIgnoreCase);
        var children = assembly.Nested<(ModelShape Shape, string Is)>(
            (p, place) => (place * shapes[(p.Kind, p.Colour, Solids: string.Join(",", p.Solids))], $"{shapes[(p.Kind, p.Colour, Solids: string.Join(",", p.Solids))].Label} {place.Frame}"),
            (part, whole, within) =>
            {
                var (name, holds) = (part.Name, string.Join("; ", within.Select(w => w.Is)));
                for (var n = 2; taken.Contains(name) || products.TryGetValue(name, out var other) && other != holds; n++)
                {
                    name = $"{part.Name} {n}";
                }

                products.TryAdd(name, holds);
                if (name != part.Name)
                {
                    // Each place it is in, by the whole way to it: its own name is just what doesn't tell it from the other.
                    (renamed.TryGetValue(name, out var places) ? places : renamed[name] = (part.Name, [])).Places.Add(whole);
                }

                return (part.Placed.Place * new Assembly(within.Select(w => w.Shape), name), $"{name} ({holds}) {part.Placed.Place.Frame}");
            });
        changed.AddRange(renamed.Select(r => $"the {(r.Value.Places.Count == 1 ? "assembly" : "assemblies")} {AssemblyValue.Listed(r.Value.Places)} {(r.Value.Places.Count == 1 ? "is" : "are")} written as {r.Key}, " +
                                             $"as something else in the file has the name {r.Value.Wanted}"));
        if (format == ShapeFormat.Step && changed.Count > 0)
        {
            notes.Add(new Notice(StepNames, $"{Few(changed)}: another program could take two things of one name for one thing."));
        }

        return new Assembly(children.Select(c => c.Shape), assembly.Name);
    }

    // Of many kinds, the first few said and the rest counted: a note is read, and two hundred lines of it aren't.
    private static string Few(List<string> said) => said.Count <= 4 ? string.Join("; ", said) : $"{string.Join("; ", said.Take(3))}; and {said.Count - 3} more shapes likewise";

    // What a part's solids are called in the file, those of it that are written; none for a part of one. Two its own file gave one name are told apart.
    private static IReadOnlyList<string> BodiesOf(ExportPart part, Part drawn, string name)
    {
        var of = drawn.Solids().Count;
        if (of <= 1)
        {
            return [];
        }

        var own = (part.Placed.Shape as PartValue)?.BodyNames;
        var (names, used) = (new List<string>(), new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        foreach (var i in Written(part, of))
        {
            var wanted = ShapeExport.BodyName(name, i, of, own?.Count == of ? own[i] : null);
            var body = wanted;
            for (var n = 2; !used.Add(body); n++)
            {
                body = $"{wanted} {n}";
            }

            names.Add(body);
        }

        return names;
    }

    // Which solids of a part are written: a mesh's all, as it is hidden whole.
    private static IEnumerable<int> Written(ExportPart part, int of) => part.Placed.Shape is MeshValue ? Enumerable.Range(0, of) : part.Solids;

    // A kind's shape as it was drawn; a mesh as the solid it is taken as.
    private static Part Drawn(ExportPart part, ExportTarget target, ShapeFormat format, List<Notice> notes)
    {
        switch (part.Placed.Shape)
        {
            case PartValue solid:
                return solid.Part;
            case MeshValue mesh:
                switch (Imports.MeshTaken.Of(mesh, $"\"{part.Name}\"", format == ShapeFormat.Brep ? "A BREP file" : "A STEP file"))
                {
                    case PartValue made:
                        notes.AddRange(made.Warnings.Where(w => !w.Note));
                        return made.Part;
                    case ErrorValue error:
                        throw new ShapeExportException($"{target.What} can't be written as {(format == ShapeFormat.Brep ? "BREP" : "STEP")}. {error.Carrying.Message}" + (FaultCodes.IsFault(error.Code) ? $" ({error.Code})" : ""), error.Code)
                        {
                            Try = $"Suppress that part, or mend the mesh. {error.Carrying.Try}".Trim(), Detail = error.CarryingDetail,
                        };
                    default:
                        throw new InvalidOperationException("A mesh is taken as a solid or refused.");
                }

            default:
                throw new InvalidOperationException($"A part places a solid or a mesh, not {part.Placed.Shape.Kind}.");
        }
    }

    // A kind's shape, named and coloured.
    private static ModelShape Named(ExportPart part, Part drawn, string name, IReadOnlyList<string> bodies)
    {
        var colour = PartColours.Read(part.Colour) is var (red, green, blue) ? new Kerf.Color(red, green, blue) : (Kerf.Color?)null;
        var solids = drawn.Solids();
        if (solids.Count <= 1)
        {
            return Look(drawn, name, colour);
        }

        // Each solid is a child of its own, so its name is in the file as well as the part's. Kerf writes the colour of a part of several
        // solids on each, but gives none when it reads such a part back (0.13.0; Kerf #132); a child's it does.
        return new Assembly(Written(part, solids.Count).Zip(bodies, (i, called) => Look(new Part((Shape)solids[i]), called, colour)), name);
    }

    private static ModelShape Look(Part part, string name, Kerf.Color? colour) => colour is { } c ? part.WithLabel(name).WithColor(c) : part.WithLabel(name);
}
