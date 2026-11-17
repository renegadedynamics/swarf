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

        if (!_operations.TryAdd(operation.Id, operation))
        {
            throw new ArgumentException($"{operation.Id} is registered already.", nameof(operation));
        }
    }

    public Operation? Find(string id) => _operations.GetValueOrDefault(id);

    public Operation this[string id] => Find(id) ?? throw new KeyNotFoundException($"No operation {id}.");
}
