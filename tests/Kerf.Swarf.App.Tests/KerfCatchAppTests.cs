using Kerf.Exchange;
using Kerf.Modeling;
using Kerf.Swarf.Core;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The catches around Kerf in the app and its store, under one rule (C10, <see cref="KerfFaults"/>), each thrown where the
/// read is seamed (<c>KerfSeam.Throwing</c>): Measure's row, the import check, and the net's verdict of a bug in Kerf that
/// no catch converted (the second review of <c>kerf/offline-21</c>: S4, N2 and N5).
/// </summary>
public sealed class KerfCatchAppTests
{
    // Each kind, as Kerf or Swarf would throw it at the read.
    private static Action Thrower(string kind) => kind switch
    {
        "refusal" => () => _ = new Kerf.Geometry.Direction3D(0, 0, 0),
        // A bug in Kerf by its own mark: a failed result holding kerf.engine-fault, read (Kerf 0.12, its decision 3370, says
        // Whose.Bug of it). A colour out of range was one before 0.12, and is now the caller's (its decision 3368).
        "bug" => () => _ = Kerf.Result<int>.Failure(Kerf.Diagnostic.Error(Kerf.DiagnosticCode.EngineFault, "A planted fault, 5 long.")).Value,
        "null" => Kerf.Testing.Inside.Thrower.Null,
        "cast" => Kerf.Testing.Inside.Thrower.Cast,
        "index" => Kerf.Testing.Inside.Thrower.Index,
        "divide" => Kerf.Testing.Inside.Thrower.Divide,
        "argument-unmarked" => Kerf.Testing.Inside.Thrower.OutOfRange,
        "swarf" => () => throw new InvalidOperationException("Swarf's own."),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    [Theory]
    [InlineData("bug")]
    [InlineData("null")]
    [InlineData("cast")]
    [InlineData("index")]
    [InlineData("divide")]
    [InlineData("argument-unmarked")]
    [InlineData("swarf")]
    public void The_import_check_says_a_bug_in_Kerf_as_Kerfs_never_as_a_file_Swarf_cant_read(string kind)
    {
        // A STEP file Kerf reads well, then its read made to throw: before the second review, a null reference, a bad cast,
        // an index or a division inside Kerf's reader was "couldn't be read as a solid", a bug in Kerf put on the maker's file.
        using var stream = new MemoryStream();
        Assert.True(Exporters3D.ExportStep(new Box(1, 1, 1), stream, StepWriteOptions.Default with { Timestamp = "2026-12-06T00:00:00" }, TestContext.Current.CancellationToken).IsSuccess);
        var file = ImportFiles.Embedded("box.step", stream.ToArray());
        Assert.IsType<PartValue>(Importing.Read(file, Registry.Default, TestContext.Current.CancellationToken));

        using (KerfSeam.Throwing("step-read", Thrower(kind)))
        {
            var error = Assert.IsType<ErrorValue>(Importing.Read(file, Registry.Default, TestContext.Current.CancellationToken));
            if (kind is "argument-unmarked" or "swarf")
            {
                // An argument exception Kerf doesn't mark may be its reader's refusal, and Swarf's own isn't Kerf's: as before.
                Assert.Equal("swarf.import-unreadable", error.Code);
            }
            else
            {
                Assert.Equal(KerfFaults.Fault, error.Code);
                Assert.Contains("bug in Kerf", error.Message, StringComparison.Ordinal);
                Assert.True(FaultCodes.Of(error));
            }
        }
    }

    [Theory]
    [InlineData("refusal")]
    [InlineData("bug")]
    [InlineData("null")]
    public void Measures_row_says_Kerfs_refusal_of_a_box_as_unknown_and_a_bug_in_Kerf_as_Kerfs(string kind)
    {
        using (KerfSeam.Throwing("box", Thrower(kind)))
        {
            // A part of its own each time: a part's elements and boxes are kept with it.
            Part block = new Box(40, 30, 20);
            var words = Measuring.ElementWords(block, ElementKind.Face, 0, Settings.Default);
            if (kind == "refusal")
            {
                // Kerf refused the box: an unknown box (C32), said as such, with Kerf's words as the row's help.
                Assert.Equal("not measured: Kerf refused to work out this face's box", words);
                Assert.NotNull(Measuring.ElementWhyNot(block, ElementKind.Face, 0, Settings.Default));
            }
            else
            {
                // A bug in Kerf, marked or of a bug's kind thrown inside Kerf: Kerf's, with its code, so Report a problem… is
                // offered under it.
                Assert.Equal($"not measured: Kerf met a fault of its own measuring this face, a bug in Kerf ({KerfFaults.Fault})", words);
            }

            // In a document of another unit Kerf's words say that they are Kerf's, in millimetres, wherever they hold a figure.
            Assert.Equal(InWords.Kerfs(Measuring.ElementWhyNot(block, ElementKind.Face, 0, Settings.Default), NumberUnit.Inch),
                         Measuring.ElementWhyNot(block, ElementKind.Face, 0, Settings.Default with { Length = NumberUnit.Inch }));
            if (kind == "bug")
            {
                Assert.StartsWith(InWords.InMillimetres, Measuring.ElementWhyNot(block, ElementKind.Face, 0, Settings.Default with { Length = NumberUnit.Inch }));
            }
        }
    }

    [Theory]
    [InlineData("refusal-unmarked")]
    [InlineData("argument-unmarked")]
    [InlineData("argument")]
    [InlineData("argument-null")]
    public void A_search_for_a_rule_says_what_Kerf_doesnt_mark_as_Swarfs_or_Kerfs_to_report_never_as_Kerf_refusing(string kind)
    {
        // The third review (S1): thrown inside Kerf but not marked by it, it may be a refusal or a bug; Kerf's diagnostic of
        // it would say engine.fault. So never "Kerf refused" with no report: "Swarf or Kerf", reported, as the evaluator.
        Action throws = kind switch
        {
            "refusal-unmarked" => Kerf.Testing.Inside.Thrower.Refusal,
            "argument-unmarked" => Kerf.Testing.Inside.Thrower.OutOfRange,
            "argument" => Kerf.Testing.Inside.Thrower.Argument,
            _ => Kerf.Testing.Inside.Thrower.ArgumentNull,
        };
        var e = Assert.ThrowsAny<Exception>(throws);
        Assert.Equal(FaultOf.Unknown, Choose.Whose(e));
        Assert.True(Choose.Reported(Choose.Whose(e)));
        Assert.Contains("a fault in Swarf or in Kerf", Choose.FaultSaid(Choose.Whose(e)), StringComparison.Ordinal);

        // Kerf's marked refusal stays one, not reported; Kerf's bug and Swarf's own as before.
        Assert.Equal(FaultOf.KerfRefused, Choose.Whose(Assert.ThrowsAny<Exception>(Thrower("refusal"))));
        Assert.False(Choose.Reported(FaultOf.KerfRefused));
        Assert.Equal(FaultOf.KerfBug, Choose.Whose(Assert.ThrowsAny<Exception>(Thrower("bug"))));
        Assert.Equal(FaultOf.KerfBug, Choose.Whose(Assert.ThrowsAny<Exception>(Thrower("null"))));
        Assert.Equal(FaultOf.Swarf, Choose.Whose(Assert.ThrowsAny<Exception>(Thrower("swarf"))));
    }

    [Fact]
    public void The_net_says_a_bug_in_Kerf_as_Kerfs_however_it_reaches_it()
    {
        Exception Thrown(Action throws) => Assert.ThrowsAny<Exception>(throws);

        // Converted by a catch (KerfFaulted), raw (marked by Kerf, or of a bug's kind thrown inside it), or in a task's
        // AggregateException: each Kerf's.
        Assert.True(SwarfFault.IsKerfs(new KerfFaulted("a box", [], asked: true)));
        Assert.True(SwarfFault.IsKerfs(Thrown(Thrower("bug"))));
        Assert.True(SwarfFault.IsKerfs(Thrown(Thrower("null"))));
        Assert.True(SwarfFault.IsKerfs(new AggregateException(new KerfFaulted("a box", [], asked: true))));
        Assert.True(SwarfFault.IsKerfs(new AggregateException(new AggregateException(Thrown(Thrower("bug"))))));
        Assert.True(new SwarfFault(new AggregateException(new KerfFaulted("a box", [], asked: true)), FaultDuring.Elsewhere, DateTimeOffset.UnixEpoch).InKerf);

        // Kerf's refusal is no bug, Swarf's own is Swarf's, and an aggregate of several is never read as one of them.
        Assert.False(SwarfFault.IsKerfs(Thrown(Thrower("refusal"))));
        Assert.False(SwarfFault.IsKerfs(Thrown(Thrower("swarf"))));
        Assert.False(SwarfFault.IsKerfs(new AggregateException(Thrown(Thrower("swarf")))));
        Assert.False(SwarfFault.IsKerfs(new AggregateException(new KerfFaulted("a box", [], asked: true), Thrown(Thrower("swarf")))));
    }
}
