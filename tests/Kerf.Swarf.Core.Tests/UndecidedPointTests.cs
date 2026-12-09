using System.Collections.Immutable;
using System.Reflection;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A point Kerf can't place inside or outside a shape (Kerf 0.10.0, its decision 9502; Swarf's request 43) is never taken
/// as outside: Swarf's own questions refuse in its words (<see cref="Checks.Decided"/>), and Kerf's failures of an
/// operation are said by <see cref="Explain"/>. No ordinary shape reaches it (Kerf's own tests reach it only by a switch of
/// theirs), so Kerf's throw is made here as Kerf makes it.
/// </summary>
public sealed class UndecidedPointTests
{
    // Kerf's ModelingException carrying one error, as IsInside throws it where the point can't be decided.
    private static ModelingException Thrown(DiagnosticCode code, string words)
    {
        var made = typeof(ModelingException).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, [typeof(string), typeof(ImmutableArray<Diagnostic>), typeof(Exception)]);
        Assert.NotNull(made); // Kerf's constructor as 0.10.0-offline.3 has it: a test of the test, if Kerf changes it
        return (ModelingException)made.Invoke([words, ImmutableArray.Create(Diagnostic.Error(code, words)), null]);
    }

    [Fact]
    public void An_undecided_point_is_refused_in_Swarfs_words_never_read_as_outside()
    {
        var point = new Point3D(1.5, -2, 0.25);
        var refused = Assert.Throws<Refused>(() => Checks.Decided(_ => throw Thrown(Kerf.Measurement.MeasurementDiagnostics.ClassificationUnknown, "Kerf's own words."), point));
        Assert.Equal(Checks.Undecided, refused.Code);
        Assert.Contains("(1.5, -2, 0.25)", refused.Said, StringComparison.Ordinal);
        Assert.Contains("isn't taken as outside", refused.Said, StringComparison.Ordinal);
        Assert.Equal("Kerf's own words.", refused.Detail);
        Assert.NotEmpty(refused.Try);

        // Kerf's answer where it has one, and any other failure of Kerf's left as it is.
        Assert.True(Checks.Decided(p => p.X > 1, point));
        Assert.False(Checks.Decided(p => p.X > 2, point));
        Assert.Throws<ModelingException>(() => Checks.Decided(_ => throw Thrown(ModelingDiagnostics.NoFaces, "Something else."), point));
    }

    [Theory]
    [InlineData("op.join", "measurement.classification-unknown", "join")]
    [InlineData("op.hole", "measurement.classification-unknown", "hole")]
    [InlineData("op.shell", "measurement.classification-unknown", "shell")]
    public void Kerfs_failure_for_an_undecided_point_is_said_for_the_operation(string operation, string code, string noun)
    {
        var error = Explain.Error(operation, null, null, ErrorValue.From(Diagnostic.Error(new DiagnosticCode(code), "Kerf's own words.")));
        Assert.Equal(code, error.Code);
        Assert.StartsWith($"Kerf couldn't make the {noun} and be sure it is right", error.Message, StringComparison.Ordinal);
        Assert.Equal("Kerf's own words.", error.Detail);
        Assert.NotNull(error.Try);

        // First among the operation's codes: it is why the rest failed.
        var both = ErrorValue.From([Diagnostic.Error(new DiagnosticCode("boolean.failed"), "First."), Diagnostic.Error(new DiagnosticCode(code), "Then.")]);
        Assert.StartsWith("Kerf couldn't make the", Explain.Error(operation, null, null, both).Message, StringComparison.Ordinal);
    }
}
