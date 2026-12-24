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
    /// <summary>How many bodies a mesh file writes for it.</summary>
    public int Bodies => Placed.Placed is MeshValue { Bodies.Count: > 1 and var bodies } ? bodies : Solids.Count;
}

/// <summary>An assembly as a file writes it: its name and its parts, in order.</summary>
public sealed record ExportAssembly(string Name, IReadOnlyList<ExportPart> Parts);

/// <summary>
/// An assembly in a file (step 16 of docs/kerf-features.md). A STEP keeps it: the parts by name, in their places and colours, each shape written
/// once however many parts it is. A 3MF has an object for each part, and a glTF a node, so a slicer or a viewer moves each on its own. An
/// STL is one list of triangles and a BREP the solids alone, which is said with the file.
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
        if (assembly.Parts.Count == 0)
        {
            throw new ShapeExportException($"{what} is an assembly with no parts in it{(assembly.LeftOut.Count == 0 ? " yet" : $", as {AssemblyValue.Listed(assembly.LeftOut)} {(assembly.LeftOut.Count == 1 ? "is" : "are")} suppressed")}: there's nothing to export.", "swarf.export-nothing");
        }

        var (parts, bodies, meshes, left) = (new List<ExportPart>(), new List<ExportBody>(), new List<ExportMesh>(), new List<string>());
        for (var p = 0; p < assembly.Parts.Count; p++)
        {
            var part = assembly.Parts[p];
            var colour = PartColours.Read(part.Colour) is var (red, green, blue) ? new Kerf.Color(red, green, blue) : (Kerf.Color?)null;
            if (part.Placed.Placed is MeshValue mesh)
            {
                if (hidden(p, 0))
                {
                    left.Add(part.Name);
                    continue;
                }

                parts.Add(new ExportPart(part.Name, part.Placed, part.ShapeName, part.Kind, part.Colour, [0]));
                meshes.AddRange(ShapeExport.MeshesOf(mesh, part.Name, bodies.Count).Select(m => m with { Colour = colour }));
                continue;
            }

            var all = ShapeExport.BodiesOf(part.Placed.Shown, part.Name, (part.Placed.Shape as PartValue)?.BodyNames);
            var shown = Enumerable.Range(0, all.Count).Where(i => !hidden(p, i)).ToList();
            left.AddRange(shown.Count == 0 ? [part.Name] : Enumerable.Range(0, all.Count).Except(shown).Select(i => all[i].Name!));
            if (shown.Count > 0)
            {
                parts.Add(new ExportPart(part.Name, part.Placed, part.ShapeName, part.Kind, part.Colour, shown));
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

        if (format is ShapeFormat.Stl or ShapeFormat.Brep && parts.Count > 1)
        {
            said.Add(new Notice(PartsLost, $"The {parts.Count} parts are written in their places, but {(format == ShapeFormat.Stl ? "an STL is one list of triangles, so they are one thing to a slicer" : "a BREP holds the solids alone")}: their names and which is which are lost.")
            {
                Try = format == ShapeFormat.Stl ? "Export as 3MF for each part to be an object of its own, or as STEP for the assembly." : "Export as STEP to keep the assembly.",
            });
        }

        return new ExportTarget(node, what, bodies.Count > 0 ? new Part(bodies.Select(b => b.Solid)) : meshes[0].Source!.Shown, bodies)
        {
            Notes = said, Partial = left.Count > 0, Meshes = meshes, HiddenHeld = left.Count > 0, Assembly = new ExportAssembly(name, parts),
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
            var wanted = parts.Count == 1 ? parts[0].Name : parts[0].ShapeName ?? parts[0].Name;
            // A part of several solids is written with each as a child, whose names are as much in the file as its own.
            var drawn = Drawn(parts[0], target, format, notes);
            var (name, bodies) = (wanted, BodiesOf(parts[0], drawn, wanted));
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

        if (format == ShapeFormat.Step && changed.Count > 0)
        {
            notes.Add(new Notice(StepNames, $"{Few(changed)}: another program could take two things of one name for one thing."));
        }

        return new Assembly(assembly.Parts.Select(p => p.Placed.Place * shapes[(p.Kind, p.Colour, Solids: string.Join(",", p.Solids))]), assembly.Name);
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
        // solids on each, but gives none when it reads such a part back (0.12.1); a child's it does.
        return new Assembly(Written(part, solids.Count).Zip(bodies, (i, called) => Look(new Part((Shape)solids[i]), called, colour)), name);
    }

    private static ModelShape Look(Part part, string name, Kerf.Color? colour) => colour is { } c ? part.WithLabel(name).WithColor(c) : part.WithLabel(name);
}
