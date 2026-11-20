using System.Globalization;
using System.Text;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// Expressions as text (docs/expressions.md): <c>inputs.length - 2 * wall</c>, <c>floor(inner / 15)</c>, read into a tree
/// of inline calls whose leaves are numbers and references, and written back, so the two never disagree. Names are read
/// and written as references are (<see cref="Scopes"/>, from the node the expression is for): <c>width</c>,
/// <c>inputs.width</c>, <c>parent.width</c>, <c>holes[2]</c>; a function's input by its name; a loop's pass as
/// <c>pass</c> or <c>pass(loop)</c>. Shown as × ÷ −, typed as * / - (either is read). A plain number or a single
/// reference stays what it always was, a literal or a reference: only sums are calls.
/// <para>
/// Numbers keep the unit they are typed in (D8 of docs/format-4.md): <c>2 in + 3 mm</c>. A number typed without one (a
/// bare number) is given one as it is read, and stored with it, so no bare number is ever stored (<see cref="Parse"/>
/// gives the rule).
/// </para>
/// </summary>
public static partial class Expressions
{
    /// <summary>What a text came to: the argument, or why it can't be read and where (from 0).</summary>
    public sealed record Parsed(Argument? Argument, string? Problem = null, int At = 0);

    // The operators, by how tightly they bind, and the functions by name: their operations.
    private static readonly Dictionary<string, string> Functions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["min"] = "math.min", ["max"] = "math.max", ["abs"] = "math.abs", ["round"] = "math.round", ["floor"] = "math.floor",
        ["ceil"] = "math.ceil", ["sqrt"] = "math.sqrt", ["sin"] = "math.sin", ["cos"] = "math.cos", ["tan"] = "math.tan",
        ["asin"] = "math.asin", ["acos"] = "math.acos", ["atan"] = "math.atan", ["atan2"] = "math.atan2", ["pi"] = "math.pi",
    };

    private static readonly Dictionary<string, (string Symbol, int Precedence)> Operators = new(StringComparer.Ordinal)
    {
        // or, and, (not), comparisons, + −, × ÷, (−, a name): each binds tighter than the one before.
        ["math.or"] = ("or", 1), ["math.and"] = ("and", 2),
        ["math.less"] = ("<", 4), ["math.at-most"] = ("≤", 4), ["math.equal"] = ("=", 4), ["math.not-equal"] = ("≠", 4),
        ["math.at-least"] = ("≥", 4), ["math.greater"] = (">", 4),
        ["math.add"] = ("+", 5), ["math.subtract"] = ("−", 5), ["math.multiply"] = ("×", 6), ["math.divide"] = ("÷", 6),
    };

    /// <summary>Whether an argument is an expression's tree (a call of what expressions are made of).</summary>
    public static bool Is(Argument argument) =>
        argument is Call c && Registry.Default.Find(c.Operation)?.Category == BuiltIn.ExpressionCategory;

    // ----- Reading

    /// <summary>
    /// An expression read from text, for an argument of the node <paramref name="from"/> that takes numbers of
    /// <paramref name="unit"/> (null if it takes any: a Number node's value, a switch's). This is the assistants' text and
    /// the app's alike, but for the decimal comma, which only the app's fields read (<see cref="ParseField"/>).
    /// <para>
    /// <b>Bare numbers</b> (D8; a number typed without a unit) are given one as they are read, never later:
    /// </para>
    /// <list type="bullet">
    /// <item>On its own, or in a sum of bare numbers alone, a bare number is of the field's kind: a length in the
    /// document's unit (<see cref="Graph.Settings"/>), an angle in degrees, a plain number in a count.</item>
    /// <item>Beside a number of a kind that can be told from the graph as it stands, in a sum, a comparison, min, max or
    /// atan2, it is of that kind: typed <c>width + 0.5</c> in an inch document, it is stored and shown as
    /// <c>width + 0.5 in</c>. The kind is told from a literal's unit, a Number node's own value, a sketch's dimension, a
    /// function input's declared unit, a loop's pass (plain), followed through names, paths and the operators.</item>
    /// <item>Beside something whose kind can't be told (a call's result, an item no node stands behind), it is refused,
    /// saying so: a unit is wanted.</item>
    /// <item>Beside a multiplication or a division it is plain: <c>3 * width</c>, <c>length / 2</c>. Under sin, cos and tan
    /// it is an angle in degrees; under sqrt, asin, acos and atan, plain.</item>
    /// <item>An expression of bare numbers alone that comes to a plain number, typed for a length or an angle
    /// (<c>10 / 2</c>), is refused, saying which number wants a unit.</item>
    /// </list>
    /// </summary>
    public static Parsed Parse(Graph graph, NodeId? from, string text, Dimension? unit = null)
    {
        var tokens = Tokens(text, out var bad);
        if (bad is { } at)
        {
            return new Parsed(null, text[at] == ','
                ? "A comma separates what a function takes, as in min(2, 5); a decimal is written with a point: 2.5."
                : $"\"{text[at]}\" isn't part of an expression.", at);
        }

        var reader = new Reader(graph, from, tokens);
        try
        {
            var read = reader.Or();
            if (!reader.Done)
            {
                return new Parsed(null, reader.Next is { Kind: Kind.Symbol, Text: "," }
                    ? "A comma separates what a function takes, as in min(2, 5); a decimal is written with a point: 2.5."
                    : $"\"{reader.Next.Text}\" doesn't follow on: an operator (+ - * /, a comparison, and, or) or the end was expected.", reader.Next.At);
            }

            var units = new Units(graph, from);
            var argument = units.Resolve(read, unit ?? Dimension.None);
            // Bare numbers alone that come to a plain number, where a length or an angle is wanted: 10 / 2 is no length,
            // and guessing which number was meant to carry the unit would be a guess.
            if (unit is Dimension.Length or Dimension.Angle && argument is Call && Units.AllBare(read) &&
                units.Of(argument) is { Is: Told.Known, Dimension: Dimension.None })
            {
                var first = Units.FirstBare(read)!;
                var example = unit == Dimension.Length ? $"{first.Text}{graph.Settings.Length.Written}" : $"{first.Text}°";
                return new Parsed(null,
                    $"This comes to a plain number, and {Parameter.Describe(unit.Value)} is wanted: give a number its unit, as {example}.", first.At);
            }

            return new Parsed(argument);
        }
        catch (ExpressionException e)
        {
            return new Parsed(null, e.Message, e.At);
        }
    }

    /// <summary>
    /// What a maker types into one of the app's number fields (D8): as <see cref="Parse"/>, but a number on its own,
    /// with or without its unit, may have a decimal comma (<c>2,5</c>, <c>2,5 mm</c>). Anywhere else a comma separates
    /// (<c>min(2, 5)</c>), so a comma in a sum is refused, as is <c>1,234</c>, which could be either; the assistants'
    /// text never reads one (<c>(2,5, 0, 1)</c> must stay three numbers).
    /// </summary>
    public static Parsed ParseField(Graph graph, NodeId? from, string text, Dimension? unit = null)
    {
        if (!text.Contains(',', StringComparison.Ordinal))
        {
            return Parse(graph, from, text, unit);
        }

        var m = CommaNumber().Match(text);
        if (m.Success)
        {
            var (whole, fraction) = (m.Groups[2].Value, m.Groups[3].Value);
            // 1,234 is one point two three four with a decimal comma, and twelve hundred and thirty-four with a
            // thousands separator: refused, never chosen.
            if (fraction.Length == 3 && whole.TrimStart('0').Length is >= 1 and <= 3)
            {
                return new Parsed(null,
                    $"\"{m.Groups[1].Value}{whole},{fraction}\" could be {whole}.{fraction} (a decimal comma) or {whole}{fraction} (a thousands separator): write it with a point, or without the comma.",
                    m.Groups[2].Index);
            }

            return Parse(graph, from, text[..m.Groups[2].Index] + whole + "." + fraction + text[(m.Groups[3].Index + fraction.Length)..], unit);
        }

        // A comma between brackets is a function's, as min(2, 5); anywhere else it is neither.
        var comma = text.IndexOf(',', StringComparison.Ordinal);
        return text.LastIndexOf('(', comma) < 0
            ? new Parsed(null, "A decimal comma is read only in a number on its own (2,5 or 2,5 mm); in an expression, write the decimal with a point: 2.5.", comma)
            : Parse(graph, from, text, unit);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*([-+]?)(\d+),(\d+)\s*(?:mm|cm|m|in|ft|deg|degrees|°)?\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex CommaNumber();

    private sealed class ExpressionException(string message, int at) : Exception(message)
    {
        public int At { get; } = at;
    }

    private enum Kind { Number, Word, Symbol, End }

    private sealed record Token(Kind Kind, string Text, int At, double Number = 0, NumberUnit? Unit = null)
    {
        public bool HasUnit => Unit is not null;
    }

    // The units a number may be typed in, longest first where one starts another (mm before m, degrees before deg).
    private static readonly string[] UnitWords = ["mm", "cm", "m", "in", "ft", "degrees", "deg"];

    private static List<Token> Tokens(string text, out int? bad)
    {
        var tokens = new List<Token>();
        bad = null;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (char.IsDigit(c) || (c == '.' && i + 1 < text.Length && char.IsDigit(text[i + 1])))
            {
                var start = i;
                while (i < text.Length && (char.IsDigit(text[i]) || text[i] == '.'))
                {
                    i++;
                }

                if (i < text.Length && text[i] is 'e' or 'E' && i + 1 < text.Length && (char.IsDigit(text[i + 1]) || (text[i + 1] is '+' or '-' && i + 2 < text.Length && char.IsDigit(text[i + 2]))))
                {
                    i += 2;
                    while (i < text.Length && char.IsDigit(text[i]))
                    {
                        i++;
                    }
                }

                if (!double.TryParse(text[start..i], NumberStyles.Float, CultureInfo.InvariantCulture, out var x))
                {
                    bad = start;
                    return tokens;
                }

                // Its unit, if written: mm, cm, m, in, ft, ° or deg (a number followed by a name is never anything else).
                var j = i;
                while (j < text.Length && text[j] == ' ')
                {
                    j++;
                }

                NumberUnit? unit = null;
                if (j < text.Length && text[j] == '°')
                {
                    (unit, i) = (NumberUnit.Degree, j + 1);
                }
                else if (UnitWords.FirstOrDefault(w => text[j..].StartsWith(w, StringComparison.OrdinalIgnoreCase) &&
                                                       (j + w.Length == text.Length || !char.IsLetterOrDigit(text[j + w.Length]) && text[j + w.Length] != '_')) is { } word)
                {
                    (unit, i) = (word.Equals("degrees", StringComparison.OrdinalIgnoreCase) ? NumberUnit.Degree : NumberUnit.Typed(word), j + word.Length);
                }

                tokens.Add(new Token(Kind.Number, text[start..i], start, x, unit));
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_'))
                {
                    i++;
                }

                tokens.Add(new Token(Kind.Word, text[start..i], start));
                continue;
            }

            // Comparisons, typed or as Swarf shows them: < <= = == != >= > ≤ ≠ ≥.
            if ("<>=!≤≥≠".Contains(c, StringComparison.Ordinal))
            {
                var two = i + 1 < text.Length && text[i + 1] == '=' && c is '<' or '>' or '=' or '!';
                var symbol = (two ? text.Substring(i, 2) : c.ToString()) switch
                {
                    "<=" or "≤" => "<=", ">=" or "≥" => ">=", "!=" or "≠" => "!=", "==" or "=" => "=", var other => other,
                };
                if (symbol == "!")
                {
                    bad = i;
                    return tokens;
                }

                tokens.Add(new Token(Kind.Symbol, symbol, i));
                i += two ? 2 : 1;
                continue;
            }

            if ("+-−*×/÷().,[]@".Contains(c, StringComparison.Ordinal))
            {
                tokens.Add(new Token(Kind.Symbol, c switch { '−' => "-", '×' => "*", '÷' => "/", _ => c.ToString() }, i));
                i++;
                continue;
            }

            bad = i;
            return tokens;
        }

        tokens.Add(new Token(Kind.End, "", text.Length));
        return tokens;
    }

    private sealed class Reader(Graph graph, NodeId? from, List<Token> tokens)
    {
        private int _i;

        public Token Next => tokens[_i];

        public bool Done => Next.Kind == Kind.End;

        private bool Is(string symbol) => Next.Kind == Kind.Symbol && Next.Text == symbol;

        private Token Take() => tokens[_i++];

        private ExpressionException Fail(string message, Token? at = null) => new(message, (at ?? Next).At);

        private bool IsWord(string word) => Next.Kind == Kind.Word && Next.Text.Equals(word, StringComparison.OrdinalIgnoreCase) &&
                                            Near(Next.Text) is null;

        // The node a name means from here, if any; nothing is named where there's no node to see from.
        private NodeId? Near(string name) => from is { } here ? Scopes.Nearest(graph, here, name) : null;

        // or: and ("or" and)*
        public Argument Or()
        {
            var left = And();
            while (IsWord("or"))
            {
                Take();
                left = CallOf("math.or", ("a", left), ("b", And()));
            }

            return left;
        }

        // and: not ("and" not)*
        private Argument And()
        {
            var left = Not();
            while (IsWord("and"))
            {
                Take();
                left = CallOf("math.and", ("a", left), ("b", Not()));
            }

            return left;
        }

        // not: "not" not | comparison
        private Argument Not()
        {
            if (IsWord("not"))
            {
                Take();
                return CallOf("math.not", ("a", Not()));
            }

            return Comparison();
        }

        private static readonly Dictionary<string, string> Comparisons = new(StringComparer.Ordinal)
        {
            ["<"] = "math.less", ["<="] = "math.at-most", ["="] = "math.equal", ["!="] = "math.not-equal", [">="] = "math.at-least", [">"] = "math.greater",
        };

        // comparison: sum (comparator sum)?
        private Argument Comparison()
        {
            var left = Sum();
            if (Next.Kind == Kind.Symbol && Comparisons.TryGetValue(Next.Text, out var op))
            {
                Take();
                return CallOf(op, ("a", left), ("b", Sum()));
            }

            return left;
        }

        // sum: product (("+" | "-") product)*
        private Argument Sum()
        {
            var left = Product();
            while (Is("+") || Is("-"))
            {
                var op = Take().Text == "+" ? "math.add" : "math.subtract";
                left = CallOf(op, ("a", left), ("b", Product()));
            }

            return left;
        }

        // product: unary (("*" | "/") unary)*
        private Argument Product()
        {
            var left = Unary();
            while (Is("*") || Is("/"))
            {
                var op = Take().Text == "*" ? "math.multiply" : "math.divide";
                left = CallOf(op, ("a", left), ("b", Unary()));
            }

            return left;
        }

        private Argument Unary()
        {
            if (Is("-"))
            {
                var minus = Take();
                var inner = Unary();
                // A negative number stays a number; anything else is negated.
                return inner switch
                {
                    Literal { Value: NumberValue } l => l.Negated(),
                    Bare b => new Bare(-b.Number, minus.At, "-" + b.Text),
                    _ => CallOf("math.negate", ("a", inner)),
                };
            }

            if (Is("+"))
            {
                Take();
                return Unary();
            }

            return Primary();
        }

        private Argument Primary()
        {
            var token = Next;
            switch (token.Kind)
            {
                case Kind.Number:
                    Take();
                    return token.Unit is { } unit ? Literal.Number(token.Number, unit) : new Bare(token.Number, token.At, token.Text);
                case Kind.Symbol when token.Text == "(":
                {
                    Take();
                    var inner = Or();
                    Expect(")", "a closing bracket");
                    return inner;
                }

                case Kind.Symbol when token.Text == "@":
                    Take(); // an assistant's reference: the name follows
                    return Name();
                case Kind.Word:
                    return Word();
                case Kind.End:
                    throw Fail(_i == 0 ? "There's nothing to work out: give a number, a name, or a sum of them." : "The expression ends too soon: something must follow.");
                default:
                    throw Fail($"\"{token.Text}\" can't start a value: give a number, a name or a bracket.");
            }
        }

        private void Expect(string symbol, string what)
        {
            if (!Is(symbol))
            {
                throw Fail($"{char.ToUpperInvariant(what[0])}{what[1..]} was expected{(Done ? " at the end" : $" before \"{Next.Text}\"")}.");
            }

            Take();
        }

        // A function's call, pass, or a name.
        private Argument Word()
        {
            var word = Next;
            if (tokens[_i + 1] is { Kind: Kind.Symbol, Text: "(" } && Functions.TryGetValue(word.Text, out var function))
            {
                Take();
                Take();
                var arguments = new List<Argument>();
                if (!Is(")"))
                {
                    arguments.Add(Or());
                    while (Is(","))
                    {
                        Take();
                        arguments.Add(Or());
                    }
                }

                Expect(")", "a closing bracket");
                var wanted = Registry.Default.Find(function)!.Parameters.Count;
                if (arguments.Count != wanted)
                {
                    throw Fail($"{word.Text} takes {(wanted == 0 ? "nothing" : wanted == 1 ? "one number" : $"{wanted} numbers")}, not {arguments.Count}.", word);
                }

                return CallOf(function, [.. arguments.Select((a, k) => ((k == 0 ? "a" : "b"), a))]);
            }

            // Yes and no (true and false too), unless a node is called so.
            if (word.Text.ToLowerInvariant() is "yes" or "no" or "true" or "false" && Near(word.Text) is null)
            {
                Take();
                return new Literal(new BooleanValue(word.Text.ToLowerInvariant() is "yes" or "true"));
            }

            if (word.Text.Equals("pi", StringComparison.OrdinalIgnoreCase) && Near("pi") is null)
            {
                Take();
                return CallOf("math.pi");
            }

            if (word.Text.Equals("pass", StringComparison.OrdinalIgnoreCase) && Near("pass") is null)
            {
                Take();
                var loops = (from is { } here ? Tree.Loops(graph, here) : []);
                if (Is("("))
                {
                    Take();
                    var loop = Name();
                    Expect(")", "a closing bracket");
                    return loop is NodeReference r && loops.Any(l => l.Id == r.Node)
                        ? new LoopVariable(r.Node)
                        : throw Fail("pass(…) takes a loop this node is in.", word);
                }

                return loops.Count > 0 ? new LoopVariable(loops[0].Id) : throw Fail("pass is a loop's pass, and this node isn't in a loop.", word);
            }

            return Name();
        }

        // A name: parent and root first, then the longest run of words that names something it can see (names may have
        // spaces), then steps into it (.name, [n]).
        private Argument Name()
        {
            var start = Next;
            var words = new List<string>();
            while (Next.Kind == Kind.Word && Scopes.Reserved(Next.Text) && tokens[_i + 1] is { Kind: Kind.Symbol, Text: "." })
            {
                words.Add(Take().Text);
                Take();
            }

            if (from is not { } here)
            {
                // Read for no node (a function input's default, D9): it is worked out where nothing can be named.
                throw Fail($"{start.Text}: nothing can be named here, as this is worked out on its own; give numbers, as 3 mm.", start);
            }

            var (at, _, problem) = Scopes.Start(graph, here, words);
            if (problem is not null || at is not { } vantage)
            {
                throw Fail($"{problem}.", start);
            }

            var run = new List<Token>();
            for (var k = _i; tokens[k].Kind == Kind.Word; k++)
            {
                run.Add(tokens[k]);
            }

            if (run.Count == 0)
            {
                throw Fail("A name was expected.");
            }

            Argument? root = null;
            for (var n = run.Count; n >= 1 && root is null; n--)
            {
                var name = string.Join(' ', run.Take(n).Select(t => t.Text));
                if (Scopes.Nearest(graph, vantage, name) is { } id)
                {
                    root = new NodeReference(id);
                }
                else if (words.Count == 0 && (from is { } inside ? Tree.FunctionOf(graph, inside) : null)?.Inputs.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase)) is { } input)
                {
                    root = new Input(input.Name);
                }

                if (root is not null)
                {
                    _i += n;
                }
            }

            if (root is null)
            {
                throw Fail($"There's no node called {run[0].Text} that this node can see{(words.Count > 0 ? $" from {string.Join('.', words)}" : "")}.", run[0]);
            }

            var steps = new List<PathStep>();
            while (Is(".") || Is("["))
            {
                if (Take().Text == ".")
                {
                    var parts = new List<string>();
                    while (Next.Kind == Kind.Word)
                    {
                        parts.Add(Take().Text);
                    }

                    if (parts.Count == 0)
                    {
                        throw Fail("A name was expected after the dot.");
                    }

                    steps.Add(new NameStep(string.Join(' ', parts)));
                }
                else
                {
                    if (Next is not { Kind: Kind.Number, HasUnit: false } index || index.Number < 0 || index.Number != Math.Floor(index.Number))
                    {
                        throw Fail("An item's place goes in brackets, a whole number from 0: holes[2].");
                    }

                    Take();
                    Expect("]", "a closing bracket");
                    steps.Add(new IndexStep((int)index.Number));
                }
            }

            return steps.Count == 0 ? root : new PathReference(root, steps.ToSchematiqList());
        }
    }

    private static Call CallOf(string operation, params (string Name, Argument Argument)[] arguments) =>
        new(operation, Registry.Default.Find(operation)?.Version ?? 1, Node.Args(arguments));

    // ----- Units

    /// <summary>A number typed without a unit, while it's being read: never stored (<see cref="Units.Resolve"/> gives it one,
    /// or refuses it).</summary>
    private sealed record Bare(double Number, int At, string Text) : Argument;

    private enum Told { Known, Bare, Unknown }

    /// <summary>What an argument measures, as far as the graph tells: a known kind; bare numbers alone; or unknown, with
    /// what can't be told (written as the maker would read it).</summary>
    private readonly record struct Measure(Told Is, Dimension Dimension = Dimension.None, string? What = null)
    {
        public static Measure Known(Dimension d) => new(Told.Known, d);

        public static Measure Bare { get; } = new(Told.Bare);
    }

    // The operations whose operands are of one kind, so a bare number takes the other's (D8): sums, comparisons, min, max.
    private static readonly HashSet<string> Siblings = new(StringComparer.Ordinal)
    {
        "math.add", "math.subtract", "math.min", "math.max", "math.atan2",
        "math.less", "math.at-most", "math.equal", "math.not-equal", "math.at-least", "math.greater",
    };

    /// <summary>
    /// Gives each bare number in an expression just read its unit, by the rule in <see cref="Parse"/>, or refuses it. What
    /// a name measures is told from the graph as it stands, never from a result, so the same text reads the same way in
    /// the app and the tools, and before the graph has run.
    /// </summary>
    private sealed class Units(Graph graph, NodeId? from)
    {
        /// <summary>The argument with every bare number given a unit; <paramref name="context"/> is what a bare number with
        /// nothing beside it to go by is (the field's kind, or what an operator around it wants).</summary>
        public Argument Resolve(Argument argument, Dimension? context)
        {
            switch (argument)
            {
                case Bare b:
                    return context switch
                    {
                        Dimension.Length => Literal.Number(b.Number, graph.Settings.Length),
                        Dimension.Angle => Literal.Number(b.Number, NumberUnit.Degree),
                        Dimension.None => Literal.Number(b.Number, null),
                        _ => throw new ExpressionException(OfWhat(b, null), b.At),
                    };
                case Call c when Siblings.Contains(c.Operation) && c.Arguments.TryGetValue("a", out var a) && c.Arguments.TryGetValue("b", out var b2):
                {
                    var (ma, mb) = (Of(a), Of(b2));
                    // Each side goes by the other where it can't go by itself; two sides of bare numbers alone go by what
                    // is around them (atan2 and comparisons of bare numbers are plain).
                    var outer = c.Operation is "math.add" or "math.subtract" or "math.min" or "math.max" ? context : Dimension.None;
                    Dimension? Beside(Measure self, Measure other) =>
                        self.Is == Told.Known ? self.Dimension
                        : other.Is == Told.Known ? other.Dimension
                        : self.Is == Told.Bare && other.Is == Told.Bare ? outer
                        : null;
                    var ra = Resolve(a, Beside(ma, mb), mb, b2);
                    var rb = Resolve(b2, Beside(mb, ma), ma, a);
                    return c with { Arguments = c.Arguments.SetItem("a", ra).SetItem("b", rb) };
                }

                case Call c:
                {
                    // Beside × and ÷ a bare number is plain; a trigonometric function's is an angle; the functions that
                    // keep a unit pass on what is around them.
                    Dimension? inner = c.Operation switch
                    {
                        "math.multiply" or "math.divide" or "math.sqrt" or "math.asin" or "math.acos" or "math.atan" => Dimension.None,
                        "math.sin" or "math.cos" or "math.tan" => Dimension.Angle,
                        "math.negate" or "math.abs" or "math.round" or "math.floor" or "math.ceil" => context,
                        _ => Dimension.None,
                    };
                    var arguments = c.Arguments;
                    foreach (var (name, given) in c.Arguments)
                    {
                        arguments = arguments.SetItem(name, Resolve(given, inner));
                    }

                    return c with { Arguments = arguments };
                }

                default:
                    return argument;
            }
        }

        // A side of a sum or a comparison: refused if it is a bare number beside something whose kind can't be told.
        private Argument Resolve(Argument side, Dimension? context, Measure other, Argument otherSide) =>
            context is null && side is Bare b ? throw new ExpressionException(OfWhat(b, other.What ?? Write(graph, from, otherSide)), b.At)
            : Resolve(side, context);

        private static string OfWhat(Bare b, string? beside) =>
            $"{b.Text} of what? Swarf can't tell from the graph whether {beside ?? "what it's beside"} is a length, an angle or a plain number, " +
            $"so it won't guess: write {b.Text} mm, {b.Text} in or {b.Text}°.";

        /// <summary>What an argument measures, told from the graph as it stands.</summary>
        public Measure Of(Argument argument) => Of(argument, []);

        private Measure Of(Argument argument, HashSet<NodeId> seen)
        {
            switch (argument)
            {
                case Bare:
                    return Measure.Bare;
                case Literal { Value: NumberValue n }:
                    return Measure.Known(n.Dimension);
                case LoopVariable:
                    return Measure.Known(Dimension.None);
                case Input input:
                    return (from is { } inside ? Tree.FunctionOf(graph, inside) : null)?.Inputs.FirstOrDefault(i => i.Name == input.Name) is { Kind: ValueKind.Number } i
                        ? Measure.Known(i.Dimension ?? Dimension.None)
                        : Unknown(argument);
                case NodeReference r:
                    return OfNode(r.Node, argument, seen);
                case PathReference { Root: NodeReference root } p:
                    return OfPath(root.Node, [.. p.Steps], argument, seen);
                case Call c:
                {
                    Measure A(string name) => c.Arguments.TryGetValue(name, out var x) ? Of(x, seen) : Unknown(argument);
                    switch (c.Operation)
                    {
                        case "math.add" or "math.subtract" or "math.min" or "math.max":
                        {
                            var (a, b) = (A("a"), A("b"));
                            return a.Is == Told.Known ? a : b.Is == Told.Known ? b : a.Is == Told.Bare && b.Is == Told.Bare ? Measure.Bare : a.Is == Told.Unknown ? a : b;
                        }

                        case "math.multiply" or "math.divide":
                        {
                            var (a, b) = (A("a"), A("b"));
                            if (a.Is == Told.Unknown || b.Is == Told.Unknown)
                            {
                                return a.Is == Told.Unknown ? a : b;
                            }

                            // Bare numbers beside × and ÷ are plain; what a product measures follows from its operands'.
                            var (x, y) = (a.Is == Told.Bare ? Dimension.None : a.Dimension, b.Is == Told.Bare ? Dimension.None : b.Dimension);
                            Dimension? made = (c.Operation, x, y) switch
                            {
                                (_, var d, Dimension.None) => d,
                                ("math.multiply", Dimension.None, var d) => d,
                                ("math.divide", var d, var e) when d == e => Dimension.None,
                                _ => null,
                            };
                            return made is { } m ? Measure.Known(m) : Unknown(argument);
                        }

                        case "math.negate" or "math.abs" or "math.round" or "math.floor" or "math.ceil":
                            return A("a");
                        case "math.sqrt" or "math.sin" or "math.cos" or "math.tan" or "math.pi":
                            return Measure.Known(Dimension.None);
                        case "math.asin" or "math.acos" or "math.atan" or "math.atan2":
                            return Measure.Known(Dimension.Angle);
                        default:
                            return Unknown(argument);
                    }
                }

                default:
                    return Unknown(argument);
            }
        }

        private Measure Unknown(Argument argument) => new(Told.Unknown, What: Write(graph, from, argument));

        // A node's kind: a Number's own value, a sketch's dimension, a count; anything else can't be told before it runs.
        private Measure OfNode(NodeId id, Argument argument, HashSet<NodeId> seen)
        {
            if (graph.Find(id)?.Node is not { } node || !seen.Add(id))
            {
                return Unknown(argument);
            }

            if (node.Operation == "value.number")
            {
                return node.Arguments.TryGetValue("value", out var value) ? Of(value, seen) : Measure.Known(Dimension.Length); // its default, 10 mm
            }

            if (node.Operation == "list.count")
            {
                return Measure.Known(Dimension.None);
            }

            return Core.Sketching.SketchNodes.KindOf(node.Operation) is { } kind && node.Operation.StartsWith(Core.Sketching.SketchNodes.DimensionPrefix, StringComparison.Ordinal)
                ? Measure.Known(kind is "angle" or "arc-angle" ? Dimension.Angle : Dimension.Length)
                : Unknown(argument);
        }

        // A path's kind: into a group by its named nodes, into a sketch by its named geometry and dimensions.
        private Measure OfPath(NodeId root, List<PathStep> steps, Argument argument, HashSet<NodeId> seen)
        {
            var node = graph.Find(root)?.Node;
            for (var k = 0; k < steps.Count && node is not null; k++)
            {
                if (steps[k] is not NameStep name)
                {
                    return Unknown(argument); // an item of a list: no node stands behind it
                }

                var inner = node.Blocks.SelectMany(b => b.Nodes).FirstOrDefault(n => n.Name == name.Name);
                if (inner is null)
                {
                    return Unknown(argument);
                }

                if (k == steps.Count - 1)
                {
                    return OfNode(inner.Id, argument, seen);
                }

                // A sketch's geometry: its length and radius are lengths, an arc's angle an angle.
                if (node.Operation == Flow.Sketch && k == steps.Count - 2 && steps[k + 1] is NameStep part &&
                    inner.Operation.StartsWith(Core.Sketching.SketchNodes.GeometryPrefix, StringComparison.Ordinal))
                {
                    return part.Name switch
                    {
                        "length" or "radius" => Measure.Known(Dimension.Length),
                        "angle" => Measure.Known(Dimension.Angle),
                        _ => Unknown(argument),
                    };
                }

                node = inner;
            }

            return Unknown(argument);
        }

        /// <summary>Whether an expression just read holds no unit and no name: bare numbers and operators alone.</summary>
        public static bool AllBare(Argument argument) => argument switch
        {
            Bare => true,
            Call c => c.Arguments.Values.All(AllBare),
            _ => false,
        };

        public static Bare? FirstBare(Argument argument) => argument switch
        {
            Bare b => b,
            Call c => c.Arguments.Values.Select(FirstBare).Where(b => b is not null).OrderBy(b => b!.At).FirstOrDefault(),
            _ => null,
        };
    }

    // ----- What it comes to

    /// <summary>
    /// What an argument comes to now, from the results worked out so far: for the inspector to show beside the box. Null
    /// if something it uses isn't worked out yet, or it uses a function's input or a loop's pass (known only as it runs).
    /// </summary>
    public static Value? Value(AppState s, Argument argument)
    {
        switch (argument)
        {
            case Literal l:
                return l.Value;
            case NodeReference r:
                return s.ResultOf(r.Node);
            case PathReference { Root: NodeReference root } p:
            {
                var value = s.ResultOf(root.Node);
                foreach (var step in p.Steps)
                {
                    value = (step, value) switch
                    {
                        (NameStep name, GroupValue o) => o.Named.GetValueOrDefault(name.Name),
                        (NameStep name, SketchValue k) => k.Parts.GetValueOrDefault(name.Name),
                        (IndexStep index, ListValue l) when index.Position >= 0 && index.Position < l.Items.Count => l.Items[index.Position],
                        _ => null,
                    };
                }

                return value;
            }

            case Call c when Is(c) && Registry.Default.Find(c.Operation) is { } op:
            {
                var values = new Dictionary<string, Value>(StringComparer.Ordinal);
                foreach (var p in op.Parameters)
                {
                    var given = c.Arguments.TryGetValue(p.Name, out var a) ? Value(s, a) : p.Default;
                    if (given is null)
                    {
                        return null;
                    }

                    if (given is ErrorValue)
                    {
                        return given;
                    }

                    values[p.Name] = given;
                }

                return op.Evaluate(new Inputs(values));
            }

            default:
                return null;
        }
    }

    // ----- Writing

    /// <summary>An argument as an expression's text, from the node it's for: numbers with their units, names as
    /// references are written, operators as Swarf shows them, brackets only where they're needed.</summary>
    public static string Write(Graph graph, NodeId? from, Argument argument) => Write(graph, from, argument, 0);

    /// <summary>A number as typed, with its unit, and a point for its decimals: <c>2 in</c>, <c>0.5</c>, <c>30°</c>.</summary>
    public static string Number(Literal literal) =>
        literal.Written is var (x, unit) ? unit is null ? NumberValue.Format(x) : unit.Show(x) : "";

    private static string Write(Graph graph, NodeId? from, Argument argument, int outer)
    {
        switch (argument)
        {
            case Literal { Value: NumberValue } l:
                var number = Number(l);
                return l.Written.Number < 0 && outer > 0 ? $"({number})" : number;
            case Bare b:
                return b.Text;
            case Literal { Value: BooleanValue b }:
                return b.Boolean ? "yes" : "no";
            case Literal l:
                return l.Value.Summary;
            case NodeReference r:
                return (from is { } at ? Scopes.Write(graph, at, r.Node) : null) ?? graph.Find(r.Node)?.Node.Name ?? Tree.Label(graph, r.Node);
            case PathReference p:
                return Write(graph, from, p.Root, 7) + string.Concat(p.Steps.Select(s => s.ToString()));
            case Input i:
                return i.Name;
            case LoopVariable v:
                return from is { } here && Tree.Loops(graph, here).FirstOrDefault()?.Id == v.Loop
                    ? "pass"
                    : $"pass({graph.Find(v.Loop)?.Node.Name ?? Tree.Label(graph, v.Loop)})";
            case Call c when Operators.TryGetValue(c.Operation, out var op):
            {
                var a = Write(graph, from, c.Arguments.GetValueOrDefault("a") ?? new Literal(new NumberValue(0, Dimension.None)), op.Precedence);
                // The right side binds tighter, so a − (b − c) keeps its brackets.
                var b = Write(graph, from, c.Arguments.GetValueOrDefault("b") ?? new Literal(new NumberValue(0, Dimension.None)), op.Precedence + 1);
                var text = $"{a} {op.Symbol} {b}";
                return op.Precedence < outer ? $"({text})" : text;
            }

            case Call { Operation: "math.negate" } c:
                return $"−{Write(graph, from, c.Arguments["a"], 7)}";
            case Call { Operation: "math.not" } c:
                // What not applies to is bracketed unless it's one value, so "not (count = 5)" can't be read as (not count) = 5.
                return 3 < outer ? $"(not {Write(graph, from, c.Arguments["a"], 5)})" : $"not {Write(graph, from, c.Arguments["a"], 5)}";
            case Call { Operation: "math.pi" }:
                return "pi";
            case Call { Operation: "value.vector" } c:
                // A vector written in (D9): its three numbers, each as typed, as the tools' text writes one.
                return $"({string.Join(", ", new[] { "x", "y", "z" }.Select(k => c.Arguments.TryGetValue(k, out var a) ? Write(graph, from, a, 0) : "0 mm"))})";
            case Call c when Functions.FirstOrDefault(f => f.Value == c.Operation).Key is { } name:
            {
                var parts = new[] { "a", "b" }.Where(c.Arguments.ContainsKey).Select(k => Write(graph, from, c.Arguments[k], 0));
                return $"{name}({string.Join(", ", parts)})";
            }

            default:
                return "?";
        }
    }
}
