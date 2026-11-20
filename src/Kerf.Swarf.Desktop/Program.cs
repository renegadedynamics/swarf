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
        // registers .swarf files as it's installed, as installing it implies, and removes them as it's uninstalled if
        // they're still its own; after an update it registers them again only if they're still its own or unclaimed
        // (FileTypeClaim, C23). The hooks may show nothing. On a Mac the app bundle declares the file type, and these
        // are no-ops.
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
        .OnAfterInstallFastCallback(_ => Associate(afterUpdate: false))
        .OnAfterUpdateFastCallback(_ => Associate(afterUpdate: true))
        .OnBeforeUninstallFastCallback(_ => Quietly(FileType.Unregister));

    /// <summary>Registers .swarf files with the installed Swarf, quietly: an install mustn't fail over it. After an
    /// update, only if they're still this Swarf's (its icon's path and command refreshed) or nothing claims them: one the
    /// maker has pointed elsewhere since is left so.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void Associate(bool afterUpdate) => Quietly(() =>
    {
        if (!afterUpdate || FileType.Standing() != FileTypeClaim.Standing.Elsewhere)
        {
            FileType.Register();
        }
    });

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void Quietly(Action registryWork)
    {
        try
        {
            registryWork();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
        {
            // The palette's "Open .swarf files with this Swarf" does the same, and says why if it can't.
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

        // The Intel Mac package on Apple silicon: it works, through Rosetta, but it's the wrong one, and said (Rosetta).
        if (Rosetta.Translated())
        {
            view.ShowMessage(Rosetta.Warning, error: false, warning: true);
        }

        // A view with no OpenGL stays blank and says nothing: Avalonia falls back to drawing in software, which can't host
        // it. So if it has had no context a while after the window opened, Swarf says so.
        BlankViewWatch.Start(view);

        // The release workflow's start-up check (StartupCheck): it watches, then quits. It doesn't look for updates, so a
        // check's answer never depends on GitHub.
        if (StartupCheck.Report is { } report)
        {
            StartupCheck.Watch(view, report, Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(a => a.EndsWith(".swarf", StringComparison.OrdinalIgnoreCase)));
        }
        else
        {
            // A newer release, offered (only in an installed Swarf).
            Updates.CheckInBackground(view);
        }

        // An AppImage on Linux registers nothing: Swarf offers its menu entry and the .swarf file type (LinuxDesktopOffer),
        // once, after the window is up, and the palette adds or removes them.
        var appImage = LinuxDesktop.AppImage();
        if (appImage is not null)
        {
            var entry = LinuxDesktop.Entry(appImage);
            var offer = new LinuxDesktopOffer(view, entry, () => LinuxDesktop.Refresh(entry));
            view.HeadCommands.AddRange(offer.Commands());
            void Start(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
            {
                view.AttachedToVisualTree -= Start;
                Dispatcher.UIThread.Post(() => _ = offer.StartAsync(), DispatcherPriority.Background);
            }

            view.AttachedToVisualTree += Start;
        }

        // Assistants: an MCP server on a pipe only this user can open, working on the graph open here.
        var workspace = new StoreWorkspace(view.Store, action => Dispatcher.UIThread.Invoke(action));
        var host = new AssistHost(() => workspace);
        host.ConnectedChanged += n => Dispatcher.UIThread.Post(() => view.ShowAssistants(n, host.DisconnectAll));
        host.Start();

        view.HeadCommands.Add(new PaletteItem("Add Swarf to Claude Desktop", "Assistants", Icons.Sparkles, () => _ = AddToClaudeDesktop(view)));
        view.HeadCommands.Add(new PaletteItem("Remove Swarf from Claude Desktop", "Assistants", Icons.Sparkles, () => _ = RemoveFromClaudeDesktop(view)));
        view.HeadCommands.Add(new PaletteItem("Use Swarf in Claude Code", "Assistants", Icons.Sparkles, () =>
        {
            // An AppImage's files are mounted afresh, at a new path, each time it starts, so the command line inside it has
            // no path Claude Code could keep: the command line released on its own is the one to use.
            if (appImage is not null)
            {
                view.ShowMessage("To use Swarf in Claude Code on Linux, download swarf-linux-x64.tar.gz from Swarf's releases page (https://github.com/renegadedynamics/swarf/releases), " +
                                 "put the swarf in it on your PATH (~/.local/bin, say), and run this in a terminal: claude mcp add swarf -- swarf mcp. " +
                                 "The command line inside the AppImage moves each time Swarf starts, so Claude Code can't keep its path.", error: false);
                return;
            }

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
    // Software is the fallback if a Mac has no OpenGL, and then BlankViewWatch says the view can't draw.
    // Linux keeps Avalonia's order: X11 (under Wayland, through XWayland: Avalonia.Desktop 12.1.6 brings no Wayland
    // backend) with GLX first and software after (X11PlatformOptions.RenderingMode). GLX gives desktop OpenGL, which the
    // view draws with as on a Mac (DesktopGl). One thing is set: Avalonia refuses GLX from Mesa's software renderer,
    // llvmpipe (GlxRendererBlacklist), to draw its windows in software instead, which is quicker for a plain window; but
    // then Swarf's view has no OpenGL and stays blank. A machine with no graphics driver (a virtual machine, say) is
    // better with the whole window drawn through llvmpipe, slower but complete, than with no view; found by the release's
    // start-up check, which runs on llvmpipe.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<SwarfApp>().UsePlatformDetect()
        .With(new AvaloniaNativePlatformOptions { RenderingMode = [AvaloniaNativeRenderingMode.OpenGl, AvaloniaNativeRenderingMode.Software] })
        .With(new X11PlatformOptions { GlxRendererBlacklist = [] })
        .WithInterFont().LogToTextWriter(Console.Error, Avalonia.Logging.LogEventLevel.Warning);
}
