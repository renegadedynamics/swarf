using Kerf.Modeling;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// What a program exported with an assembly in it checks as it runs (C9), written into the class it exports: that an assembly
/// goes nowhere the graph refuses one, where the exporter can't tell before the code runs; and what of a part is worked out
/// rather than written in. An assembly and a surface are both one of Kerf's assemblies there, so what tells them apart is here:
/// an assembly has parts, or nothing at all in it, and a surface is faces of its own.
/// </summary>
public static class Assemblies
{
    // <exported>
    /// <summary>A value where no assembly goes, as it is; one that is an assembly, or a list with one in it, refused by name.</summary>
    public static T None<T>(T given, string input) => !Holds(given) ? given
        : throw new Refused("swarf.assembly-not-taken", $"{input} can't take {(given is Assembly ? "an assembly" : "a list with an assembly in it")}: an assembly is several parts, each in its place, not one solid.",
            "Use the shape one of its parts places, or do this to the shapes before the assembly.");

    /// <summary>A list where none goes: refused for an assembly in it, or else as what it is.</summary>
    public static T Unfit<T>(object given, string input, string wrong) => None(given, input) is var _ ? throw new Refused("swarf.wrong-argument", wrong) : default(T)!;

    /// <summary>A shape whose edges or faces are selected, where the code can't tell before it runs that it is no assembly.</summary>
    public static object Selectable(object given, string what) => !Is(given) ? given
        : throw new Refused("swarf.assembly-not-taken", $"The {what} are selected of a solid or a sketch, not of an assembly.",
            "Select them of the shape the part places, and every part of that shape has them.");

    /// <summary>The parts that say they are the one that stays still, where that is worked out: one at most.</summary>
    public static void OneGrounded(params (string Part, bool Grounded)[] parts)
    {
        var said = parts.Where(p => p.Grounded).ToList();
        if (said.Count > 1)
        {
            throw new Refused("swarf.two-grounded", $"Its parts \"{said[0].Part}\" and \"{said[1].Part}\" each say they are the grounded one, and only one part stays still.",
                "Set Grounded to no on every one of them but the part that stays still.");
        }
    }

    private static bool Is(object? given) => given is Assembly made && (made.Children.Count > 0 || made.Faces().Count == 0);

    private static bool Holds(object? given) => Is(given) || (given is not Assembly && given is System.Collections.Generic.IEnumerable<object> items && items.Any(Holds));
    // </exported>
}
