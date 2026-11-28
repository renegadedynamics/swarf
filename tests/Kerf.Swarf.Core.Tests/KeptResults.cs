using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The net over exported C# (C10): every Kerf result the program takes keeps its warnings. Read by type, not by text, of the
/// compiled program: a call whose method gives a <c>Kerf.Result</c> and is Kerf's (an operation, a shape's Boolean or join,
/// a sketch's solve: never the Result type's own factories, which make one), or is a method of the program's own that gives
/// such a result on as it is (found by following each method's returns, until no more are found), must be one of:
/// <list type="bullet">
/// <item>the first argument of what keeps its warnings, <c>Warned.Kept</c> or <c>Checks.Ask</c> (through brackets, a
/// switch's arms or a condition's branches);</item>
/// <item>given back by its method as it is (that method is then such a call itself);</item>
/// <item>work only tried, inside the work given to <c>Warned.Trying</c>;</item>
/// <item>a local whose result, or its <c>Diagnostics</c>, goes to <c>Warned.Kept</c>, <c>Warned.Keep</c>,
/// <c>Warned.KeepOnce</c> or <c>Checks.Ask</c> within the same member (kept later: read only as far as that, not along
/// every path);</item>
/// <item>given to <c>Checks.Hinted</c>'s caller by its name (a distance used only as a hint, C10's choice).</item>
/// </list>
/// Anything else (a bare <c>.Value</c>, a <c>TryGetValue</c>, a <c>.IsSuccess</c>, a result passed to another method) is
/// a result whose warnings the program drops. It also finds a result kept twice: a method that keeps a result and gives it
/// back, kept again by its caller, which says each warning twice.
/// </summary>
internal static class KeptResults
{
    /// <summary>A result the program takes without keeping its warnings, or keeps twice: where (the member, by its class's
    /// name) and the call's text, with why.</summary>
    public sealed record Site(SyntaxTree Tree, string Member, string Call, string Why, int Line)
    {
        public override string ToString() => $"{Member}: {Why}: {Call}";
    }

    /// <summary>What is read: which of Kerf's methods give a result to keep (all Kerf's but the Result type's factories, or
    /// only its joins), and which methods keep one given it (the exported program's <c>Warned.Kept</c> and <c>Checks.Ask</c>;
    /// in Swarf, <c>Results.From</c> too, which makes the node's value of it).</summary>
    public sealed record Rules(Func<IMethodSymbol, bool> Kerfs, Func<IMethodSymbol, bool> Keeps)
    {
        /// <summary>What else keeps a result's warnings given them, or the result, from a local or a parameter: the exported
        /// program's <c>Warned.Keep</c> and <c>Warned.KeepOnce</c>; in Swarf, <c>Notice.Of</c> (the node's notices of them) and
        /// <c>ErrorValue.From</c> (a failure's, kept on its error) too.</summary>
        public Func<IMethodSymbol, bool> KeepsLater { get; init; } = m => (m.ContainingType?.Name, m.Name) is ("Warned", "Keep") or ("Warned", "KeepOnce");

        /// <summary>Whether a result kept twice is found too: only where every Kerf result is read, as only then is a method of
        /// the program's that gives a result and doesn't pass one on known to keep it.</summary>
        public bool Twice => ReferenceEquals(this, Exported);

        /// <summary>The exported program's: every Kerf result, kept by Warned.Kept or Checks.Ask.</summary>
        public static readonly Rules Exported = new(_ => true, m => (m.ContainingType?.Name, m.Name) is ("Warned", "Kept") or ("Checks", "Ask"));

        /// <summary>Swarf's own code's joins (a shape's or a part's <c>Add</c>), kept as the exported program's are, or made the
        /// node's value (<c>Results.From</c>).</summary>
        public static readonly Rules Joins = new(m => m.Name == "Add",
            m => (m.ContainingType?.Name, m.Name) is ("Warned", "Kept") or ("Checks", "Ask") or ("Results", "From"))
        {
            KeepsLater = m => (m.ContainingType?.Name, m.Name) is ("Warned", "Keep") or ("Warned", "KeepOnce") or ("Notice", "Of") or ("ErrorValue", "From"),
        };
    }

