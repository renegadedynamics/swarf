using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Kerf.Swarf.Core.Values;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Swarf's source, read for a length written into a message without its value (<see cref="InWords"/>): compiled, so that each
/// name is followed to the one thing it is, never to another of its name. A figure carries its length where every way it
/// can be written does: InWords writes it, or a method, a property or a local whose every value is one that does.
/// </summary>
internal sealed partial class MessageSource
{
    /// <summary>What is wrong, by its rule, with the file, the line, the member it is in and the text.</summary>
    internal sealed record Found(string Rule, string File, int Line, string Member, string Text)
    {
        public override string ToString() => $"{File}:{Line} ({Member}) {Rule}: {Text}";
    }

    /// <summary>The rules: <c>{x} mm</c> of a plain number; <c>5 mm</c> in the words; <c>({x}, {y})</c> with no unit; another
    /// message's words read in millimetres (<c>{e.Message}</c>) into this one; <c>at least {x}</c> with no unit; <c>Detail = e.Detail</c>.</summary>
    internal const string AFigure = "a figure before a unit", ALength = "a length typed into the words", APlace = "a place with no unit",
        AQuote = "a message quoted as it reads in millimetres", ALimit = "a limit with no unit", ADetail = "a detail copied without whose words it is (CarryingDetail)";

    // How InWords writes a figure that carries its length, and what says a message in a unit already.
    private static readonly HashSet<string> Writes = [nameof(InWords.Figure), nameof(InWords.Of), nameof(InWords.Length), nameof(InWords.Alone), nameof(InWords.Whole),
        nameof(InWords.AsTyped), nameof(InWords.Limit), nameof(InWords.CutDown), nameof(InWords.RoundedUp), nameof(InWords.Fixed)];

    // Words that carry their lengths, by name: a message as it was made, not as it reads in millimetres.
    private static readonly HashSet<string> Carried = ["Carrying", "Worded"];

    // Text that is what it was but for its ends or its case.
    private static readonly HashSet<string> Passes = ["Trim", "TrimEnd", "TrimStart", "ToString", "Insert", "Replace", "Concat", "Join"];

