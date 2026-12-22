// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), where a list in it is made without an item that is off and there is a loft to say so.

using System.Collections.Immutable;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// What a list was made without. In the graph a list's value holds it (<see cref="Values.ListValue.LeftOut"/>), so it goes
/// wherever the list does: through a path, a group, a function, a loop, an If. The exported code's lists are plain ones with
/// nowhere to hold it, so there it is kept beside the list itself, by the same rule: one list, whatever hands it on, and
/// a Push's new list has its old one's. What takes the list asks it, never how it came.
/// </summary>
public static class Lists
{
    // <exported>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ImmutableList<object>, int[]> Gone = new();

    /// <summary>A list made without its items at these places, counted from 1, as they are off.</summary>
    public static ImmutableList<object> Without(ImmutableList<object> list, params int[] places)
    {
        // .NET keeps one empty list for everyone, so nothing can be said of it alone.
        if (places.Length > 0 && !list.IsEmpty)
        {
            Gone.AddOrUpdate(list, places);
        }

        return list;
    }

    /// <summary>The list with an item more at its end, and what it was made without.</summary>
    public static ImmutableList<object> Push(ImmutableList<object> list, object item) => Without(list.Add(item), LeftOut(list));

    /// <summary>The places, counted from 1, of the items a list was made without.</summary>
    public static int[] LeftOut(object? list) => list is ImmutableList<object> made && Gone.TryGetValue(made, out var places) ? places : [];
    // </exported>
}