    /// <summary>Every unkept or twice-kept result in the compilation's trees, by the exported program's rules.</summary>
    public static List<Site> Find(CSharpCompilation compilation) => Find(compilation, Rules.Exported, compilation.SyntaxTrees);

    /// <summary>Every unkept or twice-kept result in <paramref name="read"/>, by <paramref name="rules"/>.</summary>
    public static List<Site> Find(CSharpCompilation compilation, Rules rules, IEnumerable<SyntaxTree> read)
    {
        s_rules = rules;
        var trees = read.Select(t => (Tree: t, Model: compilation.GetSemanticModel(t))).ToList();
        // The program's own methods that keep a result given them (a parameter, or its Diagnostics, to what keeps one), by
        // the parameter's place: found until no more are, so a helper that hands a result to Checks.Ask keeps it as
        // Checks.Ask does.
        s_keepers = [];
        var methods = trees.SelectMany(t => t.Tree.GetRoot().DescendantNodes().Where(n => n is MethodDeclarationSyntax or LocalFunctionStatementSyntax)
            .Select(n => (Node: n, t.Model, Symbol: t.Model.GetDeclaredSymbol(n) as IMethodSymbol)))
            .SelectMany(m => (m.Symbol?.Parameters ?? []).Where(p => IsResult(p.Type)).Select(p => (m.Node, m.Model, Method: m.Symbol!.OriginalDefinition, Parameter: p))).ToList();
        for (var more = true; more;)
        {
            more = false;
            foreach (var (node, model, method, parameter) in methods)
            {
                if (!s_keepers.Contains((method, parameter.Ordinal)) && Later(parameter, node, model, out _) == Fate.Kept)
                {
                    s_keepers.Add((method, parameter.Ordinal));
                    more = true;
                }
            }
        }

        var calls = trees.SelectMany(t => t.Tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Select(i => (t.Tree, t.Model, Call: i, Method: t.Model.GetSymbolInfo(i).Symbol as IMethodSymbol))).ToList();
        var own = compilation.Assembly;
        // The program's own methods that give a Kerf result on as it is: found until no more are.
        var passing = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        var sites = new List<Site>();
        for (var grown = true; grown;)
        {
            grown = false;
            sites.Clear();
            foreach (var (tree, model, call, method) in calls)
            {
                if (method is null || !Gives(method, own, passing))
                {
                    continue;
                }

                var how = How(call, model, out var returner);
                if (how == Fate.Returned)
                {
                    if (returner is not null && passing.Add(returner.OriginalDefinition))
                    {
                        grown = true;
                    }

                    if (returner is null)
                    {
                        sites.Add(new Site(tree, MemberOf(call), Short(call), "given back by work that isn't tried", call.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
                    }

                    continue;
                }

                if (how == Fate.Dropped)
                {
                    sites.Add(new Site(tree, MemberOf(call), Short(call), "its warnings aren't kept", call.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
                }
            }
        }

        // Kept twice: a result kept by a method of the program's own that gives it back kept (so isn't passing it on), kept
        // again where it is called.
        foreach (var (tree, model, call, method) in rules.Twice ? calls : [])
        {
            if (method is null || !IsKeeper(method) || call.ArgumentList.Arguments.Count == 0)
            {
                continue;
            }

            foreach (var inner in Arms(call.ArgumentList.Arguments[0].Expression).OfType<InvocationExpressionSyntax>())
            {
                if (model.GetSymbolInfo(inner).Symbol is IMethodSymbol m && SymbolEqualityComparer.Default.Equals(m.ContainingAssembly, own) && IsResult(m.ReturnType) &&
                    !passing.Contains(m.OriginalDefinition) && !IsKeeper(m))
                {
                    sites.Add(new Site(tree, MemberOf(call), Short(call), $"kept twice: {m.ContainingType.Name}.{m.Name} keeps its result already", call.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
                }
            }
        }

        return sites;
    }

    private enum Fate
    {
        Kept,
        Returned,
        Dropped,
    }

    // Whether a method gives a Kerf result that must be kept: Kerf's own (but the Result type's factories), or the program's
    // own that passes one on.
    private static bool Gives(IMethodSymbol method, IAssemblySymbol own, HashSet<IMethodSymbol> passing) =>
        IsResult(method.ReturnType) && !IsKeeper(method) && !IsChoice(method) &&
        (SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, own)
            ? passing.Contains(method.OriginalDefinition)
            : IsKerfs(method.ContainingAssembly) && !IsResult(method.ContainingType) && Reading.Kerfs(method));

    // The rules being read by (one reading at a time: the tests that read call Find in turn, each in its own test).
    [ThreadStatic]
    private static Rules? s_rules;

    private static Rules Reading => s_rules ?? throw new InvalidOperationException("No rules are being read by.");

    private static bool IsKerfs(IAssemblySymbol? assembly) => assembly?.Name is { } name && (name == "Kerf" || name.StartsWith("Kerf.", StringComparison.Ordinal));

    private static bool IsResult(ITypeSymbol? type) =>
        type is INamedTypeSymbol { Name: "Result", ContainingNamespace: { Name: "Kerf", ContainingNamespace.IsGlobalNamespace: true } };

    // What keeps a result's warnings, given the result as its first argument: the rules' own, or a method of the program's
    // that hands it to one.
    private static bool IsKeeper(IMethodSymbol m) => Keeps(m, 0);

    // The same, given it as the argument at a place.
    private static bool Keeps(IMethodSymbol m, int place) => (place == 0 && Reading.Keeps(m)) || s_keepers?.Contains((m.OriginalDefinition, place)) == true;

    [ThreadStatic]
    private static HashSet<(IMethodSymbol Method, int Place)>? s_keepers;


    // A choice, named so, to leave a result's warnings (C10): a distance used only as a hint.
    private static bool IsChoice(IMethodSymbol m) => (m.ContainingType?.Name, m.Name) is ("Checks", "Hinted");

    // The expressions an argument may be: itself, or each arm of a switch, each branch of a condition, inside brackets.
    private static IEnumerable<ExpressionSyntax> Arms(ExpressionSyntax e) => e switch
    {
        ParenthesizedExpressionSyntax p => Arms(p.Expression),
        PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } s => Arms(s.Operand),
        ConditionalExpressionSyntax c => Arms(c.WhenTrue).Concat(Arms(c.WhenFalse)),
        SwitchExpressionSyntax s => s.Arms.SelectMany(a => Arms(a.Expression)),
        _ => [e],
    };

    // What becomes of a call's result: kept, given back by its method (which is named), or dropped.
    private static Fate How(InvocationExpressionSyntax call, SemanticModel model, out IMethodSymbol? returner)
    {
        returner = null;
        if (InTrial(call, model))
        {
            return Fate.Kept;
        }

        SyntaxNode e = call;
        while (true)
        {
            var parent = e.Parent;
            switch (parent)
            {
                case ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression }:
                    e = parent;
                    continue;
                case ConditionalExpressionSyntax c when c.Condition != e:
                    e = parent;
                    continue;
                case SwitchExpressionArmSyntax arm when arm.Expression == e:
                    e = arm.Parent!;
                    continue;
                case ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax outer } list } argument:
                    return model.GetSymbolInfo(outer).Symbol is IMethodSymbol m && Keeps(m, list.Arguments.IndexOf(argument)) ? Fate.Kept : Fate.Dropped;
                case ReturnStatementSyntax or ArrowExpressionClauseSyntax:
                    returner = Enclosing(parent, model);
                    return Fate.Returned;
                case AnonymousFunctionExpressionSyntax lambda when lambda.ExpressionBody == e:
                    // A lambda's value: given back by work that isn't a method of the program's (a trial was caught above).
                    return Fate.Returned;
                case EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declarator }:
                    var member = declarator.Ancestors().FirstOrDefault(a => a is MemberDeclarationSyntax or LocalFunctionStatementSyntax);
                    return model.GetDeclaredSymbol(declarator) is ILocalSymbol local && member is not null ? Later(local, member, model, out returner) : Fate.Dropped;
                default:
                    return Fate.Dropped;
            }
        }
    }

