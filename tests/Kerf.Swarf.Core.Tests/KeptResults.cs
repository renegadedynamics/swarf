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
        /// node's value (<c>Results.From</c>). <c>Warned.Value</c> hands what it is given to <c>Warned.Kept</c>: found by reading
        /// it in the exported program, and named here, where its file isn't read.</summary>
        public static readonly Rules Joins = new(m => m.Name == "Add",
            m => (m.ContainingType?.Name, m.Name) is ("Warned", "Kept") or ("Warned", "Value") or ("Checks", "Ask") or ("Results", "From"))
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

        // A method that gives a result used as a delegate (a method group: Select(a.Add), Func<…> f = a.Add): what it gives
        // can't be followed, so it is found as unkept, unless allowed by name by the caller.
        foreach (var (tree, model) in trees)
        {
            foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
            {
                SyntaxNode whole = name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access : name;
                if (whole.Parent is InvocationExpressionSyntax invoked && invoked.Expression == whole || whole.Parent is MemberAccessExpressionSyntax outerAccess && outerAccess.Expression == whole ||
                    whole.Ancestors().OfType<InvocationExpressionSyntax>().Any(i => i.Expression is IdentifierNameSyntax { Identifier.Text: "nameof" }))
                {
                    continue;
                }

                var symbol = model.GetSymbolInfo(whole).Symbol ?? model.GetSymbolInfo(whole).CandidateSymbols.FirstOrDefault();
                if (symbol is IMethodSymbol { MethodKind: MethodKind.Ordinary } group && Gives(group, own, passing))
                {
                    sites.Add(new Site(tree, MemberOf(whole), whole.ToString(), "used as a delegate, so what it gives can't be followed", whole.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
                }
            }
        }

        // A trial gives back no result (C10): what Warned.Trying gives may hold no Kerf result and no shape, as a type, a tuple,
        // an array, a collection or a type of the program's own with one in it, nor be object or dynamic, which could; so
        // nothing a trial makes leaves it but what it found out. A result used up within it is then the trial's.
        foreach (var (tree, model, call, method) in calls)
        {
            if (method is { Name: "Trying", ContainingType.Name: "Warned", TypeArguments: [var given] } && Unsafe(given, own, []))
            {
                sites.Add(new Site(tree, MemberOf(call), Short(call), $"a trial gives back what may hold a Kerf result or a shape ({given.ToDisplayString()})",
                    call.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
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

            var first = call.ArgumentList.Arguments.FirstOrDefault(a => Place(a, model) == 0);
            foreach (var inner in first is null ? [] : Arms(first.Expression).OfType<InvocationExpressionSyntax>())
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
    // own that passes one on (as it is, or inside what it gives: a list of them, from a trial).
    private static bool Gives(IMethodSymbol method, IAssemblySymbol own, HashSet<IMethodSymbol> passing) =>
        !IsKeeper(method) && !IsChoice(method) &&
        (SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, own)
            ? method.ReturnType is { SpecialType: not SpecialType.System_Void } returned && Holds(returned) && passing.Contains(method.OriginalDefinition)
            : IsResult(method.ReturnType) && IsKerfs(method.ContainingAssembly) && !IsResult(method.ContainingType) && Reading.Kerfs(method));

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

    // What becomes of a call's result: kept, given back by its method (which is named), or dropped. Within work given to
    // Warned.Trying, which gives back nothing that may hold a result (checked at each Trying), a result used up there (its
    // value read, its success asked, given back from the trial's own lambdas) is the trial's, kept as nobody's; one given to
    // anything declared outside the trial's lambda (a method, a constructor, a variable or a list from outside), but what
    // keeps its warnings, leaves the trial unkept, and is dropped.
    private static Fate How(InvocationExpressionSyntax call, SemanticModel model, out IMethodSymbol? returner)
    {
        returner = null;
        SyntaxNode e = call;
        while (true)
        {
            var trial = Trial(e, model);
            var parent = e.Parent;
            switch (parent)
            {
                case ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } or CastExpressionSyntax:
                    e = parent;
                    continue;
                case ConditionalExpressionSyntax c when c.Condition != e:
                    e = parent;
                    continue;
                case SwitchExpressionArmSyntax arm when arm.Expression == e:
                    e = arm.Parent!;
                    continue;
                case ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax } list } argument:
                    if (list.Parent is InvocationExpressionSyntax outer && model.GetSymbolInfo(outer).Symbol is IMethodSymbol m && Place(argument, model) is { } place && Keeps(m, place))
                    {
                        return Fate.Kept;
                    }

                    return trial is { } given && Within(model.GetSymbolInfo(list.Parent!).Symbol, given.Lambda) ? Fate.Kept : Fate.Dropped;
                case ReturnStatementSyntax or ArrowExpressionClauseSyntax or AnonymousFunctionExpressionSyntax:
                    if (parent is AnonymousFunctionExpressionSyntax lambda && lambda.ExpressionBody != e)
                    {
                        return trial is not null ? Fate.Kept : Fate.Dropped;
                    }

                    var (method, lambdaOf) = Enclosing(parent, model);
                    if (method is not null && (trial is null || !Within(method, trial.Value.Lambda)))
                    {
                        returner = method;
                        return Fate.Returned;
                    }

                    // Given back by a lambda: within a trial, its own work, which gives back nothing that may hold it; outside
                    // one, work whose result can't be followed.
                    if (trial is not null)
                    {
                        return Fate.Kept;
                    }

                    return lambdaOf is null ? Fate.Dropped : Fate.Returned;
                case EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declarator }:
                    var member = declarator.Ancestors().FirstOrDefault(a => a is MemberDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax);
                    if (model.GetDeclaredSymbol(declarator) is not ILocalSymbol local || member is null)
                    {
                        return Fate.Dropped;
                    }

                    var later = Later(local, member, model, out returner);
                    if (trial is { } within && later != Fate.Kept)
                    {
                        // Within the trial: used up there, unless it is given to something from outside.
                        return Escapes(local, member, within.Lambda, model) ? Fate.Dropped : Fate.Kept;
                    }

                    return later;
                case AssignmentExpressionSyntax assignment when assignment.Right == e:
                    // Put in a variable: one declared outside the trial carries the result out of it, unkept.
                    var target = model.GetSymbolInfo(assignment.Left).Symbol;
                    return trial is { } tr && Within(target, tr.Lambda) ? Fate.Kept : Fate.Dropped;
                default:
                    return trial is not null ? Fate.Kept : Fate.Dropped;
            }
        }
    }

    // Whether a symbol is declared within a trial's lambda (a local, a local function, a lambda's parameter there).
    private static bool Within(ISymbol? symbol, AnonymousFunctionExpressionSyntax lambda) =>
        symbol?.DeclaringSyntaxReferences.Any(r => r.SyntaxTree == lambda.SyntaxTree && lambda.Span.Contains(r.Span)) == true;

    // Whether a local of a trial's holding a result gives it to anything declared outside the trial's lambda (but what
    // keeps its warnings), or is put in a variable from outside.
    private static bool Escapes(ILocalSymbol local, SyntaxNode member, AnonymousFunctionExpressionSyntax lambda, SemanticModel model)
    {
        foreach (var use in member.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (use.Identifier.Text != local.Name || !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(use).Symbol, local))
            {
                continue;
            }

            SyntaxNode e = use;
            while (e.Parent is ParenthesizedExpressionSyntax or CastExpressionSyntax or PostfixUnaryExpressionSyntax)
            {
                e = e.Parent;
            }

            if (e.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Parent: { } callee } list } argument)
            {
                var symbol = model.GetSymbolInfo(callee).Symbol;
                var kept = callee is InvocationExpressionSyntax && symbol is IMethodSymbol m && Place(argument, model) is { } place && Keeps(m, place);
                if (!kept && !Within(symbol, lambda))
                {
                    return true;
                }
            }

            if (e.Parent is AssignmentExpressionSyntax assignment && assignment.Right == e && !Within(model.GetSymbolInfo(assignment.Left).Symbol, lambda))
            {
                return true;
            }
        }

        return false;
    }

    // Whether what a trial gives back may hold a Kerf result or a shape: one, or a type, tuple, array or collection with
    // one in it (its type arguments, and the fields and properties of the program's own types), or object or dynamic. A
    // type parameter (a generic helper handing its work on) is judged where the helper is called, not here.
    private static bool Unsafe(ITypeSymbol type, IAssemblySymbol own, HashSet<ITypeSymbol> seen)
    {
        if (!seen.Add(type))
        {
            return false;
        }

        if (type.SpecialType == SpecialType.System_Object || type.TypeKind == TypeKind.Dynamic || IsResult(type) || IsShape(type))
        {
            return true;
        }

        return type switch
        {
            IArrayTypeSymbol array => Unsafe(array.ElementType, own, seen),
            INamedTypeSymbol named => named.TypeArguments.Any(t => Unsafe(t, own, seen)) ||
                                      SymbolEqualityComparer.Default.Equals(named.ContainingAssembly, own) &&
                                      named.GetMembers().Any(m => m is IFieldSymbol { IsStatic: false } f && Unsafe(f.Type, own, seen) ||
                                                                  m is IPropertySymbol { IsStatic: false } p && Unsafe(p.Type, own, seen)),
            _ => false,
        };
    }

    // A shape of Kerf's: one that is an IShape, or a ModelShape (a part, a sketch), or holds a shape's record.
    private static bool IsShape(ITypeSymbol type) =>
        type.AllInterfaces.Any(i => i is { Name: "IShape", ContainingNamespace.Name: "Topology" }) ||
        Bases(type).Any(b => b is { Name: "Shape" or "ModelShape", ContainingNamespace: { } ns } && ns.ToDisplayString().StartsWith("Kerf", StringComparison.Ordinal));

    private static IEnumerable<ITypeSymbol> Bases(ITypeSymbol type)
    {
        for (var b = (ITypeSymbol?)type; b is not null; b = b.BaseType)
        {
            yield return b;
        }
    }

    // The place of the parameter an argument is given to: by its name where it is named, never its position alone.
    private static int? Place(ArgumentSyntax argument, SemanticModel model) =>
        model.GetOperation(argument) is Microsoft.CodeAnalysis.Operations.IArgumentOperation { Parameter: { } parameter } ? parameter.Ordinal : null;

    // The method or local function whose return this is; else the lambda's, with no method.
    private static (IMethodSymbol? Method, AnonymousFunctionExpressionSyntax? Lambda) Enclosing(SyntaxNode node, SemanticModel model)
    {
        foreach (var up in node.AncestorsAndSelf())
        {
            switch (up)
            {
                case AnonymousFunctionExpressionSyntax lambda:
                    return (null, lambda);
                case LocalFunctionStatementSyntax or MethodDeclarationSyntax:
                    return (model.GetDeclaredSymbol(up) as IMethodSymbol, null);
            }
        }

        return (null, null);
    }

    // The nearest work given to Warned.Trying that holds the node: the lambda, the Trying call, and what it gives.
    private static (AnonymousFunctionExpressionSyntax Lambda, InvocationExpressionSyntax Call, ITypeSymbol? Type)? Trial(SyntaxNode node, SemanticModel model)
    {
        foreach (var lambda in node.AncestorsAndSelf().OfType<AnonymousFunctionExpressionSyntax>())
        {
            if (lambda.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax trying } } &&
                model.GetSymbolInfo(trying).Symbol is IMethodSymbol { Name: "Trying", ContainingType.Name: "Warned" })
            {
                return (lambda, trying, model.GetTypeInfo(trying).Type);
            }
        }

        return null;
    }

    // Whether a type is or holds a Kerf result (a list of them, a tuple with one), so a trial giving it gives a result.
    private static bool Holds(ITypeSymbol? type) => type switch
    {
        null => true,
        _ when IsResult(type) => true,
        IArrayTypeSymbol array => Holds(array.ElementType),
        INamedTypeSymbol named => named.TypeArguments.Any(Holds),
        _ => false,
    };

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

            // The result itself, or its Diagnostics, within an argument of a keeper, by the parameter it is given to.
            var argument = use.Ancestors().OfType<ArgumentSyntax>().FirstOrDefault(a =>
                a.Parent is ArgumentListSyntax { Parent: InvocationExpressionSyntax keeper } && model.GetSymbolInfo(keeper).Symbol is IMethodSymbol k &&
                (Place(a, model) is { } place && Keeps(k, place) || Reading.KeepsLater(k)));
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
                returner = Enclosing(use, model).Method;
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
