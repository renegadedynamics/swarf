using Schematiq.Collections;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A length in a message carries its value (owner, 23 December 2026), so whoever shows it writes it in the document's unit:
/// in millimetres to the letter as it was written, in any other from the value and never from the digits.
/// </summary>
public sealed class InWordsTests
{
    private static string F(double mm, string text, int? places = null, bool? up = null) => InWords.Figure(mm, text, places, up);

    public static TheoryData<string, string, string> Said()
    {
        var of = new TheoryData<string, string, string>();
        void Add(string words, string mm, string inch) => of.Add(words, mm, inch);

        Add($"The wall is {F(25.4, "25.4")} mm thick.", "The wall is 25.4 mm thick.", "The wall is 1 in thick.");
        Add($"{F(3, "3")} × {F(4, "4")} mm", "3 × 4 mm", "0.1181 × 0.1575 in");
        Add($"at ({F(25.4, "25.4")}, {F(-50.8, "-50.8")}, {F(0, "0")}) mm", "at (25.4, -50.8, 0) mm", "at (1, -2, 0) in");
        Add($"from {F(1, "1")} to {F(2, "2")} mm", "from 1 to 2 mm", "from 0.0394 to 0.0787 in");
        // An area and a volume, by the power after them; an angle and a count beside a length are neither.
        Add($"{F(645.16, "645.16")} mm² and {F(16387.064, "16387.064")} mm³", "645.16 mm² and 16387.064 mm³", "1 in² and 1 in³");
        Add($"{F(45, "45")}° over {F(254, "254")} mm, {F(3, "3")} times", "45° over 254 mm, 3 times", "45° over 10 in, 3 times");
        // A place with no unit after it, marked as one.
        Add($"near {InWords.Alone($"({F(25.4, "25.4")}, {F(0, "0")})")}.", "near (25.4, 0).", "near (1, 0).");
        // Rounded the way it was: the least a maker must give up, the most down.
        Add($"at least {F(0.1, "0.1", 2, true)} mm", "at least 0.1 mm", "at least 0.004 in");
        Add($"at most {F(0.1, "0.1", 2, false)} mm", "at most 0.1 mm", "at most 0.0039 in");
        // Small, huge and as good as nothing: a length that isn't nought is never said as nought.
        Add($"{F(1e-7, "0.0000001")} mm", "0.0000001 mm", "0.0000000039 in");
        Add($"{F(-0.0, "-0")} mm", "-0 mm", "-0 in");
        Add($"{F(2.54e9, "2540000000")} mm", "2540000000 mm", "100000000 in");
        // Words to type, and a length whose text holds its unit.
        Add($"type {InWords.AsTyped("40 mm")}", "type 40 mm", "type 40 mm");
        Add($"past {InWords.Whole(25400, "25.4 m")}", "past 25.4 m", "past 1000 in");
        // A name is never read, whatever it holds.
        Add($"10 mm plate is {F(25.4, "25.4")} mm from \"5 mm\"", "10 mm plate is 25.4 mm from \"5 mm\"", "10 mm plate is 1 in from \"5 mm\"");
        // Said "mm" only where the word ends there.
        Add($"{F(25.4, "25.4")} mmx", "25.4 mmx", "25.4 mmx");
        Add("nothing to say", "nothing to say", "nothing to say");
        return of;
    }

    [Theory]
    [MemberData(nameof(Said))]
    public void ALengthReadsAsWrittenInMillimetresAndFromItsValueInInches(string words, string mm, string inch)
    {
        Assert.Equal(mm, InWords.Plain(words));
        Assert.Equal(mm, InWords.In(words, NumberUnit.Millimetre));
        var said = InWords.In(words, NumberUnit.Inch);
        Assert.Equal(inch, said);
        Assert.Equal(said, InWords.In(said, NumberUnit.Inch)); // said once: never converted twice
    }

    [Fact]
    public void FixedWordsAreReadAndTheValuesBetweenThemNever()
    {
        var name = "10 mm plate";
        Assert.Equal("0.00039 in will do for 10 mm plate", InWords.In(InWords.Fixed($"0.01 mm will do for {name}"), NumberUnit.Inch));
        Assert.Equal("0.0039 to 0.0394 in", InWords.In(InWords.Fixed($"{F(0.1, "0.1")} to 1 mm"), NumberUnit.Inch));
        Assert.Null(InWords.Fixed(null));
        Assert.Null(InWords.In((string?)null, NumberUnit.Inch));
    }