    // The method or local function whose return this is; null for a lambda's.
    private static IMethodSymbol? Enclosing(SyntaxNode node, SemanticModel model)
    {
        foreach (var up in node.Ancestors())
        {
            switch (up)
            {
                case AnonymousFunctionExpressionSyntax:
                    return null;
                case LocalFunctionStatementSyntax or MethodDeclarationSyntax:
                    return model.GetDeclaredSymbol(up) as IMethodSymbol;
            }
        }

        return null;
    }

    // Whether the call is in work given to Warned.Trying.
    private static bool InTrial(SyntaxNode call, SemanticModel model) =>
        call.Ancestors().OfType<AnonymousFunctionExpressionSyntax>().Any(l =>
            l.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax trying } } &&
            model.GetSymbolInfo(trying).Symbol is IMethodSymbol { Name: "Trying", ContainingType.Name: "Warned" });

    // What becomes of a result a local or a parameter holds, within its member: kept where it, or its Diagnostics, goes to
    // what keeps its warnings (anywhere in the member: read only as far as that, not along every path); else given back where
    // the member returns it; else dropped.
    private static Fate Later(ISymbol held, SyntaxNode member, SemanticModel model, out IMethodSymbol? returner)
    {
        returner = null;
        var returned = false;
        foreach (var use in member.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (use.Identifier.Text != held.Name || !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(use).Symbol, held))
            {
                continue;
            }

            // The result itself, or its Diagnostics, within an argument of a keeper.
            var argument = use.Ancestors().OfType<ArgumentSyntax>().FirstOrDefault(a =>
                a.Parent is ArgumentListSyntax { Parent: InvocationExpressionSyntax keeper } list && model.GetSymbolInfo(keeper).Symbol is IMethodSymbol k &&
                (Keeps(k, list.Arguments.IndexOf(a)) || Reading.KeepsLater(k)));
            if (argument is not null && (Arms(argument.Expression).Contains(use) ||
                                         use.Parent is MemberAccessExpressionSyntax { Name.Identifier.Text: "Diagnostics" } access && access.Expression == use))
            {
                return Fate.Kept;
            }

            // Given back as it is.
            if (use.Parent is ReturnStatementSyntax or ArrowExpressionClauseSyntax || use.Parent is ConditionalExpressionSyntax c && c.Condition != use &&
                c.Parent is ReturnStatementSyntax or ArrowExpressionClauseSyntax)
            {
                returned = true;
                returner = Enclosing(use, model);
            }
        }

        return returned ? Fate.Returned : Fate.Dropped;
    }

    // The member a call is in, by its class's name: Model.Build, FeatureDepth.Through.
    private static string MemberOf(SyntaxNode node)
    {
        var member = node.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault(m => m is not BaseTypeDeclarationSyntax);
        var type = node.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault();
        var name = member switch
        {
            MethodDeclarationSyntax m => m.Identifier.Text,
            PropertyDeclarationSyntax p => p.Identifier.Text,
            FieldDeclarationSyntax f => f.Declaration.Variables[0].Identifier.Text,
            ConstructorDeclarationSyntax c => c.Identifier.Text,
            _ => "?",
        };
        return $"{type?.Identifier.Text}.{name}";
    }

    private static string Short(SyntaxNode node)
    {
        var text = System.Text.RegularExpressions.Regex.Replace(node.ToString(), @"\s+", " ");
        return text.Length > 160 ? text[..160] + "…" : text;
    }
}