    // What every reading is compiled with, read once.
    private static readonly List<MetadataReference> Others = [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Where(p => !Path.GetFileName(p).StartsWith("Kerf.Swarf.", StringComparison.Ordinal)).Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))];

    private readonly Dictionary<SyntaxTree, Compilation> _of = [];
    private readonly Dictionary<SyntaxTree, SemanticModel> _models = [];
    private readonly Dictionary<string, List<ExpressionSyntax>> _given = [];
    private readonly HashSet<string> _fixed = [];

    /// <summary>How many figures before a unit were read.</summary>
    internal int Read { get; private set; }

    /// <summary>Projects in the order they build, each with its files.</summary>
    internal MessageSource(IEnumerable<(string Project, IEnumerable<(string File, string Text)> Files)> projects)
    {
        var made = new List<Compilation>();
        var every = projects.ToList();
        var usings = CSharpSyntaxTree.ParseText("global using System; global using System.IO; global using System.Linq; global using System.Collections.Generic; global using System.Net.Http; " +
                                                "global using System.Threading; global using System.Threading.Tasks;" + string.Concat(every.Select(p => $"[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Kerf.Swarf.{p.Project}\")]")));
        foreach (var (project, files) in every)
        {
            var trees = files.Select(f => CSharpSyntaxTree.ParseText(f.Text, path: f.File)).ToList();
            var compiled = CSharpCompilation.Create($"Kerf.Swarf.{project}", [.. trees, usings], [.. Others, .. made.Select(m => m.ToMetadataReference())],
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
            made.Add(compiled);
            foreach (var tree in trees)
            {
                _of[tree] = compiled;
            }
        }

        foreach (var node in _of.Keys.SelectMany(t => t.GetRoot().DescendantNodes()))
        {
            Give(node);
        }
    }

    private IEnumerable<SyntaxTree> Trees => _of.Keys;

    private SemanticModel Model(SyntaxNode node) =>
        _models.TryGetValue(node.SyntaxTree, out var model) ? model : _models[node.SyntaxTree] = _of[node.SyntaxTree].GetSemanticModel(node.SyntaxTree);

    private ISymbol? Symbol(SyntaxNode node) => Model(node).GetSymbolInfo(node) is var info ? info.Symbol ?? info.CandidateSymbols.FirstOrDefault() : null;

    private static string Key(ISymbol s) => $"{s.OriginalDefinition.ContainingSymbol?.ToDisplayString()}|{s.OriginalDefinition.ToDisplayString()}|{(s.DeclaringSyntaxReferences.FirstOrDefault() is { } at ? $"{at.SyntaxTree.FilePath}:{at.Span.Start}" : "")}";

    // What each parameter is given, by every call; and the constants InWords.Fixed reads.
    private void Give(SyntaxNode node)
    {
        SeparatedSyntaxList<ArgumentSyntax>? given = node switch
        {
            InvocationExpressionSyntax i => i.ArgumentList.Arguments,
            BaseObjectCreationExpressionSyntax { ArgumentList: { } a } => a.Arguments,
            ConstructorInitializerSyntax c => c.ArgumentList.Arguments,
            _ => null,
        };
        if (given is not { Count: > 0 } arguments || (node is InvocationExpressionSyntax { Expression: var called } && called.ToString() == "nameof"))
        {
            return;
        }

        if (Symbol(node) is not IMethodSymbol method)
        {
            return;
        }

        if (IsInWords(method) && method.Name == nameof(InWords.Fixed) && arguments[0].Expression is IdentifierNameSyntax or MemberAccessExpressionSyntax &&
            Symbol(arguments[0].Expression) is { } constant)
        {
            _fixed.Add(Key(constant));
        }

        if (method.DeclaringSyntaxReferences.Length == 0)
        {
            return;
        }

        for (var i = 0; i < arguments.Count; i++)
        {
            var parameter = arguments[i].NameColon is { } named ? method.Parameters.FirstOrDefault(p => p.Name == named.Name.Identifier.ValueText)
                : i < method.Parameters.Length ? method.Parameters[i] : method.Parameters.LastOrDefault(p => p.IsParams);
            if (parameter is not null && parameter.Type.ToDisplayString().Contains("string", StringComparison.Ordinal))
            {
                var key = Key(parameter);
                (_given.TryGetValue(key, out var list) ? list : _given[key] = []).Add(arguments[i].Expression);
            }
        }
    }

    private static bool IsInWords(ISymbol? s) => s?.ContainingType?.Name == nameof(InWords) || s?.ContainingType?.ContainingType?.Name == nameof(InWords);

    /// <summary>Everything wrong in the source.</summary>
    internal List<Found> Wrong()
    {
        var found = new List<Found>();
        Read = 0;
        foreach (var tree in Trees)
        {
            var file = Path.GetFileName(tree.FilePath);
            if (file == "InWords.cs")
            {
                continue;
            }

            void Add(string rule, SyntaxNode at, string text) =>
                found.Add(new Found(rule, file, at.GetLocation().GetLineSpan().StartLinePosition.Line + 1, Member(at), text.ReplaceLineEndings(" ")));
            foreach (var node in tree.GetRoot().DescendantNodes())
            {
                switch (node)
                {
                    case InterpolatedStringExpressionSyntax message:
                        Interpolated(message, Add);
                        break;
                    case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression, Parent: not BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } } whole when Place(whole):
                        Add(APlace, whole, whole.ToString());
                        break;
                    case AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: "Detail" }, Right: var copied, Parent: InitializerExpressionSyntax }
                        when copied.DescendantNodesAndSelf(n => n is not InvocationExpressionSyntax).OfType<MemberAccessExpressionSyntax>().Any(m => m.Name.Identifier.ValueText == "Detail" &&
                            Symbol(m) is { ContainingType: { } of } && of.GetMembers("CarryingDetail").Length > 0):
                        Add(ADetail, node, node.ToString());
                        break;
                    case InvocationExpressionSyntax { ArgumentList.Arguments: var pieces } concat when pieces.Count > 1 && IsConcat(concat):
                        for (var i = 1; i < pieces.Count; i++)
                        {
                            if (StartsWithUnit(pieces[i].Expression))
                            {
                                Read++;
                                if (!Carries(pieces[i - 1].Expression))
                                {
                                    Add(AFigure, concat, concat.ToString());
                                }
                            }
                        }

                        break;
                    case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } sum when StartsWithUnit(sum.Right):
                        Read++;
                        if (!Carries(Last(sum.Left)))
                        {
                            Add(AFigure, sum, $"{Last(sum.Left)} + {sum.Right}");
                        }

                        break;
                    case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Append" or "AppendLine" or "Write", Expression: var before } } then
                        when then.ArgumentList.Arguments is [.., { Expression: var ends }] && StartsWithUnit(ends):
                        Read++;
                        if (before is not InvocationExpressionSyntax { ArgumentList.Arguments: [.., { Expression: var figure }] } || !Carries(figure))
                        {
                            Add(AFigure, then, then.ToString());
                        }

                        break;
                    case LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } literal:
                        Literal(literal, literal.Token.ValueText, Add);
                        break;
                    case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Message" or "Try" or "Description" or "Said" or "Summary" } quoted
                        when JoinedAt(quoted, true) is { } joined:
                        if (Symbol(quoted) is IPropertySymbol { DeclaringSyntaxReferences.Length: > 0 } said &&
                            (said.ContainingType.GetMembers("Carrying").Length > 0 || said.ContainingType.BaseType?.GetMembers("Worded").Length > 0 || said.ContainingType.GetMembers("Worded").Length > 0))
                        {
                            Add(AQuote, quoted, joined.ToString());
                        }

                        break;
                }
            }
        }

        return found;
    }

    // Where words are joined into others: in an interpolated string, a sum or string.Concat or Format; or by a local that is.
    private SyntaxNode? JoinedAt(ExpressionSyntax words, bool followed)
    {
        if (words.Ancestors().TakeWhile(a => a is not (StatementSyntax or MemberDeclarationSyntax or LambdaExpressionSyntax)).OfType<InterpolationSyntax>().FirstOrDefault() is { } hole)
        {
            return hole;
        }

        for (var (e, up) = ((SyntaxNode)words, words.Parent); up is not null; (e, up) = (up, up.Parent))
        {
            switch (up)
            {
                case ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax or BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression }:
                case ConditionalExpressionSyntax c when c.Condition != e:
                    continue;
                case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression }:
                    return up;
                case ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax i } when IsConcat(i):
                    return i;
                case EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent.Parent: LocalDeclarationStatementSyntax { Parent: { } block } } local } when followed:
                    return block.DescendantNodes().OfType<IdentifierNameSyntax>().Where(n => n.Identifier.ValueText == local.Identifier.ValueText)
                        .Select(n => JoinedAt(n, false)).FirstOrDefault(n => n is not null);
                default:
                    return null;
            }
        }

        return null;
    }

    private bool IsConcat(InvocationExpressionSyntax i) => i.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Concat" or "Format" } &&
        Symbol(i) is IMethodSymbol { ContainingType.SpecialType: SpecialType.System_String };

    // "(" + x + ", " + y + ")", with no unit after it.
    private bool Place(BinaryExpressionSyntax sum)
    {
        var parts = new List<ExpressionSyntax>();
        ExpressionSyntax left = sum;
        for (; left is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } b; left = b.Left)
        {
            parts.Insert(0, b.Right);
        }

        parts.Insert(0, left);
        string Words(int i) => i < parts.Count && parts[i] is LiteralExpressionSyntax { Token.Value: string s } ? s : "";
        for (var i = 0; i + 4 < parts.Count; i++)
        {
            var j = i + 1;
            while (Words(j + 1) == ", ")
            {
                j += 2;
            }

            if (Words(i).EndsWith('(') && j > i + 1 && Words(j + 1) is [')', ..] after && !UnitAfter().IsMatch(after) && !Alone(sum) &&
                Enumerable.Range(0, (j - i + 1) / 2).Select(k => parts[i + 1 + 2 * k]).ToList() is var figures && figures.All(IsFigure) && figures.Any(f => !IsCount(f) && !SaysAlone(f)))
            {
                return true;
            }
        }

        return false;
    }

    private void Interpolated(InterpolatedStringExpressionSyntax message, Action<string, SyntaxNode, string> add)
    {
        var parts = message.Contents;
        for (var i = 0; i < parts.Count; i++)
        {
            if (parts[i] is InterpolatedStringTextSyntax words)
            {
                Literal(message, words.TextToken.ValueText, add);
                continue;
            }

            if (parts[i] is not InterpolationSyntax hole)
            {
                continue;
            }

            // The unit after it, or after the figures that share it with this one: "{x} × {y} mm", "({x}, {y}) mm".
            var j = i;
            while (j + 2 < parts.Count && parts[j + 1] is InterpolatedStringTextSyntax between && Joined().IsMatch(between.TextToken.ValueText) && parts[j + 2] is InterpolationSyntax)
            {
                j += 2;
            }

            var after = After(parts, j);
            if (UnitAfter().IsMatch(after))
            {
                if (Documents(message))
                {
                    continue;
                }

                // One that shares the unit of a later one may be no figure at all, or a count: "{name}, {width} mm".
                if (j > i && (!IsFigure(hole.Expression) || IsCount(hole.Expression)) && parts[i + 1] is InterpolatedStringTextSyntax { TextToken.ValueText: ", " or " and " or " or " or " to " or " by " })
                {
                    continue;
                }

                Read++;
                if (!Carries(hole.Expression))
                {
                    add(AFigure, hole, hole + after[..Math.Min(after.Length, 20)]);
                }
            }
            else if (j > i && i > 0 && parts[i - 1] is InterpolatedStringTextSyntax open && open.TextToken.ValueText.EndsWith('(') && after.StartsWith(')') &&
                     (j + 2 >= parts.Count || parts[j + 2] is not InterpolationSyntax || after != ") ") && IsFigure(hole.Expression) && Enumerable.Range(0, (j - i) / 2 + 1).Any(k => !IsCount(((InterpolationSyntax)parts[i + 2 * k]).Expression)) && !Alone(message) && !SaysAlone(hole.Expression) && !SaysUnit(parts))
            {
                add(APlace, message, message.ToString());
            }
            else if (i > 0 && parts[i - 1] is InterpolatedStringTextSyntax limit && Limit().IsMatch(limit.TextToken.ValueText) && Ends().IsMatch(after) && (i + 1 == parts.Count || after.Length > 0) &&
                     IsFigure(hole.Expression) && !IsCount(hole.Expression) && !Carries(hole.Expression) && !Alone(message) && !SaysAlone(hole.Expression))
            {
                add(ALimit, hole, limit.TextToken.ValueText + hole + after);
            }
        }
    }

    // What is written after a hole, a unit held in a constant or a choice of them too: "{x} {unit}", "{x} {(flat ? "mm²" : "mm")}".
    private string After(SyntaxList<InterpolatedStringContentSyntax> parts, int hole)
    {
        var after = "";
        for (var i = hole + 1; i < parts.Count; i++)
        {
            if (parts[i] is InterpolatedStringTextSyntax t)
            {
                after += t.TextToken.ValueText;
            }
            else if (after.Trim() is "" or ")" && Constants(((InterpolationSyntax)parts[i]).Expression).FirstOrDefault(c => UnitAfter().IsMatch(after + c)) is { } unit)
            {
                after += unit;
            }
            else
            {
                break;
            }
        }

        return after;
    }

    // The constant words an expression may be.
    private IEnumerable<string> Constants(ExpressionSyntax e) => e switch
    {
        ParenthesizedExpressionSyntax p => Constants(p.Expression),
        ConditionalExpressionSyntax c => Constants(c.WhenTrue).Concat(Constants(c.WhenFalse)),
        SwitchExpressionSyntax s => s.Arms.SelectMany(a => Constants(a.Expression)),
        LiteralExpressionSyntax { Token.Value: string s } => [s],
        IdentifierNameSyntax or MemberAccessExpressionSyntax => Model(e).GetConstantValue(e) is { HasValue: true, Value: string s } ? [s] : [],
        _ => [],
    };

    private bool IsCount(ExpressionSyntax e) => Model(e).GetTypeInfo(e).Type?.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64;

    // A place's figures are marked lengths though no unit follows (InWords.Alone round it), or written so (InWords.Length).
    private bool Alone(SyntaxNode at) => at.Ancestors().TakeWhile(a => a is not (StatementSyntax or MemberDeclarationSyntax)).OfType<InvocationExpressionSyntax>()
        .Any(i => Symbol(i) is { Name: nameof(InWords.Alone) or nameof(InWords.NoLength) or nameof(InWords.AsTyped) } s && IsInWords(s));

    private bool SaysAlone(ExpressionSyntax e) => e.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(i => Symbol(i) is { } s &&
        ((s.Name == nameof(InWords.Length) && IsInWords(s)) || s is { Name: nameof(Settings.ShowLength), ContainingType.Name: nameof(Settings) }));

    // The document's unit is written after the places by its name: "({x}, {y}) {unit.Key}".
    private bool SaysUnit(SyntaxList<InterpolatedStringContentSyntax> parts) => parts.OfType<InterpolationSyntax>().Any(h => Symbol(h.Expression) is { } s &&
        (s is { Name: nameof(NumberUnit.Key) or nameof(NumberUnit.Written), ContainingType.Name: nameof(NumberUnit) } ||
         (s is ILocalSymbol && s.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(NumberUnit.Key) } })));

    // A number, or a text a method makes of one.
    private bool IsFigure(ExpressionSyntax e) => IsNumber(Model(e).GetTypeInfo(e).Type) ||
        (e is InvocationExpressionSyntax && Symbol(e) is IMethodSymbol m && m.ReturnType.SpecialType == SpecialType.System_String &&
         ((m.Parameters.Length > 0 && IsNumber(m.Parameters[0].Type)) || (m.Name == "ToString" && IsNumber(m.ContainingType))));

    private static bool IsNumber(ITypeSymbol? t) => t?.SpecialType is SpecialType.System_Double or SpecialType.System_Single or SpecialType.System_Decimal or SpecialType.System_Int32 or SpecialType.System_Int64;

    // A length typed into the words themselves: read by InWords.Fixed, or said to be typed.
    private void Literal(ExpressionSyntax at, string words, Action<string, SyntaxNode, string> add)
    {
        if (FormatUnit().IsMatch(words) && at.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: var called } } && called.ToString().Contains("Format", StringComparison.Ordinal))
        {
            Read++;
            add(AFigure, at, at.ToString());
            return;
        }

        // An operation's and a parameter's documentation says what to type, or a standard's own figure, as the guide does.
        if (!Raw().IsMatch(words) || Reads(at) || at.Ancestors().OfType<AttributeSyntax>().Any() || Documents(at))
        {
            return;
        }

        if (at.Ancestors().OfType<VariableDeclaratorSyntax>().FirstOrDefault() is { } held && Model(held).GetDeclaredSymbol(held) is { } constant && _fixed.Contains(Key(constant)))
        {
            return;
        }

        add(ALength, at, Raw().Match(words).Value + " in " + words);
    }

    private static bool Documents(SyntaxNode at) => at.Ancestors().OfType<AssignmentExpressionSyntax>().Any(a => a.Left.ToString() == "Documentation");

    // Whether an expression is given, whole or in pieces, to InWords.Fixed or AsTyped.
    private bool Reads(SyntaxNode at)
    {
        for (var (e, up) = (at, at.Parent); up is not null and not StatementSyntax and not MemberDeclarationSyntax; (e, up) = (up, up.Parent))
        {
            switch (up)
            {
                case ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax i }:
                    return Symbol(i) is { Name: nameof(InWords.Fixed) or nameof(InWords.AsTyped) or nameof(InWords.Whole) } s && IsInWords(s);
                case InterpolationSyntax:
                    return false; // a value in fixed words isn't read
            }
        }

        return false;
    }

    private bool StartsWithUnit(ExpressionSyntax e) => e switch
    {
        InterpolatedStringExpressionSyntax { Contents: [InterpolatedStringTextSyntax first, ..] } => UnitAfter().IsMatch(first.TextToken.ValueText),
        _ => Constants(e).Any(c => UnitAfter().IsMatch(c)),
    };

    private static ExpressionSyntax Last(ExpressionSyntax e) => e is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression, Right: var right } ? right : e;

    private static string Member(SyntaxNode at) => at.Ancestors().Select(a => a switch
    {
        LocalFunctionStatementSyntax f => f.Identifier.ValueText,
        MethodDeclarationSyntax m => m.Identifier.ValueText,
        PropertyDeclarationSyntax p => p.Identifier.ValueText,
        VariableDeclaratorSyntax { Parent.Parent: FieldDeclarationSyntax } v => v.Identifier.ValueText,
        ConstructorDeclarationSyntax c => c.Identifier.ValueText,
        TypeDeclarationSyntax t => t.Identifier.ValueText,
        _ => null,
    }).FirstOrDefault(n => n is not null) ?? "";

    /// <summary>Whether what writes a figure carries its length, whichever way it is written.</summary>
    internal bool Carries(ExpressionSyntax e) => Carries(e, []);

    private bool Carries(ExpressionSyntax e, HashSet<string> asked)
    {
        switch (e)
        {
            case ParenthesizedExpressionSyntax p:
                return Carries(p.Expression, asked);
            case PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } p:
                return Carries(p.Operand, asked);
            case CastExpressionSyntax c:
                return Carries(c.Expression, asked);
            case ThrowExpressionSyntax:
                return true;
            case ConditionalExpressionSyntax c:
                return Carries(c.WhenTrue, asked) && Carries(c.WhenFalse, asked);
            case SwitchExpressionSyntax s:
                return s.Arms.All(a => Carries(a.Expression, asked));
            case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } b:
                return Carries(b.Left, asked) && Carries(b.Right, asked);
            case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } b:
                return Carries(b.Right, asked) && (b.Left is LiteralExpressionSyntax || Carries(b.Left, asked));
            case LiteralExpressionSyntax l when l.Token.Value is string or null:
                return l.Token.Value is not string text || !text.Any(char.IsAsciiDigit);
            case InterpolatedStringExpressionSyntax i:
                return i.Contents.OfType<InterpolationSyntax>().All(h => Carries(h.Expression, asked)) && i.Contents.OfType<InterpolatedStringTextSyntax>().All(t => !t.TextToken.ValueText.Any(char.IsAsciiDigit));
            case CollectionExpressionSyntax c:
                return c.Elements.All(x => x is ExpressionElementSyntax a ? Carries(a.Expression, asked) : x is SpreadElementSyntax d && Carries(d.Expression, asked));
            case LambdaExpressionSyntax { ExpressionBody: { } body }:
                return Carries(body, asked);
            case ConditionalAccessExpressionSyntax c:
                return Carries(c.WhenNotNull, asked);
            case InvocationExpressionSyntax i:
                return Called(i, asked);
            case ElementAccessExpressionSyntax a:
                return Carries(a.Expression, asked);
            case MemberAccessExpressionSyntax m when Symbol(m) is IFieldSymbol { ContainingType.IsTupleType: true } item:
                return Item(m.Expression, item, asked);
        }

        if (e is not (IdentifierNameSyntax or MemberAccessExpressionSyntax or MemberBindingExpressionSyntax))
        {
            return false;
        }

        var named = Symbol(e);
        return named is not null && (Carried.Contains(named.Name) || Declared(named, asked));
    }

    private bool Called(InvocationExpressionSyntax i, HashSet<string> asked)
    {
        if (Symbol(i) is not IMethodSymbol method)
        {
            return false;
        }

        if (IsInWords(method))
        {
            return Writes.Contains(method.Name);
        }

        if (method.MethodKind == MethodKind.DelegateInvoke)
        {
            return i.Expression is { } of && Symbol(of) is { } held && Declared(held, asked);
        }

        if (method.DeclaringSyntaxReferences.Length > 0)
        {
            // A volume's figure given back, marked where it isn't confirmed: it carries where what it is given does.
            return method is { Name: "Said", ContainingType: { Name: "Figure", ContainingType.Name: "Volumes" } } ? Carries(i.ArgumentList.Arguments[0].Expression, asked) : Declared(method, asked);
        }

        // A method of .NET's: text joined, trimmed or chosen from what carries.
        var receiver = i.Expression is MemberAccessExpressionSyntax { Expression: var on } && Symbol(on) is not INamedTypeSymbol ? on : null;
        return method.Name switch
        {
            "Join" or "Concat" when method.ContainingType.SpecialType == SpecialType.System_String => i.ArgumentList.Arguments.Skip(method.Name == "Join" ? 1 : 0).All(a => Carries(a.Expression, asked)),
            "Select" => i.ArgumentList.Arguments is [{ Expression: LambdaExpressionSyntax or IdentifierNameSyntax or MemberAccessExpressionSyntax } by] && Carries(by.Expression, asked),
            "Take" or "Skip" or "Distinct" or "ToList" or "ToArray" or "First" or "Last" or "Order" or "OrderBy" or "Where" or "Append" or "Prepend" or "Single" or "FirstOrDefault" or "Reverse" => receiver is not null && Carries(receiver, asked),
            _ when Passes.Contains(method.Name) && method.ContainingType.SpecialType == SpecialType.System_String => receiver is not null && Carries(receiver, asked),
            _ => false,
        };
    }

    // Whether every value a method, a property, a local or a parameter has carries.
    private bool Declared(ISymbol named, HashSet<string> asked)
    {
        if (!asked.Add(Key(named)))
        {
            return true; // asked already, on the way here: the rest of its values say
        }

        if (named is IParameterSymbol parameter)
        {
            // What a record's own parameter is given is what its property is.
            return _given.TryGetValue(Key(parameter), out var given) ? given.All(g => Carries(g, asked)) : parameter.Type.SpecialType == SpecialType.System_String && Unnamed(parameter.ContainingSymbol);
        }

        var at = named.DeclaringSyntaxReferences.Select(r => r.GetSyntax()).ToList();
        if (at.Count == 0)
        {
            return false;
        }

        return at.All(d => d switch
        {
            MethodDeclarationSyntax m => Returns(m.ExpressionBody, m.Body, asked),
            LocalFunctionStatementSyntax f => Returns(f.ExpressionBody, f.Body, asked),
            PropertyDeclarationSyntax p => p.ExpressionBody is { } body ? Carries(body.Expression, asked)
                : p.AccessorList?.Accessors.FirstOrDefault(a => a.IsKind(SyntaxKind.GetAccessorDeclaration)) is { } get && (get.Body ?? (SyntaxNode?)get.ExpressionBody) is not null ? Returns(get.ExpressionBody, get.Body, asked)
                : Assigned(named, asked) && (p.Initializer is not { } first || Carries(first.Value, asked)),
            ParameterSyntax p => Model(p).GetDeclaredSymbol(p) is { } own && _given.TryGetValue(Key(own), out var given) && given.All(g => Carries(g, asked)),
            VariableDeclaratorSyntax { Parent.Parent: FieldDeclarationSyntax or LocalDeclarationStatementSyntax or ForStatementSyntax or UsingStatementSyntax } v =>
                (v.Initializer is not { } value || Carries(value.Value, asked)) && Assigned(named, asked) && (v.Initializer is not null || AnyAssigned(named)),
            SingleVariableDesignationSyntax s => Designated(s, asked) && Assigned(named, asked),
            ForEachStatementSyntax f => Carries(f.Expression, asked),
            TupleElementSyntax => false,
            _ => false,
        });
    }

    // A method nothing in the source names, by a call or otherwise: what it is given can't be told, so isn't said to be wrong.
    private bool Unnamed(ISymbol? method) => method is IMethodSymbol { MethodKind: MethodKind.Ordinary } && !(_named ??= [.. Trees.SelectMany(t => t.GetRoot().DescendantNodes())
        .OfType<IdentifierNameSyntax>().Select(n => n.Identifier.ValueText)]).Contains(method.Name);

    private HashSet<string>? _named;

    private bool Returns(ArrowExpressionClauseSyntax? arrow, BlockSyntax? body, HashSet<string> asked)
    {
        if (arrow is not null)
        {
            return Carries(arrow.Expression, asked);
        }

        return Returned(body) is { Count: > 0 } returned && returned.All(r => Carries(r, asked));
    }

    private static List<ExpressionSyntax>? Returned(BlockSyntax? body) =>
        body?.DescendantNodes(n => n is not (LocalFunctionStatementSyntax or LambdaExpressionSyntax)).OfType<ReturnStatementSyntax>().Select(r => r.Expression).OfType<ExpressionSyntax>().ToList();

    // Every plain assignment to a local, a field or a property, where it is declared.
    private IEnumerable<ExpressionSyntax> Assignments(ISymbol named)
    {
        var name = named.Name;
        var trees = named is ILocalSymbol ? named.DeclaringSyntaxReferences.Select(r => r.SyntaxTree) : Trees;
        return trees.SelectMany(t => Assigning(t)).Where(a => a.Name == name && Symbol(a.Left) is { } to && Key(to) == Key(named)).Select(a => a.Right);
    }

    private readonly Dictionary<SyntaxTree, List<(string Name, ExpressionSyntax Left, ExpressionSyntax Right)>> _assigning = [];

    private List<(string Name, ExpressionSyntax Left, ExpressionSyntax Right)> Assigning(SyntaxTree tree) => _assigning.TryGetValue(tree, out var list) ? list : _assigning[tree] =
        [.. tree.GetRoot().DescendantNodes().OfType<AssignmentExpressionSyntax>().Select(a => (a.Left switch
        {
            IdentifierNameSyntax i => i.Identifier.ValueText,
            MemberAccessExpressionSyntax m => m.Name.Identifier.ValueText,
            _ => "",
        }, a.Left, a.Right)).Where(a => a.Item1.Length > 0)];

    private bool AnyAssigned(ISymbol named) => Assignments(named).Any();

    private bool Assigned(ISymbol named, HashSet<string> asked) => Assignments(named).All(a => Carries(a, asked));

    // One value of a tuple a method gives: every tuple it returns has one there that carries.
    private bool Item(ExpressionSyntax tuple, IFieldSymbol item, HashSet<string> asked) =>
        item.ContainingType.TupleElements.IndexOf(item, SymbolEqualityComparer.Default) is >= 0 and var at && Item(tuple, at, asked);

    private bool Item(ExpressionSyntax tuple, int at, HashSet<string> asked)
    {
        switch (tuple)
        {
            case TupleExpressionSyntax t:
                return Carries(t.Arguments[at].Expression, asked);
            case ConditionalExpressionSyntax c:
                return Item(c.WhenTrue, at, asked) && Item(c.WhenFalse, at, asked);
            case InvocationExpressionSyntax i when Symbol(i) is IMethodSymbol { DeclaringSyntaxReferences: [var made, ..] } method:
                return !asked.Add($"{Key(method)}#{at}") || (made.GetSyntax() switch
                {
                    MethodDeclarationSyntax m => (m.ExpressionBody, m.Body),
                    LocalFunctionStatementSyntax f => (f.ExpressionBody, f.Body),
                    _ => default,
                } is var (arrow, body) && (arrow is not null ? Item(arrow.Expression, at, asked)
                    : Returned(body) is { Count: > 0 } returned && returned.All(r => Item(r, at, asked))));
            case IdentifierNameSyntax n when Symbol(n) is ILocalSymbol { DeclaringSyntaxReferences: [var at0] } && at0.GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: { } value }:
                return Item(value, at, asked);
            default:
                return false;
        }
    }

    // "x is { } y", "(a, b) = (…, …)": what the name is taken from.
    private bool Designated(SingleVariableDesignationSyntax s, HashSet<string> asked)
    {
        if (s.Parent is ParenthesizedVariableDesignationSyntax { Parent: DeclarationExpressionSyntax { Parent: AssignmentExpressionSyntax { Right: not TupleExpressionSyntax and var given } } } names)
        {
            return Item(given, names.Variables.IndexOf(s), asked);
        }

        if (s.Parent is ParenthesizedVariableDesignationSyntax { Parent: DeclarationExpressionSyntax { Parent: AssignmentExpressionSyntax { Right: TupleExpressionSyntax right } } } all)
        {
            return Carries(right.Arguments[all.Variables.IndexOf(s)].Expression, asked);
        }

        return s.Parent is PatternSyntax pattern && pattern.Ancestors().OfType<IsPatternExpressionSyntax>().FirstOrDefault() is { } asks && asks.Pattern == pattern && Carries(asks.Expression, asked);
    }

    [GeneratedRegex(@"^\)?[ \u00A0\u202F]?(?:mm[²³]?|millimetres?)(?!\w)")]
    private static partial Regex UnitAfter();

    [GeneratedRegex(@"^(?:, | × | and | or | to | by )$")]
    private static partial Regex Joined();

    [GeneratedRegex(@"\b(?:at least|at most|(?:no )?(?:more|less) than) $")]
    private static partial Regex Limit();

    [GeneratedRegex(@"^(?:[.,;:)]|$)")]
    private static partial Regex Ends();

    [GeneratedRegex(@"\{\d[^{}]*\}\)?[ \u00A0\u202F]?(?:mm[²³]?|millimetres?)(?!\w)")]
    private static partial Regex FormatUnit();

    [GeneratedRegex(@"(?<![\w.])\d[\d.,]*\)?[ \u00A0\u202F]?(?:mm[²³]?|millimetres?)(?!\w)|(?:half|tenth|hundredth|thousandth|millionth)s? (?:of )?a millimetre")]
    private static partial Regex Raw();
}
