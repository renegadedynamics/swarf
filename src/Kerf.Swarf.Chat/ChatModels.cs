namespace Kerf.Swarf.Chat;

/// <summary>
/// A Claude model the panel can use, and its list prices in dollars per million tokens, for the running cost the panel
/// shows (an estimate from the API's usage figures, not a bill). Cache writes are priced at 1.25 times input, the API's
/// rate for five-minute caching.
/// </summary>
public sealed record ChatModel(string Id, string Name, decimal Input, decimal Output, decimal CacheRead)
{
    public decimal CacheWrite => Input * 1.25m;

    /// <summary>The models offered, Opus 5.5 first: the default (owner, 15 November 2026).</summary>
    public static IReadOnlyList<ChatModel> All { get; } =
    [
        new("claude-opus-5-5", "Opus 5.5", 4m, 20m, 0.20m),
        new("claude-sonnet-5-5", "Sonnet 5.5", 2m, 10m, 0.10m),
        new("claude-haiku-5-5", "Haiku 5.5", 0.10m, 0.50m, 0.01m),
    ];

    public static ChatModel Default => All[0];

    /// <summary>How the panel offers it: its name and prices.</summary>
    public string Label => $"{Name}: ${Input:0.##} in, ${Output:0.##} out per million tokens";

    /// <summary>What one response cost, from its usage.</summary>
    public decimal Cost(long input, long output, long cacheRead, long cacheWrite) =>
        (input * Input + output * Output + cacheRead * CacheRead + cacheWrite * CacheWrite) / 1_000_000m;
}
