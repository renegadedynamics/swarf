using System.Runtime.CompilerServices;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Tests;

/// <summary>
/// Makes every test the sweep for a length no document's unit could change (<see cref="InWords"/>): an error, a warning, a
/// place or a refusal made anywhere in a run with a length written as its millimetres alone ("5 mm" with no value beside
/// it) fails there and then, naming the figure. In a document in inches it would read in millimetres. Quote what the
/// maker typed with <see cref="InWords.AsTyped"/>; write a length with the figure's formatter, or
/// <see cref="InWords.Fixed(string?)"/> for one that is always the same.
/// </summary>
internal static class LengthsCarried
{
    /// <summary>The first few, for a test that asks whether any was made: one thrown inside a node's work is said as the
    /// node's fault, and a test that expects a failure there might take it for its own.</summary>
    internal static System.Collections.Concurrent.ConcurrentQueue<string> Found { get; } = [];

#pragma warning disable CA2255 // Started once, before any test runs, for the whole test assembly: what module initialisers are for.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Start()
    {
        InWords.Made = MustCarry;
        InWords.Left = MustBeSaid;
    }

    /// <summary>Refuses words shown with a length still carried in them: whoever shows words says them in the document's
    /// unit first (<see cref="InWords.In(string, NumberUnit)"/>).</summary>
    internal static void MustBeSaid(string? words)
    {
        if (words?.Any(c => c is >= '\uFDD0' and <= '\uFDEF') == true)
        {
            Fail($"Words are shown with a length still carried in them, not said in the document's unit: \"{words}\"");
        }
    }

    private static void MustCarry(string words)
    {
        if (InWords.Uncarried(words) is { } figure)
        {
            Fail($"A message has a length that isn't carried, so it would read in millimetres in any document: \"{figure}\" in \"{InWords.Plain(words)}\"");
        }
    }

    private static void Fail(string said)
    {
        if (Found.Count < 100)
        {
            Found.Enqueue(said);
            Console.Error.WriteLine(said);
        }

        throw new InvalidOperationException(said);
    }
}
