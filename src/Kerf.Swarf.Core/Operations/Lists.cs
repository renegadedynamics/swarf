// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), where a list in it is made without an item that is off and there is something to say so.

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

    /// <summary>What to do about an item that is off.</summary>
    public const string TurnOn = "If that isn't meant, turn it on again; if it is, take it out of the list.";

    /// <summary>What is said of the items of a list that are off, and of those of any list inside it, each by its place in its own list.</summary>
    public static System.Collections.Generic.IEnumerable<string> ItemsOff(string input, object? given, string made, string within = "")
    {
        if (given is not ImmutableList<object> list)
        {
            yield break;
        }

        var off = LeftOut(list);
        if (off.Length > 0)
        {
            yield return off.Length == 1 ? $"Item {off[0]} of the list of {input}{within} is off, so the {made} was made without it."
                : $"Items {string.Join(", ", off.Take(off.Length - 1))} and {off[^1]} of the list of {input}{within} are off, so the {made} was made without them.";
        }

        for (var n = 0; n < list.Count; n++)
        {
            // An empty list can't hold what it was made without, so that it is empty is said instead.
            if (list[n] is ImmutableList<object> { IsEmpty: true })
            {
                yield return $"Item {PlaceOf(list, n)} of the list of {input}{within} is a list with nothing in it, or nothing that is on, so the {made} was made without it.";
            }

            foreach (var said in list[n] is not ImmutableList<object> ? [] : ItemsOff(input, list[n], made, $" (the list that is its item {PlaceOf(list, n)}){within}"))
            {
                yield return said;
            }
        }
    }

    /// <summary>Where an item is in its list as the maker sees it, counted from 1, past those that are off.</summary>
    public static int PlaceOf(object list, int n)
    {
        var off = LeftOut(list);
        return Enumerable.Range(1, n + 1 + off.Length).Except(off).ElementAt(n);
    }
    // </exported>
}
