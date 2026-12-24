// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), where an assembly in it places another.

using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// An assembly placed in another, in an exported program (C9, C36). In the graph an assembly's value has each part's shape as it was drawn, and
/// where it is, so a joint can hold it by a frame on a part inside. Kerf's assembly has only the parts where they are, so in the program
/// that is kept beside the assembly itself, wherever it is handed on: out of a function, through a list.
/// </summary>
public static class InnerParts
{
    // <exported>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, (string Name, ModelShape Shape, Placement At)[]> Made = new();

    /// <summary>An assembly, with what each of its parts places as that was drawn, and where, kept for a frame on one of them.</summary>
    public static Assembly Keep(Assembly assembly, params (string Name, ModelShape Shape, Placement At)[] parts)
    {
        Made.AddOrUpdate(assembly, parts);
        return assembly;
    }

    /// <summary>The shape of a part in an assembly as it was drawn, by its name there, through those of the assemblies between.</summary>
    public static Part Of(object assembly, params string[] way) => Found(assembly, way) is (Part part, _) ? part
        : throw new Refused("swarf.no-property", $"{string.Join(".", way)} isn't one solid, so no face or edge of it can be picked.");

    /// <summary>A frame on a part in an assembly, in the assembly's own place: a joint moves the assembly by it.</summary>
    public static Frame3D On(object assembly, Frame3D frame, params string[] way) => (Found(assembly, way).At * Placement.FromFrame(frame)).Frame;

    /// <summary>What a part places, by the part's name: an assembly keeps its own parts' colours; one solid or mesh has the part's.</summary>
    public static ModelShape Look(ModelShape shape, string name, Kerf.Color colour) =>
        shape is Assembly { Children.Count: > 0 } ? shape.WithLabel(name) : shape.WithLabel(name).WithColor(colour);

    /// <summary>An assembly with its shapes in these colours, in order; the last goes on to the rest.</summary>
    public static ModelShape Painted(ModelShape shape, params Kerf.Color[] colours)
    {
        var next = 0;
        return Paint(shape);

        // A child is where it is in what holds it, so what holds it is put back in its place.
        ModelShape Paint(ModelShape given) => given is not Assembly { Children.Count: > 0 } whole
            ? given is Assembly && given.Faces().Count == 0 ? given : given.WithColor(colours[System.Math.Min(next++, colours.Length - 1)])
            : (whole.Placement * new Assembly(System.Linq.Enumerable.ToList(System.Linq.Enumerable.Select(whole.Children, child => Paint((ModelShape)child))), whole.Label)).WithLabel(whole.Label);
    }

    private static (ModelShape Shape, Placement At) Found(object assembly, string[] way)
    {
        var (shape, at) = ((ModelShape)assembly, Placement.Identity);
        foreach (var name in way)
        {
            if (!Made.TryGetValue(shape, out var parts))
            {
                throw new Refused("swarf.no-property", $"The part's shape is no longer an assembly, so it has no part \"{name}\".");
            }

            var part = System.Array.Find(parts, p => p.Name == name);
            if (part.Shape is null)
            {
                throw new Refused("swarf.no-property", $"There is nothing named \"{name}\" in the assembly.");
            }

            (shape, at) = (part.Shape, at * part.At);
        }

        return (shape, at);
    }
    // </exported>
}
