using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Kerf.Swarf.Chat;

namespace Kerf.Swarf.Desktop;

/// <summary>The system's credential store for the maker's API key (C21): Windows Credential Manager, the macOS Keychain,
/// or the Secret Service on Linux (through secret-tool); in memory only where none is to be had.</summary>
internal static class KeyStores
{
    private const string Service = "Swarf", Account = "Anthropic API key";

    public static IKeyStore ForThisSystem() =>
        OperatingSystem.IsWindows() ? new WindowsCredentials()
        : OperatingSystem.IsMacOS() ? new Keychain()
        : SecretTool.Available() ? new SecretTool()
        : new MemoryKeyStore();

    [SupportedOSPlatform("windows")]
    private sealed partial class WindowsCredentials : IKeyStore
    {
        private const int Generic = 1, LocalMachine = 2;
        private const string Target = "Swarf/Anthropic API key";

        public string Where => "in Windows Credential Manager, for your account";

        public string? Load()
        {
            if (!CredRead(Target, Generic, 0, out var credential))
            {
                return null;
            }

            try
            {
                var c = Marshal.PtrToStructure<Credential>(credential);
                return c.CredentialBlobSize == 0 ? null : Marshal.PtrToStringUni(c.CredentialBlob, (int)c.CredentialBlobSize / 2);
            }
            finally
            {
                CredFree(credential);
            }
        }

        public void Save(string key)
        {
            var blob = Encoding.Unicode.GetBytes(key);
            var pinned = Marshal.AllocHGlobal(blob.Length);
            try
            {
                Marshal.Copy(blob, 0, pinned, blob.Length);
                var c = new Credential
                {
                    Type = Generic, TargetName = Target, UserName = Account, CredentialBlob = pinned, CredentialBlobSize = (uint)blob.Length, Persist = LocalMachine,
                };
                if (!CredWrite(ref c, 0))
                {
                    throw new IOException($"Windows Credential Manager wouldn't keep the key (error {Marshal.GetLastPInvokeError()}).");
                }
            }
            finally
            {
                // The key's bytes don't outlive the call: zeroed, then freed.
                Marshal.Copy(new byte[blob.Length], 0, pinned, blob.Length);
                Marshal.FreeHGlobal(pinned);
                Array.Clear(blob);
            }
        }

        public void Forget() => CredDelete(Target, Generic, 0);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Credential
        {
            public uint Flags;
            public int Type;
            public string TargetName;
            public string? Comment;
            public long LastWritten;
            public uint CredentialBlobSize;
            public IntPtr CredentialBlob;
            public int Persist;
            public uint AttributeCount;
            public IntPtr Attributes;
            public string? TargetAlias;
            public string UserName;
        }

        [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CredRead(string target, int type, int flags, out IntPtr credential);

        [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CredWrite(ref Credential credential, int flags);

        [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CredDelete(string target, int type, int flags);

        [DllImport("advapi32.dll")]
        private static extern void CredFree(IntPtr buffer);
    }

    // The Keychain and the Secret Service through their own command-line tools, the key given on standard input where the
    // tool allows, so it never appears in a process list.
    private sealed class Keychain : IKeyStore
    {
        public string Where => "in your macOS Keychain";

        public string? Load() => Run("security", ["find-generic-password", "-s", Service, "-a", Account, "-w"], null) is { Length: > 0 } key ? key.Trim() : null;

        public void Save(string key)
        {
            Run("security", ["delete-generic-password", "-s", Service, "-a", Account], null);
            // security takes the password as an argument only; -w last makes it prompt on standard input instead.
            if (Run("security", ["add-generic-password", "-s", Service, "-a", Account, "-w"], key + "\n" + key + "\n") is null)
            {
                throw new IOException("The macOS Keychain wouldn't keep the key.");
            }
        }

        public void Forget() => Run("security", ["delete-generic-password", "-s", Service, "-a", Account], null);
    }

    private sealed class SecretTool : IKeyStore
    {
        public static bool Available() => Run("secret-tool", ["--version"], null) is not null;

        public string Where => "in your desktop's keyring (the Secret Service)";

        public string? Load() => Run("secret-tool", ["lookup", "service", Service, "account", Account], null) is { Length: > 0 } key ? key.Trim() : null;

        public void Save(string key)
        {
            if (Run("secret-tool", ["store", "--label=Swarf: Anthropic API key", "service", Service, "account", Account], key) is null)
            {
                throw new IOException("The keyring wouldn't keep the key.");
            }
        }

        public void Forget() => Run("secret-tool", ["clear", "service", Service, "account", Account], null);
    }

    /// <summary>Runs a tool, giving it input; its output, or null if it failed or isn't there.</summary>
    private static string? Run(string tool, string[] arguments, string? input)
    {
        try
        {
            var start = new ProcessStartInfo(tool) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (var a in arguments)
            {
                start.ArgumentList.Add(a);
            }

            using var process = Process.Start(start)!;
            if (input is not null)
            {
                process.StandardInput.Write(input);
            }

            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(10_000);
            return process.ExitCode == 0 ? output : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
