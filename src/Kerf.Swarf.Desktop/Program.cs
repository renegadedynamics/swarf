using Avalonia;
using Avalonia.Threading;
using Kerf.Swarf.App;
using Kerf.Swarf.Theme;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Assist;
using Velopack;

namespace Kerf.Swarf.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // First, before anything else: the installer's and updater's hooks (Velopack). Installed on Windows, Swarf
        // registers .swarf files as it's installed and removes them as it's uninstalled; the hooks may show nothing.
        // On a Mac the app bundle declares the file type, and these are no-ops.
        var velopack = VelopackApp.Build();
        if (OperatingSystem.IsWindows())
        {
            velopack = WithWindowsHooks(velopack);
        }

        velopack.Run();

        SwarfApp.Desktop = Desktop;
        ChatPanels.Enable(); // the chat panel, which only the desktop has for now (C21)
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static VelopackApp WithWindowsHooks(VelopackApp velopack) => velopack
        .OnAfterInstallFastCallback(_ => Associate())
        .OnAfterUpdateFastCallback(_ => Associate())
        .OnBeforeUninstallFastCallback(_ => FileType.Unregister());

    /// <summary>Registers .swarf files with the installed Swarf, quietly: an install mustn't fail over it.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void Associate()
    {
        try
        {
            FileType.Register();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // The palette's "Open .swarf files with Swarf" does the same, and says why if it can't.
        }
    }

    /// <summary>What only the desktop has: assistants on the open graph over MCP (C21), setting up Claude's apps, and
    /// registering .swarf files (Windows).</summary>
    private static void Desktop(MainView view)
    {
        // The chat panel's key, in the system's credential store (C21).
        view.KeyStore = KeyStores.ForThisSystem();

        // The guide this install carries, served here when it's first opened; without it (a build that didn't make the
        // guide), the published one.
        if (GuideServer.In(Path.Combine(AppContext.BaseDirectory, "guide")) is { } guide)
        {
            view.GuideAddress = () => Task.Run(guide.Address);
        }

        // Preferences in the user's application data, and the welcome on the first run. Preferences that couldn't be read
        // were set aside, and Swarf says so.
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Swarf");
        var preferences = new FilePreferences(folder) { Report = message => view.ShowMessage(message, error: false, warning: true) };
        view.UsePreferences(preferences);
        if (preferences.Problem is { } problem)
        {
            view.ShowMessage(problem, error: false, warning: true);
        }

        // Recovery copies of unsaved changes beside the preferences, and any an earlier run left offered back. The store
        // lives as long as the process: its locks tell another Swarf that these copies are in use.
        view.UseRecovery(new FileRecoveryStore(Path.Combine(folder, "recovery")));

        // A newer release, offered (only in an installed Swarf).
        Updates.CheckInBackground(view);

        // Assistants: an MCP server on a pipe only this user can open, working on the graph open here.
        var workspace = new StoreWorkspace(view.Store, action => Dispatcher.UIThread.Invoke(action));
        var host = new AssistHost(() => workspace);
        host.ConnectedChanged += n => Dispatcher.UIThread.Post(() => view.ShowAssistants(n, host.DisconnectAll));
        host.Start();

        view.HeadCommands.Add(new PaletteItem("Add Swarf to Claude Desktop", "Assistants", Icons.Sparkles, () => _ = AddToClaudeDesktop(view)));
        view.HeadCommands.Add(new PaletteItem("Remove Swarf from Claude Desktop", "Assistants", Icons.Sparkles, () => _ = RemoveFromClaudeDesktop(view)));
        view.HeadCommands.Add(new PaletteItem("Use Swarf in Claude Code", "Assistants", Icons.Sparkles, () =>
        {
            try
            {
                var (command, arguments) = ClaudeSetup.McpCommand(AppContext.BaseDirectory);
                view.ShowMessage($"To use Swarf in Claude Code, run this in a terminal: {ClaudeSetup.ClaudeCodeCommand(command, arguments)}", error: false);
            }
            catch (AssistException e)
            {
                view.ShowMessage(e.Message);
            }
        }));

        if (OperatingSystem.IsWindows())
        {
            view.HeadCommands.Add(new PaletteItem("Open .swarf files with this Swarf", "File", Icons.FolderOpen, () =>
            {
                try
                {
                    view.ShowMessage(OperatingSystem.IsWindows() ? FileType.Register() : "", error: false);
                }
                catch (Exception e)
                {
                    view.ShowMessage($".swarf files couldn't be registered: {e.Message}");
                }
            }));
        }
    }

    /// <summary>Adds Swarf to Claude Desktop's settings, after asking (it's another app's file).</summary>
    private static async Task AddToClaudeDesktop(MainView view)
    {
        try
        {
            var path = ClaudeSetup.DesktopConfigPath() ?? throw new AssistException("Claude Desktop isn't made for this platform; Claude Code can use Swarf instead.");
            var (command, arguments) = ClaudeSetup.McpCommand(AppContext.BaseDirectory);
            if (await view.AskAsync($"Add Swarf to Claude Desktop's settings? Swarf adds itself as an MCP server in {path}, keeping everything else there, and saves a copy of the file as it was.", "Add"))
            {
                view.ShowMessage(await ClaudeSetup.AddToClaudeDesktop(path, command, arguments), error: false);
            }
        }
        catch (Exception e) when (e is AssistException or IOException or UnauthorizedAccessException)
        {
            view.ShowMessage(e.Message);
        }
    }

    /// <summary>Takes Swarf out of Claude Desktop's settings, after asking.</summary>
    private static async Task RemoveFromClaudeDesktop(MainView view)
    {
        try
        {
            var path = ClaudeSetup.DesktopConfigPath() ?? throw new AssistException("Claude Desktop isn't made for this platform.");
            if (await view.AskAsync($"Remove Swarf from Claude Desktop's settings? Swarf takes its MCP server out of {path}, keeping everything else there.", "Remove"))
            {
                view.ShowMessage(await ClaudeSetup.RemoveFromClaudeDesktop(path), error: false);
            }
        }
        catch (Exception e) when (e is AssistException or IOException or UnauthorizedAccessException)
        {
            view.ShowMessage(e.Message);
        }
    }

    // Also used by Avalonia's designer. Windows keeps Avalonia's default rendering, ANGLE (C4). On a Mac, Avalonia's
    // default is Metal, which can't host the viewer's OpenGL control: the view stayed blank, so OpenGL comes first there.
    // Software is the fallback if a Mac has no OpenGL, and then the view says it can't draw.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<SwarfApp>().UsePlatformDetect()
        .With(new AvaloniaNativePlatformOptions { RenderingMode = [AvaloniaNativeRenderingMode.OpenGl, AvaloniaNativeRenderingMode.Software] })
        .WithInterFont().LogToTextWriter(Console.Error, Avalonia.Logging.LogEventLevel.Warning);
}