    [Fact]
    public void ALengthNotCarriedIsFoundAndATypedOneIsnt()
    {
        Assert.Equal("5 mm", InWords.Uncarried("a hole 5 mm across"));
        Assert.NotNull(InWords.Uncarried($"{F(1, "1")} mm and 2) mm²"));
        Assert.Null(InWords.Uncarried($"{F(1, "1")} mm and ({F(2, "2")}) mm² or {InWords.AsTyped("5 mm")}"));
        Assert.Null(InWords.Uncarried("a comma in mm, or M5"));
    }

    [Theory]
    [InlineData("cm", "2.54 cm")]
    [InlineData("m", "0.0254 m")]
    [InlineData("ft", "0.0833 ft")]
    public void EveryUnitOfADocument(string key, string said) =>
        Assert.StartsWith(said[..^(key.Length + 1)], InWords.In($"{F(25.4, "25.4")} mm", NumberUnit.Find(key)!), StringComparison.Ordinal);

    [Fact]
    public void KerfsWordsAreQuotedInMillimetresAndSaidToBe()
    {
        Assert.Equal("the edge is 3 long", InWords.Kerfs("the edge is 3 long", NumberUnit.Millimetre));
        Assert.Equal(InWords.InMillimetres + "the edge is 3 long", InWords.Kerfs("the edge is 3 long", NumberUnit.Inch));
        Assert.Equal(InWords.InMillimetres + "the edge is 3 long", InWords.Kerfs(InWords.Kerfs("the edge is 3 long", NumberUnit.Inch), NumberUnit.Inch));
        Assert.Equal("the edge is 3 long", InWords.OfKerf(InWords.Kerfs("the edge is 3 long", NumberUnit.Inch)));
        Assert.Equal("no figure here", InWords.Kerfs("no figure here", NumberUnit.Inch));
        Assert.Equal("(Kerf's own words, its lengths in millimetres) ", InWords.InMillimetres);

        // In a message of Swarf's: said to be Kerf's from where they begin.
        var said = $"It is {F(25.4, "25.4")} mm. Kerf: {InWords.Quoted("face 3 is 2 mm")}";
        Assert.Equal("It is 25.4 mm. Kerf: face 3 is 2 mm", InWords.Plain(said));
        Assert.Equal($"It is 1 in. Kerf: {InWords.InMillimetres}face 3 is 2 mm", InWords.In(said, NumberUnit.Inch));
    }

    /// <summary>Swarf's own words kept as a detail, and Kerf's figures of a file in inches, are never said to be Kerf's
    /// lengths in millimetres; a length of Swarf's in them is in the document's unit.</summary>
    [Fact]
    public void ADetailThatIsntKerfsWordsInMillimetresIsntSaidToBe()
    {
        var error = new ErrorValue("test.code", "It failed.") { Detail = InWords.NotKerfs($"Line 3 is {F(25.4, "25.4")} mm long.") };
        Assert.Equal("Line 3 is 25.4 mm long.", error.Detail);
        var said = error.In(NumberUnit.Inch);
        Assert.Equal("Line 3 is 1 in long.", said.Detail);
        Assert.Equal(said.Detail, said.In(NumberUnit.Inch).Detail); // said again, still not taken for Kerf's
        Assert.Equal("Line 3", (new Notice("test.code", "It may be wrong.") { Detail = InWords.NotKerfs("Line 3") }).In(NumberUnit.Inch).Detail);
        Assert.Equal(InWords.InMillimetres + "Line 3", (new Notice("test.code", "It may be wrong.") { Detail = "Line 3" }).In(NumberUnit.Inch).Detail);
    }

    /// <summary>A limit in fixed words is taken as it is said: a least rounds up, a most down.</summary>
    [Theory]
    [InlineData("Choose 0.001 mm or more; 0.01 mm is fine.", "Choose 0.00004 in or more; 0.00039 in is fine.")]
    [InlineData("There must be at least 1 mm there.", "There must be at least 0.0394 in there.")]
    [InlineData("Give more than 0.001 mm.", "Give more than 0.00004 in.")]
    [InlineData("Give at most 5 mm.", "Give at most 0.1968 in.")]
    [InlineData("Give 5 mm or less.", "Give 0.1968 in or less.")]
    [InlineData("Give no more than 5 mm.", "Give no more than 0.1968 in.")]
    public void ALimitInFixedWordsIsRoundedSoItIsTaken(string words, string inches)
    {
#pragma warning disable CA1857 // Constant in each case above.
        var made = InWords.Fixed(words);
#pragma warning restore CA1857
        Assert.Equal(words, InWords.Plain(made));
        Assert.Equal(inches, InWords.In(made, NumberUnit.Inch));
    }

