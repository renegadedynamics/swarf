namespace Kerf.Swarf.Chat;

/// <summary>
/// Where the maker's API key is kept (C21): the system's credential store on the desktop (the head supplies it), the
/// browser's storage for the site in the browser. Never a .swarf file, never a settings file in plain text.
/// </summary>
public interface IKeyStore
{
    /// <summary>Where the key is kept, in words, for the panel to say.</summary>
    string Where { get; }

    string? Load();

    void Save(string key);

    void Forget();
}

/// <summary>A key held only while Swarf runs: for tests, and where there's no credential store.</summary>
public sealed class MemoryKeyStore : IKeyStore
{
    private string? _key;

    public string Where => "only until Swarf closes (there's no credential store here)";

    public string? Load() => _key;

    public void Save(string key) => _key = key;

    public void Forget() => _key = null;
}

/// <summary>The key to use: the one the maker stored, else ANTHROPIC_API_KEY from the environment (the process's, or on
/// Windows the user's, set with setx after Swarf started), saying which.</summary>
public static class ApiKeys
{
    public static (string? Key, string From) Find(IKeyStore store, Func<string?>? environment = null)
    {
        if (store.Load() is { Length: > 0 } stored)
        {
            return (stored, $"your key, kept {store.Where}");
        }

        return (environment ?? FromEnvironment)() is { Length: > 0 } key ? (key, "ANTHROPIC_API_KEY from the environment") : (null, "no key");
    }

    /// <summary>ANTHROPIC_API_KEY: the process's, or on Windows the user's (set with setx after Swarf started).</summary>
    public static string? FromEnvironment() =>
        Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")
        ?? (OperatingSystem.IsWindows() ? Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY", EnvironmentVariableTarget.User) : null);
}
