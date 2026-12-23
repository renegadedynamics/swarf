using Kerf.Swarf.Core;

namespace Kerf.Swarf.TrimProbe;

/// <summary>
/// Each case's exception, thrown where it says, and whose fault the trimmed build says it is, against what it is. Any
/// other answer fails the probe (tools/trim-check/check.sh). Compiled ahead of time (the argument "aot"), the web app keeps
/// no frame of a method that threw, only of the one that caught, so there only what Kerf marks can be told, and every other
/// case must say it can't be: an answer read from such frames would put a bug in Kerf on Swarf.
/// </summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var aot = args is ["aot"];
        var byFrames = (FaultOf told) => aot ? FaultOf.Unknown : told;
        var cases = new (string Name, Func<Task<Exception>> Thrown, FaultOf Is)[]
        {
            ("a null reference thrown in Swarf's code", () => Caught(() => throw new NullReferenceException("Swarf's own.")), byFrames(FaultOf.Swarf)),
            ("Swarf's Core refusing an unknown resource", () => Caught(() => Kerf.Swarf.Core.Export.ExportedSource.Members("no.such.resource", 0)), byFrames(FaultOf.Swarf)),
            ("a null reference thrown inside Kerf", () => Caught(Kerf.Testing.Inside.Thrower.Null), byFrames(FaultOf.KerfBug)),
            ("a refusal thrown inside Kerf", () => Caught(Kerf.Testing.Inside.Thrower.Refusal), byFrames(FaultOf.KerfRefused)),
            ("a bug in Kerf rethrown across a task", () => Across(Kerf.Testing.Inside.Thrower.Null), byFrames(FaultOf.KerfBug)),
            ("Swarf's fault rethrown across a task", () => Across(() => throw new NullReferenceException("Swarf's own.")), byFrames(FaultOf.Swarf)),
            // Kerf marks its own exceptions, so they are told in every build, a bug or a refusal by Kerf's own verdict.
            ("Kerf's own code refusing a direction of no length", () => Caught(() => _ = new Kerf.Geometry.Direction3D(0, 0, 0)), FaultOf.KerfRefused),
            ("Kerf's refusal rethrown across a task", () => Across(() => _ = new Kerf.Geometry.Direction3D(0, 0, 0)), FaultOf.KerfRefused),
            // From Kerf 0.12 an argument error Kerf threw is the caller's by its verdict (Whose.Caller, its decision 3368), in the
            // kernel and in Kerf.Modeling alike, where Swarf read an out-of-range one as Kerf's bug and Kerf.Modeling threw .NET's.
            ("Kerf's argument error, the caller's by its verdict (a colour out of range)", () => Caught(() => _ = new Kerf.Color(2, 0, 0)), FaultOf.KerfRefused),
            ("Kerf.Modeling's argument error (a polyline of one point)", () => Caught(() => _ = new Kerf.Modeling.Polyline(new Kerf.Geometry.Point3D(0, 0, 0))), FaultOf.KerfRefused),
            ("Kerf's measure it couldn't confirm", () => Caught(ThrowUnconfirmed), FaultOf.KerfRefused),
            ("Kerf's approximation it wouldn't keep unwatched", () => Caught(ThrowUnwatchedFit), FaultOf.KerfRefused),
            ("a fault in Kerf already met", () => Task.FromResult<Exception>(new KerfFaulted("a trial", [], asked: false)), FaultOf.KerfBug),
        };

        Console.WriteLine($"trim-probe: {(aot ? "compiled ahead of time" : "interpreted")}");
        var wrong = 0;
        foreach (var (name, thrown, expected) in cases)
        {
            var e = await thrown();
            var said = KerfFaults.Whose(e);
            var right = said == expected;
            wrong += right ? 0 : 1;
            Console.WriteLine($"{(right ? "ok   " : "WRONG")} {name}: {said}{(right ? "" : $", not {expected}")}");
            if (!right)
            {
                // The frames as this build reads them, innermost first, so a wrong answer says why.
                foreach (var frame in new System.Diagnostics.StackTrace(e).GetFrames())
                {
                    var method = System.Diagnostics.DiagnosticMethodInfo.Create(frame);
                    Console.WriteLine($"        {(method is null ? "(unreadable)" : $"{method.DeclaringTypeName}.{method.Name}")}");
                }

                Console.WriteLine($"        as text: {e.StackTrace?.ReplaceLineEndings(" | ")}");
            }
        }

        Console.WriteLine(wrong == 0 ? $"trim-probe: all {cases.Length} cases right" : $"trim-probe: {wrong} of {cases.Length} cases wrong");
        return wrong == 0 ? 0 : 1;
    }

    // Kerf's UnconfirmedMeasureException, made as Kerf makes it (the type is internal, its constructor public; no input is
    // known to make a measure unconfirmable): what is checked is that its type alone says it is Kerf's, so where it is
    // thrown from doesn't matter. Kept through trimming by name, so the probe's publish stays free of trim warnings.
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors,
        "Kerf.Engine.Foundation.UnconfirmedMeasureException", "Kerf.Kernel.Foundation")]
    private static void ThrowUnconfirmed()
    {
        var type = Type.GetType("Kerf.Engine.Foundation.UnconfirmedMeasureException, Kerf.Kernel.Foundation", throwOnError: true)!;
        var made = type.GetConstructor(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
                                       [typeof(Kerf.Diagnostic)])!;
        throw (Exception)made.Invoke([Kerf.Diagnostic.Error(new Kerf.DiagnosticCode("measurement.unconfirmed"), "Planted by the trim probe.")]);
    }

    // Kerf's UnwatchedFitException (from Kerf 0.10.0-offline.21, its decision 5002, where an InvalidOperationException told
    // only by its frames was thrown), made as ThrowUnconfirmed makes its: an ArithmeticException Kerf marks as its failure,
    // geometry.conversion-inexact, so its type alone says it is Kerf's refusal, in every build.
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors,
        "Kerf.Engine.Foundation.UnwatchedFitException", "Kerf.Kernel.Foundation")]
    private static void ThrowUnwatchedFit()
    {
        var type = Type.GetType("Kerf.Engine.Foundation.UnwatchedFitException, Kerf.Kernel.Foundation", throwOnError: true)!;
        var made = type.GetConstructor(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
                                       [typeof(Kerf.Diagnostic)])!;
        throw (Exception)made.Invoke([Kerf.Diagnostic.Error(new Kerf.DiagnosticCode("geometry.conversion-inexact"), "Planted by the trim probe.")]);
    }

    private static Task<Exception> Caught(Action thrower)
    {
        try
        {
            thrower();
        }
        catch (Exception e)
        {
            return Task.FromResult(e);
        }

        throw new InvalidOperationException("Nothing was thrown.");
    }

    private static async Task<Exception> Across(Action thrower)
    {
        try
        {
            await Task.Run(thrower);
        }
        catch (Exception e)
        {
            return e;
        }

        throw new InvalidOperationException("Nothing was thrown.");
    }
}