    /// <summary>What a value holds is said in the unit too, all the way down, so a warning a list carries is the same one as
    /// its item's (Check fit counted it twice).</summary>
    [Fact]
    public void WhatAValueHoldsIsSaidInTheUnitAllTheWayDown()
    {
        var warning = new Notice("test.note", $"Only {F(12.7, "12.7")} mm.") { Grave = true };
        Value item = new NumberValue(1, Dimension.Length) { Warnings = [warning] };
        Value bare = new NumberValue(2, Dimension.Length);
        Value list = new ListValue(SchematiqList.Create(bare, item)) { Warnings = [warning] };
        Value group = GroupValue.Empty with { Named = GroupValue.Empty.Named.SetItem("a", list), Shape = item };
        Value off = new OffValue(default, group);

        var said = (GroupValue)((OffValue)InWords.In(off, NumberUnit.Inch)).Passed!;
        var held = (ListValue)said.Named["a"];
        Assert.Equal("Only 0.5 in.", held.Warnings.Single().Message);
        Assert.Equal(held.Warnings.Single(), held.Items[1].Warnings.Single());
        Assert.Equal(held.Warnings.Single(), said.Shape!.Warnings.Single());
        Assert.Same(bare, held.Items[0]);

        // Nothing to say in it: itself, so nothing that is drawn or kept by it is made again.
        Value quiet = new ListValue(SchematiqList.Create(bare));
        Assert.Same(quiet, InWords.In(quiet, NumberUnit.Inch));
        Value quietGroup = GroupValue.Empty with { Named = GroupValue.Empty.Named.SetItem("a", quiet) };
        Assert.Same(quietGroup, InWords.In(quietGroup, NumberUnit.Inch));
    }

    [Fact]
    public void TwoFiguresToldApartInMillimetresStayApartInInches()
    {
        // Every step of each number of places, over a span of sizes: rounding in inches is never the coarser.
        for (var places = 0; places <= 4; places++)
        {
            var step = Math.Pow(10, -places);
            for (var n = 1; n < 400; n++)
            {
                string Of(double mm) => InWords.In($"{F(mm, mm.ToString($"F{places}", System.Globalization.CultureInfo.InvariantCulture))} mm", NumberUnit.Inch);
                Assert.NotEqual(Of(n * step), Of((n + 1) * step));
            }
        }
    }

    [Fact]
    public void AnErrorItsPlacesAndAWarningAreSaidInTheUnit()
    {
        var place = new Place($"the edge at ({F(25.4, "25.4")}, {F(0, "0")}, {F(0, "0")}) mm");
        var error = new ErrorValue("test.code", $"It is {F(25.4, "25.4")} mm.") { Try = $"Give {F(50.8, "50.8")} mm.", Detail = "Kerf says 3", Where = [place] };
        Assert.Equal("It is 25.4 mm.", error.Message);
        var said = error.In(NumberUnit.Inch);
        Assert.Equal(("It is 1 in.", "Give 2 in.", InWords.InMillimetres + "Kerf says 3", "the edge at (1, 0, 0) in"), (said.Message, said.Try, said.Detail, said.Where.Single().Description));
        Assert.Equal(said, said.In(NumberUnit.Inch) with { Where = said.Where });

        Value value = new NumberValue(1, Dimension.Length) { Warnings = [new Notice("test.note", $"Only {F(12.7, "12.7")} mm.")] };
        var inches = InWords.In(value, NumberUnit.Inch);
        Assert.Equal("Only 0.5 in.", inches.Warnings.Single().Message);
        Assert.Same(inches, InWords.In(value, NumberUnit.Inch)); // kept, so what is shown isn't new each time it's read
        Assert.Same(value, InWords.In(value, NumberUnit.Millimetre));
        Assert.Equal("Only 12.7 mm.", value.Warnings.Single().Message);
    }
}
