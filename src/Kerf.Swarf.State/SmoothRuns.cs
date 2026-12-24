using Kerf.Modeling;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Topology;

namespace Kerf.Swarf.State;

/// <summary>
/// The whole smooth run (step 21 of docs/kerf-features.md; C14, proposed 24 December 2026): the edges picked, taken on to every edge that carries
/// smoothly on from them, one press for a slot's rim or a rounded outline. What is kept is the rule, the picks' own with a chain step after it, so
/// the run is followed again after each edit.
/// </summary>
public static class SmoothRuns
{
    /// <summary>What the command is called wherever it is offered.</summary>
    public const string Name = "The whole smooth run";

    /// <summary>What a run is, for the command's help.</summary>
    public const string About = "Picks every edge that carries on smoothly from the edges picked: a slot's rim or a rounded outline from one of its edges. It stops at " +
                                "a corner, and where two edges carry on alike, and says so. The rule kept follows the run again after each edit.";

    /// <summary>A run found: the edges' numbers, the rule that selects exactly them (null where none is known), and what to say of it, if anything.</summary>
    public sealed record Found(int[] Edges, SelectorSteps? Rule, string? Said);

    /// <summary>The run the picked edges are part of.</summary>
    /// <param name="part">The shape they are of.</param>
    /// <param name="picked">Their numbers.</param>
    /// <param name="rule">The rule they are kept by now, where the maker has seen one; else the simplest is found.</param>
    public static Found Of(ModelShape part, IReadOnlyCollection<int> picked, SelectorSteps? rule = null)
    {
        var all = part.Edges().AsShapes();
        ShapeList<Shape> run;
        try
        {
            run = SwarfSteps.Chained(part, new ShapeList<Shape>(picked.Select(n => all[n])));
        }
        catch (SelectorException e)
        {
            return new Found([.. picked.Order()], null, e.Message);
        }

        int[] numbers = [.. Enumerable.Range(0, all.Count).Where(n => run.Any(r => r.IsSame(all[n])))];
        var stops = Said(SwarfSteps.Stops(part, run));
        if (numbers.Length == picked.Count)
        {
            return new Found(numbers, null, $"No other edge carries on smoothly from {(picked.Count == 1 ? "this one" : "these")}." + (stops is null ? "" : " " + stops));
        }

        // Numbers can't be narrowed or added to by a step, so a pick with no rule of its own has none for its run either.
        var from = rule is { IsNumbered: false } ? rule : SelectorSearch.Suggest(part, Core.Selection.Selects.Edges, picked, count: 1).FirstOrDefault();
        var chained = from?.Then(new ChainStep());
        return new Found(numbers, chained is not null && Selects(part, chained, numbers) ? chained : null, stops);
    }

    /// <summary>The rules found for some picks, the one they were picked by first, where it selects exactly them.</summary>
    public static IReadOnlyList<SelectorSteps> First(IReadOnlySet<ElementRef> picks, ModelShape part, Selects of, int[] numbers, IReadOnlyList<SelectorSteps> found) =>
        of == Core.Selection.Selects.Edges && picks is PickList { Rule: { } rule } && Selects(part, rule, numbers) ? [rule, .. found.Where(f => !Equals(f, rule))] : found;

    /// <summary>
    /// While choosing edges for a node: the picks taken on to the whole of their smooth run, and its rule kept, as one more change of the choice.
    /// Nothing changes, and why is said, with nothing picked yet, or no edge to carry on to.
    /// </summary>
    public static AppState Choosing(AppState s, Choose.Search? search = null)
    {
        if (s.Choosing is not { } c)
        {
            return s;
        }

        if (c.Selects != Core.Selection.Selects.Edges || s.Picked.Count == 0)
        {
            return s with { Choosing = c with { Said = c.Selects != Core.Selection.Selects.Edges ? "A smooth run is of edges, and this takes faces." : NothingPicked } };
        }

        if (Choose.Part(s, c) is not { } part)
        {
            return s; // it waits for the shape, as a click does
        }

        var item = s.Picked.First().Item;
        var found = Of(part, [.. s.Picked.Select(p => p.Index)], c.Rule);
        return found.Edges.Length == s.Picked.Count
            ? s with { Choosing = c with { Said = found.Said } }
            : Choose.Taken(s, new PickList(found.Edges.Select(n => new ElementRef(item, ElementKind.Edge, n))) { Rule = found.Rule }, found.Said, search);
    }

    /// <summary>What is said with no edge picked to start from.</summary>
    public const string NothingPicked = "Pick an edge first: the run is the edges that carry on smoothly from it.";

    private static bool Selects(ModelShape part, SelectorSteps rule, int[] numbers)
    {
        try
        {
            return SelectorSearch.Selected(part, Core.Selection.Selects.Edges, rule).SequenceEqual(numbers);
        }
        catch (SelectorException)
        {
            return false;
        }
    }

    // Where the run stops short of what a maker may have meant, and what to do.
    private static string? Said(IReadOnlyList<SwarfSteps.Stop> stops)
    {
        if (stops.Count == 0)
        {
            return null;
        }

        var said = stops[0].Turn is { } turn
            ? $"The run stops at a slight corner, of {NumberValue.Format(Math.Round(turn, 1))}°: pick the edge past it too, if you want it."
            : "The run stops where more than one edge carries on smoothly: pick the one you mean too.";
        return stops.Count == 1 ? said : $"{said} It stops so at {stops.Count - 1} other {(stops.Count == 2 ? "place" : "places")} too.";
    }
}
