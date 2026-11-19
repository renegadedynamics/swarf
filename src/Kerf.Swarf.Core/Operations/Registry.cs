namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Every operation Swarf knows (C11), by id. The built-in ones come from <see cref="BuiltIn"/>; functions defined in a
/// graph (C8, later) register here like any other.
/// </summary>
public sealed class Registry
{
    private readonly Dictionary<string, Operation> _operations = new(StringComparer.Ordinal);

    public Registry(IEnumerable<Operation> operations)
    {
        foreach (var operation in operations)
        {
            Register(operation);
        }
    }

    /// <summary>The built-in operations.</summary>
    public static Registry Default { get; } = new(BuiltIn.All);

    public IEnumerable<Operation> All => _operations.Values;

    public void Register(Operation operation)
    {
        if (operation.Parameters.Count(p => p.TakesAbove) > 1)
        {
            throw new ArgumentException($"{operation.Id}: at most one parameter may take the node above.", nameof(operation));
        }

        if (operation.Parameters.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != operation.Parameters.Count)
        {
            throw new ArgumentException($"{operation.Id}: parameter names must be unique.", nameof(operation));
        }

        CheckChoices(operation);
        if (!_operations.TryAdd(operation.Id, operation))
        {
            throw new ArgumentException($"{operation.Id} is registered already.", nameof(operation));
        }
    }

    /// <summary>
    /// A choice's keys are what files hold and code compares (D15 of docs/format-4.md), so a wrong one is refused here,
    /// when Swarf starts, rather than written into a maker's file: each is lower case and hyphenated and used once, a
    /// default is one of them, and a parameter used only for some options names options that exist.
    /// </summary>
    private static void CheckChoices(Operation operation)
    {
        foreach (var p in operation.Parameters)
        {
            if (p.Choices is { } choices)
            {
                foreach (var o in choices.Where(o => !IsKey(o.Key)))
                {
                    throw new ArgumentException($"{operation.Id}, {p.Name}: the key \"{o.Key}\" isn't lower case and hyphenated.", nameof(operation));
                }

                if (choices.Select(o => o.Key).Distinct(StringComparer.Ordinal).Count() != choices.Count ||
                    choices.Select(o => o.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != choices.Count)
                {
                    throw new ArgumentException($"{operation.Id}, {p.Name}: each choice's key and name must be its own.", nameof(operation));
                }

                // Text is read as a key first, then as a name (Parameter.OptionNamed), so a name that is another
                // option's key would never be reachable by its name.
                if (choices.FirstOrDefault(o => choices.Any(other => other != o && string.Equals(other.Key, o.Name, StringComparison.OrdinalIgnoreCase))) is { } clash)
                {
                    throw new ArgumentException($"{operation.Id}, {p.Name}: the name \"{clash.Name}\" is another option's key.", nameof(operation));
                }

                if (p.Default is Values.ChoiceValue d && p.Option(d.Choice) is null)
                {
                    throw new ArgumentException($"{operation.Id}, {p.Name}: the default \"{d.Choice}\" isn't one of its keys.", nameof(operation));
                }
            }

            if (p.OnlyWhen is { } when && (operation.Parameter(when.Choice) is not { Choices: not null } choice || when.Options.Any(k => choice.Option(k) is null)))
            {
                throw new ArgumentException($"{operation.Id}, {p.Name}: used only when {when.Choice} is an option it doesn't have.", nameof(operation));
            }
        }
    }

    private static bool IsKey(string key) =>
        key.Length > 0 && key[0] != '-' && key[^1] != '-' && !key.Contains("--", StringComparison.Ordinal) && key.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    public Operation? Find(string id) => _operations.GetValueOrDefault(id);

    public Operation this[string id] => Find(id) ?? throw new KeyNotFoundException($"No operation {id}.");
}
