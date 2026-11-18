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
/// </summary>
public static class Expressions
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
    /// An expression read from text, for an argument of the node <paramref name="from"/>. A plain number takes the unit
    /// <paramref name="unit"/> says (the parameter's), as a typed value always has.
    /// </summary>
    public static Parsed Parse(Graph graph, NodeId from, string text, Dimension? unit = null)
    {
        var tokens = Tokens(text, out var bad);
        if (bad is { } at)
        {
            return new Parsed(null, $"\"{text[at]}\" isn't part of an expression.", at);
        }

        var reader = new Reader(graph, from, tokens);
        try
        {
            var (argument, bare) = reader.Or();
            if (!reader.Done)
            {
                return new Parsed(null, $"\"{reader.Next.Text}\" doesn't follow on: an operator (+ - * /, a comparison, and, or) or the end was expected.", reader.Next.At);
            }

            // A number on its own, typed into a length's box, is millimetres: as a typed value always was.
            if (bare && argument is Literal { Value: NumberValue { Dimension: Dimension.None } n } && unit is { } d)
            {
                argument = new Literal(n with { Dimension = d });
            }

            return new Parsed(argument);
        }
        catch (ExpressionException e)
        {
            return new Parsed(null, e.Message, e.At);
        }
    }

    private sealed class ExpressionException(string message, int at) : Exception(message)
    {
        public int At { get; } = at;
    }

    private enum Kind { Number, Word, Symbol, End }

    private sealed record Token(Kind Kind, string Text, int At, double Number = 0, Dimension Unit = Dimension.None, bool HasUnit = false);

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

                // Its unit, if written: mm, ° or deg.
                var j = i;
                while (j < text.Length && text[j] == ' ')
                {
                    j++;
                }

                var unit = Dimension.None;
                var hasUnit = false;
                if (j + 1 < text.Length + 1 && text[j..].StartsWith("mm", StringComparison.OrdinalIgnoreCase) && (j + 2 == text.Length || !char.IsLetterOrDigit(text[j + 2])))
                {
                    (unit, hasUnit, i) = (Dimension.Length, true, j + 2);
                }
                else if (j < text.Length && text[j] == '°')
                {
                    (unit, hasUnit, i) = (Dimension.Angle, true, j + 1);
                }
                else if (text[j..].StartsWith("deg", StringComparison.OrdinalIgnoreCase) && (j + 3 == text.Length || !char.IsLetterOrDigit(text[j + 3])))
                {
                    (unit, hasUnit, i) = (Dimension.Angle, true, j + 3);
                }

                tokens.Add(new Token(Kind.Number, text[start..i], start, x, unit, hasUnit));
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

    private sealed class Reader(Graph graph, NodeId from, List<Token> tokens)
    {
        private int _i;

        public Token Next => tokens[_i];

        public bool Done => Next.Kind == Kind.End;

        private bool Is(string symbol) => Next.Kind == Kind.Symbol && Next.Text == symbol;

        private Token Take() => tokens[_i++];

        private ExpressionException Fail(string message, Token? at = null) => new(message, (at ?? Next).At);

        private bool IsWord(string word) => Next.Kind == Kind.Word && Next.Text.Equals(word, StringComparison.OrdinalIgnoreCase) &&
                                            Scopes.Nearest(graph, from, Next.Text) is null;

        // or: and ("or" and)*
        public (Argument, bool Bare) Or()
        {
            var left = And();
            while (IsWord("or"))
            {
                Take();
                left = (CallOf("math.or", ("a", left.Item1), ("b", And().Item1)), false);
            }

            return left;
        }

        // and: not ("and" not)*
        private (Argument, bool Bare) And()
        {
            var left = Not();
            while (IsWord("and"))
            {
                Take();
                left = (CallOf("math.and", ("a", left.Item1), ("b", Not().Item1)), false);
            }

            return left;
        }

        // not: "not" not | comparison
        private (Argument, bool Bare) Not()
        {
            if (IsWord("not"))
            {
                Take();
                return (CallOf("math.not", ("a", Not().Item1)), false);
            }

            return Comparison();
        }

        private static readonly Dictionary<string, string> Comparisons = new(StringComparer.Ordinal)
        {
            ["<"] = "math.less", ["<="] = "math.at-most", ["="] = "math.equal", ["!="] = "math.not-equal", [">="] = "math.at-least", [">"] = "math.greater",
        };

        // comparison: sum (comparator sum)?
        private (Argument, bool Bare) Comparison()
        {
            var left = Sum();
            if (Next.Kind == Kind.Symbol && Comparisons.TryGetValue(Next.Text, out var op))
            {
                Take();
                var right = Sum();
                var bare = (left.Item2 ? "a" : "") + (right.Item2 ? "b" : "");
                return (CallOf(op, ("a", left.Item1), ("b", right.Item1), ("bare", new Literal(new TextValue(bare)))), false);
            }

            return left;
        }

        // sum: product (("+" | "-") product)*
        public (Argument, bool Bare) Sum()
        {
            var left = Product();
            while (Is("+") || Is("-"))
            {
                var op = Take().Text == "+" ? "math.add" : "math.subtract";
                var right = Product();
                var bare = (left.Bare ? "a" : "") + (right.Bare ? "b" : "");
                left = (CallOf(op, ("a", left.Argument), ("b", right.Argument), ("bare", new Literal(new TextValue(bare)))), false);
            }

            return left;
        }

        // product: unary (("*" | "/") unary)*
        private (Argument Argument, bool Bare) Product()
        {
            var left = Unary();
            while (Is("*") || Is("/"))
            {
                var op = Take().Text == "*" ? "math.multiply" : "math.divide";
                var right = Unary();
                left = (CallOf(op, ("a", left.Argument), ("b", right.Argument)), left.Bare && right.Bare);
            }

            return left;
        }

        private (Argument Argument, bool Bare) Unary()
        {
            if (Is("-"))
            {
                Take();
                var (inner, bare) = Unary();
                // A negative number stays a number; anything else is negated.
                return inner is Literal { Value: NumberValue n } ? (new Literal(n with { Number = -n.Number }), bare) : (CallOf("math.negate", ("a", inner)), bare);
            }

            if (Is("+"))
            {
                Take();
                return Unary();
            }

            return Primary();
        }

        private (Argument Argument, bool Bare) Primary()
        {
            var token = Next;
            switch (token.Kind)
            {
                case Kind.Number:
                    Take();
                    return (new Literal(new NumberValue(token.Number, token.Unit)), !token.HasUnit);
                case Kind.Symbol when token.Text == "(":
                {
                    Take();
                    var inner = Or();
                    Expect(")", "a closing bracket");
                    return inner;
                }

                case Kind.Symbol when token.Text == "@":
                    Take(); // an assistant's reference: the name follows
                    return (Name(), false);
                case Kind.Word:
                    return (Word(), false);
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
                    arguments.Add(Or().Item1);
                    while (Is(","))
                    {
                        Take();
                        arguments.Add(Or().Item1);
                    }
                }

                Expect(")", "a closing bracket");
                var wanted = Registry.Default.Find(function)!.Parameters.Count(p => p.Name != "bare");
                if (arguments.Count != wanted)
                {
                    throw Fail($"{word.Text} takes {(wanted == 0 ? "nothing" : wanted == 1 ? "one number" : $"{wanted} numbers")}, not {arguments.Count}.", word);
                }

                return CallOf(function, [.. arguments.Select((a, k) => ((k == 0 ? "a" : "b"), a))]);
            }

            // Yes and no (true and false too), unless a node is called so.
            if (word.Text.ToLowerInvariant() is "yes" or "no" or "true" or "false" && Scopes.Nearest(graph, from, word.Text) is null)
            {
                Take();
                return new Literal(new BooleanValue(word.Text.ToLowerInvariant() is "yes" or "true"));
            }

            if (word.Text.Equals("pi", StringComparison.OrdinalIgnoreCase) && Scopes.Nearest(graph, from, "pi") is null)
            {
                Take();
                return CallOf("math.pi");
            }

            if (word.Text.Equals("pass", StringComparison.OrdinalIgnoreCase) && Scopes.Nearest(graph, from, "pass") is null)
            {
                Take();
                var loops = Tree.Loops(graph, from);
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

            var (at, _, problem) = Scopes.Start(graph, from, words);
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
                else if (words.Count == 0 && Tree.FunctionOf(graph, from)?.Inputs.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase)) is { } input)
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

                    steps.Add(new PropertyStep(string.Join(' ', parts)));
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
                        (PropertyStep property, ObjectValue o) => o.Properties.GetValueOrDefault(property.Name),
                        (PropertyStep property, SketchValue k) => k.Parts.GetValueOrDefault(property.Name),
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
    public static string Write(Graph graph, NodeId? from, Argument argument) => Write(graph, from, argument, 0, bare: false);

    private static string Write(Graph graph, NodeId? from, Argument argument, int outer, bool bare)
    {
        switch (argument)
        {
            case Literal { Value: NumberValue n }:
                var number = NumberValue.Format(n.Number) + (bare && n.Dimension == Dimension.None ? "" : n.Dimension switch { Dimension.Length => " mm", Dimension.Angle => "°", _ => "" });
                return n.Number < 0 && outer > 0 ? $"({number})" : number;
            case Literal { Value: BooleanValue b }:
                return b.Boolean ? "yes" : "no";
            case Literal l:
                return l.Value.Summary;
            case NodeReference r:
                return (from is { } at ? Scopes.Write(graph, at, r.Node) : null) ?? graph.Find(r.Node)?.Node.Name ?? Tree.Label(graph, r.Node);
            case PathReference p:
                return Write(graph, from, p.Root, 7, false) + string.Concat(p.Steps.Select(s => s.ToString()));
            case Input i:
                return i.Name;
            case LoopVariable v:
                return from is { } here && Tree.Loops(graph, here).FirstOrDefault()?.Id == v.Loop
                    ? "pass"
                    : $"pass({graph.Find(v.Loop)?.Node.Name ?? Tree.Label(graph, v.Loop)})";
            case Call c when Operators.TryGetValue(c.Operation, out var op):
            {
                var marks = (c.Arguments.GetValueOrDefault("bare") as Literal)?.Value is TextValue t ? t.Text : "";
                var a = Write(graph, from, c.Arguments.GetValueOrDefault("a") ?? new Literal(new NumberValue(0, Dimension.None)), op.Precedence, marks.Contains('a'));
                // The right side binds tighter, so a − (b − c) keeps its brackets.
                var b = Write(graph, from, c.Arguments.GetValueOrDefault("b") ?? new Literal(new NumberValue(0, Dimension.None)), op.Precedence + 1, marks.Contains('b'));
                var text = $"{a} {op.Symbol} {b}";
                return op.Precedence < outer ? $"({text})" : text;
            }

            case Call { Operation: "math.negate" } c:
                return $"−{Write(graph, from, c.Arguments["a"], 7, false)}";
            case Call { Operation: "math.not" } c:
                // What not applies to is bracketed unless it's one value, so "not (count = 5)" can't be read as (not count) = 5.
                return 3 < outer ? $"(not {Write(graph, from, c.Arguments["a"], 5, false)})" : $"not {Write(graph, from, c.Arguments["a"], 5, false)}";
            case Call { Operation: "math.pi" }:
                return "pi";
            case Call c when Functions.FirstOrDefault(f => f.Value == c.Operation).Key is { } name:
            {
                var parts = new[] { "a", "b" }.Where(c.Arguments.ContainsKey).Select(k => Write(graph, from, c.Arguments[k], 0, true));
                return $"{name}({string.Join(", ", parts)})";
            }

            default:
                return "?";
        }
    }
}
