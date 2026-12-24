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
    /// <c>width + 0.5 in</c>. The kind is told from a literal's unit, the kind a Number node says, a sketch's dimension, a
    /// function input's declared unit, a loop's pass (plain), followed through names, paths and the operators.</item>
    /// <item>Beside something whose kind can't be told (a call's result, an item no node stands behind), it is refused,
    /// saying so: a unit is wanted.</item>
    /// <item>Beside a multiplication or a division it is plain: <c>3 * width</c>, <c>length / 2</c>. Under sin, cos and tan
    /// it is an angle in degrees; under sqrt, asin, acos and atan, plain.</item>
    /// <item>Bare numbers alone, worked out, where a length or an angle is wanted (<c>10 / 2</c>, <c>2 * pi</c>), come to
    /// one of it: the unit goes on the first factor or dividend (<c>10 in ÷ 2</c>), or as <c>× 1 in</c> where none can carry
    /// it (<c>round(10 ÷ 3) × 1 in</c>); so <c>width + 2 * 3</c> is <c>width + 2 in × 3</c>.</item>
    /// <item>What can only fail when worked out is refused as it is typed, with what to write: kinds that can't go
    /// together (a length plus a plain number, a length times a length, a number over a length: <c>1/2 in</c>), a result
    /// of another kind than the field takes (<c>30°</c> for a length), a length rounded. Where the tools read a document
    /// not in millimetres, <paramref name="bareLengths"/> is false and a bare length is refused, saying to write its unit.</item>
    /// </list>
    /// </summary>
    public static Parsed Parse(Graph graph, NodeId? from, string text, Dimension? unit = null, bool bareLengths = true)
    {
        var tokens = Tokens(text, out var bad);
        if (bad is { } at)
        {
            var before = text[..at].TrimEnd();
            var digits = before.Reverse().TakeWhile(ch => char.IsDigit(ch) || ch == '.').Count();
            var number = digits > 0 ? before[^digits..] : null;
            return new Parsed(null, text[at] switch
            {
                ',' => "A comma separates what a function takes, as in min(2, 5); a decimal is written with a point: 2.5.",
                // Feet and inches as marks: said as the words to write, which can't be taken for a quote.
                '\'' when number is not null => $"Write {number} ft for feet: \"'\" isn't read as a unit.",
                '"' when number is not null => $"Write {number} in for inches: '\"' isn't read as a unit.",
                _ => $"\"{text[at]}\" isn't part of an expression.",
            }, at);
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

            var units = new Units(graph, from, bareLengths);
            var argument = units.Resolve(read, unit ?? Dimension.None);
            // What can only fail when worked out is refused as it's typed (owner's ruling on #158): a mix of kinds that
            // can't go together, or a result of another kind than the field takes, a length typed as 30°.
            var measure = units.Of(argument);
            if (measure.Is == Told.Wrong)
            {
                return new Parsed(null, measure.What, 0);
            }

            if (unit is { } wanted && measure is { Is: Told.Known } known && known.Dimension != wanted)
            {
                return new Parsed(null, $"{Write(graph, from, argument)} is {Parameter.Describe(known.Dimension)}, and {Parameter.Describe(wanted)} is wanted here.", 0);
            }

            return new Parsed(argument);
        }
        catch (ExpressionException e)
        {
            return new Parsed(null, e.Message, e.At);
        }
    }

    /// <summary>
    /// What an expression's text measures, told from the graph as it stands and without giving any bare number a unit:
    /// a length, an angle or a plain number; null if it can't be told, or is bare numbers alone (which say nothing).
    /// </summary>
    public static Dimension? KindOf(Graph graph, NodeId? from, string text)
    {
        var tokens = Tokens(text, out var bad);
        if (bad is not null)
        {
            return null;
        }

        try
        {
            var reader = new Reader(graph, from, tokens);
            var read = reader.Or();
            return reader.Done && new Units(graph, from, true).Of(read) is { Is: Told.Known } known ? known.Dimension : null;
        }
        catch (ExpressionException)
        {
            return null;
        }
    }

    /// <summary>
    /// What a maker types into one of the app's number fields (D8): as <see cref="Parse"/>, but a number on its own,
    /// with or without its unit, may have a decimal comma (<c>2,5</c>, <c>2,5 mm</c>). Anywhere else a comma separates
    /// (<c>min(2, 5)</c>), so a comma in a sum is refused, as is <c>1,234</c>, which could be either; the assistants'
    /// text never reads one (<c>(2,5, 0, 1)</c> must stay three numbers).
    /// </summary>
    public static Parsed ParseField(Graph graph, NodeId? from, string text, Dimension? unit = null, bool bareLengths = true)
    {
        if (!text.Contains(',', StringComparison.Ordinal))
        {
            return Parse(graph, from, text, unit, bareLengths);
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

            return Parse(graph, from, text[..m.Groups[2].Index] + whole + "." + fraction + text[(m.Groups[3].Index + fraction.Length)..], unit, bareLengths);
        }

        // A comma between brackets is a function's, as min(2, 5); anywhere else it is neither.
        var comma = text.IndexOf(',', StringComparison.Ordinal);
        return text.LastIndexOf('(', comma) < 0
            ? new Parsed(null, "A decimal comma is read only in a number on its own (2,5 or 2,5 mm); in an expression, write the decimal with a point: 2.5.", comma)
            : Parse(graph, from, text, unit, bareLengths);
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

    private enum Told { Known, Bare, Unknown, Wrong }

    /// <summary>
    /// What an argument measures, as far as the graph tells: a known kind; bare (bare numbers and constants alone, whose
    /// unit is what is around them); unknown, with what can't be told (written as the maker would read it); or wrong, a
    /// mix that can only fail when worked out, with what to write instead.
    /// </summary>
    private readonly record struct Measure(Told Is, Dimension Dimension = Dimension.None, string? What = null)
    {
        public static Measure Known(Dimension d) => new(Told.Known, d);

        public static Measure Bare { get; } = new(Told.Bare);

        public static Measure Wrong(string why) => new(Told.Wrong, What: why);
    }

    // The operations whose operands are of one kind, so a bare number takes the other's (D8): sums, comparisons, min, max.
    private static readonly HashSet<string> Siblings = new(StringComparer.Ordinal)
    {
        "math.add", "math.subtract", "math.min", "math.max", "math.atan2",
        "math.less", "math.at-most", "math.equal", "math.not-equal", "math.at-least", "math.greater",
    };

    private static readonly HashSet<string> Comparing = new(StringComparer.Ordinal)
    {
        "math.less", "math.at-most", "math.equal", "math.not-equal", "math.at-least", "math.greater",
    };

    /// <summary>
    /// Gives each bare number in an expression just read its unit, by the rule in <see cref="Parse"/>, or refuses it. What
    /// a name measures is told from the graph as it stands, never from a result, so the same text reads the same way in
    /// the app and the tools, and before the graph has run.
    /// </summary>
    private sealed class Units(Graph graph, NodeId? from, bool bareLengths)
    {
        /// <summary>The argument with every bare number given a unit; <paramref name="context"/> is what a bare number with
        /// nothing beside it to go by is (the field's kind, or what an operator around it wants; null where it can't be
        /// told).</summary>
        public Argument Resolve(Argument argument, Dimension? context)
        {
            switch (argument)
            {
                case Bare b:
                    return Literal.Number(b.Number, UnitFor(context, b));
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
                        : self.Is == Told.Bare ? null
                        : Dimension.None;
                    var ra = Side(a, Beside(ma, mb), mb, b2);
                    var rb = Side(b2, Beside(mb, ma), ma, a);
                    return c with { Arguments = c.Arguments.SetItem("a", ra).SetItem("b", rb) };
                }

                case Call c when Of(c).Is == Told.Bare && context is null && FirstBare(c) is { } first:
                    throw new ExpressionException(OfWhat(first, null), first.At);
                case Call c when Of(c).Is == Told.Bare && context is Dimension.Length or Dimension.Angle:
                {
                    // Bare numbers alone, worked out, where a length or an angle is wanted (owner's ruling on #158): one
                    // sensible reading, the result in the document's unit, stored with that unit on the first factor or
                    // dividend (10 in ÷ 2), or where there's none to carry it (round(10 ÷ 3), pi), as × 1 in.
                    var given = false;
                    var carried = Carry(c, context.Value, ref given);
                    return given ? carried : CallOf("math.multiply", ("a", carried), ("b", Literal.Number(1, UnitFor(context, null))));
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

        // The unit a bare number is given where it's of a kind: a length's the document's, unless the tools are reading a
        // document in another unit than millimetres (owner's ruling on #158), where it must be written.
        private NumberUnit? UnitFor(Dimension? context, Bare? b) => context switch
        {
            Dimension.Length when !bareLengths => throw new ExpressionException(
                $"This document is in {graph.Settings.Length.Name}, so a length needs its unit: write {b?.Text ?? "1"} mm or {b?.Text ?? "1"} in, whichever you mean.", b?.At ?? 0),
            Dimension.Length => graph.Settings.Length,
            Dimension.Angle => NumberUnit.Degree,
            Dimension.None => null,
            _ => b is not null ? throw new ExpressionException(OfWhat(b, null), b.At) : null,
        };

        // Bare numbers alone where a length or an angle is wanted: the unit goes on the first number that can carry it,
        // along the factors and dividends; everything else stays plain.
        private Argument Carry(Argument argument, Dimension context, ref bool given)
        {
            switch (argument)
            {
                case Bare b when !given:
                    given = true;
                    return Literal.Number(b.Number, UnitFor(context, b));
                case Call { Operation: "math.multiply" or "math.divide" } c when c.Arguments.TryGetValue("a", out var a) && c.Arguments.TryGetValue("b", out var b2):
                {
                    var ra = Carry(a, context, ref given);
                    var rb = !given && c.Operation == "math.multiply" ? Carry(b2, context, ref given) : Resolve(b2, Dimension.None);
                    return c with { Arguments = c.Arguments.SetItem("a", ra).SetItem("b", rb) };
                }

                case Call { Operation: "math.negate" or "math.abs" } c when !given && c.Arguments.TryGetValue("a", out var inner):
                    // Minus and abs keep the unit of what they hold: abs(-2 in).
                    return c with { Arguments = c.Arguments.SetItem("a", Carry(inner, context, ref given)) };
                case Call { Operation: "math.add" or "math.subtract" or "math.min" or "math.max" } c when !given:
                {
                    // A sum of bare numbers takes the unit throughout, as a sum does.
                    given = true;
                    return Resolve(c, context);
                }

                default:
                    return Resolve(argument, Dimension.None);
            }
        }

        // A side of a sum or a comparison: refused if it is a bare number beside something whose kind can't be told.
        private Argument Side(Argument side, Dimension? context, Measure other, Argument otherSide) =>
            context is null && side is Bare b ? throw new ExpressionException(OfWhat(b, other.What ?? Write(graph, from, otherSide)), b.At)
            : Resolve(side, context);

        private static string OfWhat(Bare b, string? beside) =>
            $"{b.Text} of what? Swarf can't tell from the graph whether {beside ?? "what it's beside"} is a length, an angle or a plain number, " +
            $"so it won't guess: write {b.Text} mm, {b.Text} in or {b.Text}°.";

        /// <summary>What an argument measures, told from the graph as it stands.</summary>
        public Measure Of(Argument argument) => Of(argument, []);

        private string W(Argument argument) => argument is Bare b ? b.Text : Write(graph, from, argument);

        private static string Kind(Dimension d) => Parameter.Describe(d);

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
                    return (from is { } inside ? Tree.FunctionOf(graph, inside) : null)?.Inputs.FirstOrDefault(i => i.Name == input.Name) is { Kind: ValueKind.Number, Dimension: { } d }
                        ? Measure.Known(d)
                        : Unknown(argument);
                case NodeReference r:
                    return OfNode(r.Node, argument, seen);
                case PathReference { Root: NodeReference root } p:
                    return OfPath(root.Node, [.. p.Steps], argument, seen);
                case Call c:
                    return OfCall(c, seen);
                default:
                    return Unknown(argument);
            }
        }

        private Measure OfCall(Call c, HashSet<NodeId> seen)
        {
            var a = c.Arguments.GetValueOrDefault("a");
            var b = c.Arguments.GetValueOrDefault("b");
            var (ma, mb) = (a is null ? Measure.Bare : Of(a, seen), b is null ? Measure.Bare : Of(b, seen));
            if (ma.Is == Told.Wrong)
            {
                return ma;
            }

            if (mb.Is == Told.Wrong)
            {
                return mb;
            }

            var symbol = Operators.TryGetValue(c.Operation, out var o) ? o.Symbol : null;
            switch (c.Operation)
            {
                case var op when op is "math.add" or "math.subtract" or "math.min" or "math.max" or "math.atan2" || Comparing.Contains(op):
                {
                    // Two of one kind: a length and a plain number can only fail, so they're refused as they're typed.
                    if (ma.Is == Told.Known && mb.Is == Told.Known && ma.Dimension != mb.Dimension)
                    {
                        var what = symbol is null ? $"{c.Operation[5..]}({W(a!)}, {W(b!)})" : $"{W(a!)} {symbol} {W(b!)}";
                        return Measure.Wrong($"{what} mixes {Kind(ma.Dimension)} and {Kind(mb.Dimension)}, which can't go together: give them one kind.");
                    }

                    if (Comparing.Contains(c.Operation))
                    {
                        return new Measure(Told.Unknown, What: "a yes or no");
                    }

                    if (c.Operation == "math.atan2")
                    {
                        return Measure.Known(Dimension.Angle);
                    }

                    return ma.Is == Told.Known ? ma : mb.Is == Told.Known ? mb : ma.Is == Told.Bare && mb.Is == Told.Bare ? Measure.Bare : ma.Is == Told.Unknown ? ma : mb;
                }

                case "math.multiply" or "math.divide":
                {
                    if (ma.Is == Told.Unknown || mb.Is == Told.Unknown)
                    {
                        return ma.Is == Told.Unknown ? ma : mb;
                    }

                    if (ma.Is == Told.Bare && mb.Is == Told.Bare)
                    {
                        return Measure.Bare;
                    }

                    // Bare numbers beside × and ÷ are plain; what a product measures follows from its operands'.
                    var (x, y) = (ma.Is == Told.Bare ? Dimension.None : ma.Dimension, mb.Is == Told.Bare ? Dimension.None : mb.Dimension);
                    Dimension? made = (c.Operation, x, y) switch
                    {
                        (_, var d, Dimension.None) => d,
                        ("math.multiply", Dimension.None, var d) => d,
                        ("math.divide", var d, var e) when d == e => Dimension.None,
                        _ => null,
                    };
                    if (made is { } m)
                    {
                        return Measure.Known(m);
                    }

                    var written = $"{W(a!)} {symbol} {W(b!)}";
                    return (c.Operation, x, y) switch
                    {
                        ("math.multiply", Dimension.Length, Dimension.Length) => Measure.Wrong($"{written} is an area, and Swarf has no areas: one of them should be a plain number."),
                        ("math.divide", Dimension.None, var d) when b is Literal { Value: NumberValue } l && l.Written is (var n, { } unit) =>
                            Measure.Wrong($"{written} is a number divided by {Kind(d)}, which is no {(d == Dimension.Angle ? "angle" : "length")}: write {W(a!)}{unit.Written} / {NumberValue.Format(n)}" +
                                          (a is Bare or Literal { Value: NumberValue } && double.TryParse(W(a!), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var top)
                                              ? $", or {unit.Show(top / n)}." : ".")),
                        _ => Measure.Wrong($"{written} gives neither a length, an angle nor a plain number: {Kind(x)} {(c.Operation == "math.multiply" ? "times" : "over")} {Kind(y)}."),
                    };
                }

                case "math.negate" or "math.abs":
                    return ma;
                case "math.round" or "math.floor" or "math.ceil":
                    return ma is { Is: Told.Known, Dimension: Dimension.Length } ? Measure.Wrong(InWords.Plain(BuiltIn.RoundingALength(c.Operation[5..]))) : ma;
                case "math.sqrt" or "math.asin" or "math.acos" or "math.atan" or "math.sin" or "math.cos" or "math.tan":
                {
                    var takes = c.Operation is "math.sin" or "math.cos" or "math.tan" ? Dimension.Angle : Dimension.None;
                    if (ma is { Is: Told.Known } && ma.Dimension != takes)
                    {
                        return Measure.Wrong($"{c.Operation[5..]} takes {Kind(takes)}, and {W(a!)} is {Kind(ma.Dimension)}.");
                    }

                    // Of bare numbers alone, sqrt and the trigonometry are bare too, to be given a unit as a whole.
                    return c.Operation is "math.asin" or "math.acos" or "math.atan" ? Measure.Known(Dimension.Angle)
                        : ma.Is == Told.Bare ? Measure.Bare : Measure.Known(Dimension.None);
                }

                case "math.pi":
                    return Measure.Bare;
                case "math.and" or "math.or" or "math.not":
                    return new Measure(Told.Unknown, What: "a yes or no");
                default:
                    return Unknown(c);
            }
        }

        private static Bare? FirstBare(Argument argument) => argument switch
        {
            Bare b => b,
            Call c => c.Arguments.Values.Select(FirstBare).Where(b => b is not null).OrderBy(b => b!.At).FirstOrDefault(),
            _ => null,
        };

        private Measure Unknown(Argument argument) => new(Told.Unknown, What: Write(graph, from, argument));

        // A node's kind: a Number's own kind, which it says (owner's ruling on #158), a sketch's dimension, a count;
        // anything else can't be told before it runs.
        private Measure OfNode(NodeId id, Argument argument, HashSet<NodeId> seen)
        {
            // No recursion: a Number says its own kind, so the same name used twice is told twice.
            if (graph.Find(id)?.Node is not { } node)
            {
                return Unknown(argument);
            }

            if (node.Operation == "value.number")
            {
                return Measure.Known(BuiltIn.KindOfNumber((node.Arguments.GetValueOrDefault("kind") as Literal)?.Value is ChoiceValue k ? k.Choice : null));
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

                var inner = node.Operation == Flow.Assembly ? AssemblyShapes.Step(node, name.Name).Node : node.Blocks.SelectMany(b => b.Nodes).FirstOrDefault(n => n.Name == name.Name);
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
                    // A part that places an assembly is stepped into as that is, as the evaluator walks it (C36).
                    value = (step, value is PlacedValue { Inner: { } inner } ? inner : value) switch
                    {
                        (NameStep name, GroupValue o) => o.Named.GetValueOrDefault(name.Name),
                        (NameStep name, AssemblyValue a) => AssemblyShapes.Step(s.Graph, a, name.Name) is var one and not ErrorValue ? one : null,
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
        literal.Written is var (x, unit) ? Exact(x) + (unit?.Written ?? "") : "";

    /// <summary>A number as typed, every figure kept (the shortest text that reads back to the same number), with a point:
    /// a box shows 0.015625 in, never 0.0156, so committing it unchanged changes nothing.</summary>
    public static string Exact(double x) => (x + 0.0).ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// A list written in brackets, <c>(min(1 mm, 2 mm), 0, 5 mm)</c>, as its items' texts: split at the commas the
    /// expression reader finds between items, not those inside a function's brackets. Null if it isn't in brackets, or
    /// can't be read as a list.
    /// </summary>
    public static IReadOnlyList<string>? Items(string text)
    {
        var t = text.Trim();
        if (t.Length < 2 || t[0] != '(' || t[^1] != ')')
        {
            return null;
        }

        var inside = t[1..^1];
        var tokens = Tokens(inside, out var bad);
        if (bad is not null)
        {
            return null;
        }

        var (items, depth, start) = (new List<string>(), 0, 0);
        foreach (var token in tokens.Where(k => k.Kind == Kind.Symbol))
        {
            switch (token.Text)
            {
                case "(" or "[":
                    depth++;
                    break;
                case ")" or "]":
                    depth--;
                    break;
                case "," when depth == 0:
                    items.Add(inside[start..token.At].Trim());
                    start = token.At + 1;
                    break;
            }
        }

        items.Add(inside[start..].Trim());
        return depth == 0 ? items : null;
    }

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
            case SketchFrame f:
                return f.Text; // origin, or one of the sketch's own axes as the tools write it (D10, D11)
            case Missing m:
                return $"(missing: was {m.Was})";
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
