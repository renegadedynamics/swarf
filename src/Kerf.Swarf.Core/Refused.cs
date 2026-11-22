// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever that code can refuse or warn: so a refusal in the app and in the exported code is
// one type, with one code and the same words, and the exported code keeps what Swarf would warn of where its caller can
// read it (ExportedSource writes it).
namespace Kerf.Swarf.Core;

// <exported>
/// <summary>What Swarf refuses, thrown where its node would fail (C9): the code Swarf shows, what is wrong, and what to
/// try, as the node says them.</summary>
public sealed class Refused(string code, string said, string tryThis = "") : System.Exception(code + ": " + said)
{
    public string Code { get; } = code;

    public string Said { get; } = said;

    public string Try { get; } = tryThis;

    /// <summary>The refusal, where a value of <typeparamref name="T"/> is wanted: thrown where the node fails, so the code
    /// goes no further, as the graph doesn't.</summary>
    public static T Throw<T>(string code, string said, string tryThis = "") => throw new Refused(code, said, tryThis);

    /// <summary>What Kerf makes, or, where Kerf refuses it with an exception and no code of its own (an argument it can't
    /// take: a sphere's face to draft), the node's refusal, in its words, Kerf's after them.</summary>
    public static T Unless<T>(System.Func<T> kerf, string code, string said, string tryThis = "")
    {
        try
        {
            return kerf();
        }
        catch (System.ArgumentException e)
        {
            throw new Refused(code, said, tryThis + (tryThis.Length > 0 ? " " : "") + "Kerf: " + e.Message);
        }
    }
}

/// <summary>Something Swarf would warn of: its code and its words, as Swarf shows them. The code goes on, as Swarf does.</summary>
public sealed record Warning(string Code, string Said);

/// <summary>
/// What Swarf would warn of, kept as the exported code runs (C9): exported code has no banner, so each warning its
/// checks meet is kept here, in the order met, for whoever ran it to read (<c>Model.Warnings.Said</c>). Build begins
/// afresh; a warning met outside a Build (Swarf's own run of the same code) is kept nowhere.
/// </summary>
public static class Warnings
{
    [System.ThreadStatic]
    private static System.Collections.Generic.List<Warning>? s_said;

    /// <summary>What was warned of in the last Build on this thread, in order.</summary>
    public static System.Collections.Generic.IReadOnlyList<Warning> Said => s_said ?? [];

    /// <summary>Begins afresh, as Build does first.</summary>
    public static void Begin() => s_said = [];

    /// <summary>Keeps a warning, within a Build.</summary>
    public static void Add(string code, string said) => s_said?.Add(new Warning(code, said));
}
// </exported>
