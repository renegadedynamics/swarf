using Anthropic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.Chat;
using Kerf.Swarf.State;
using Kerf.Swarf.Tests;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The chat panel (C21, roadmap step 11 part 4) through its controls, against the stand-in for the API: setting up
/// a key, and a conversation whose edits arrive on the open graph.</summary>
public sealed class ChatUiTests : IDisposable
{
    private readonly StandInApi _api = new();

    public void Dispose() => _api.Dispose();

    private (Window Window, MainView View) Open(IKeyStore keys)
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles())
        {
            KeyStore = keys,
            EnvironmentKey = () => null, // not this machine's own key
            ChatClient = key => new AnthropicClient { ApiKey = key, BaseUrl = _api.Url, MaxRetries = 0 },
        };
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    // Null until the control exists: the panel's controls appear once it's first laid out.
    private static T? Maybe<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static async Task Until(Func<bool> done)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!done())
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("It didn't happen.");
            }
        }
    }

    [AvaloniaFact]
    public async Task A_fault_as_the_panel_finishes_is_said_once_and_the_panel_comes_back_to_rest()
    {
        var keys = new MemoryKeyStore();
        keys.Save("sk-ant-test-key");
        // Claude adds a box after the first node, above the one the maker has selected: when it finishes, the selection
        // goes back to the maker's node, and that change is made to meet a fault.
        _api.Reply(StandInApi.Message("tool_use", """{"type":"tool_use","id":"toolu_1","name":"add","input":{"operation":"Box","after":"1"}}"""));
        _api.Reply(StandInApi.Message("end_turn", """{"type":"text","text":"Done."}"""));
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)) { Strict = false }, new FakeFiles())
        {
            KeyStore = keys,
            EnvironmentKey = () => null,
            ChatClient = key => new AnthropicClient { ApiKey = key, BaseUrl = _api.Url, MaxRetries = 0 },
        };
        var folder = Path.Combine(Path.GetTempPath(), "swarf-tests", Guid.NewGuid().ToString("N"));
        var log = new FileFaultLog(folder);
        view.UseFaultLog(log);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        try
        {
            view.Store.Dispatch(s => Commands.AddNode(s, Kerf.Swarf.Core.Operations.Registry.Default, "part.box"));
            view.Store.Dispatch(s => Commands.AddNode(s, Kerf.Swarf.Core.Operations.Registry.Default, "part.box"));
            var mine = view.Store.State.Graph.Nodes[1].Id;
            view.Store.Dispatch(s => Commands.Select(s, mine));
            view.Store.Changed += (before, after) =>
            {
                if (after.Selected == mine && before.Selected != mine)
                {
                    throw new InvalidOperationException("a seam made to throw");
                }
            };

            using (new FaultNet(view).Install(unobserved: false)) // only what this test does: FaultNetTests has why
            {
                Click(Find<Button>(view, "ChatToggle"));
                await Until(() => Maybe<TextBox>(view, "ChatInput")?.IsEffectivelyVisible == true);
                Find<TextBox>(view, "ChatInput").Text = "A box, please.";
                Click(Find<Button>(view, "ChatSend"));
                await Until(() => _api.Requests.Count == 2 && !view.Chat!.IsWorking);
                Dispatcher.UIThread.RunJobs();
            }

            // At rest: not working, ready for the next message. And said once, by the store, not again by the net (which
            // would write it a second time, in other words).
            Assert.False(view.Chat!.IsWorking);
            Assert.False(Find<DockPanel>(view, "ChatWorking").IsVisible);
            var written = File.ReadAllText(log.Path);
            Assert.Equal(1, written.Split("a seam made to throw").Length - 1);
            Assert.Contains("During: just after a change", written, StringComparison.Ordinal);
            Assert.Equal(3, view.Store.State.Graph.Nodes.Count); // Claude's box was made
        }
        finally
        {
            window.Close();
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [AvaloniaFact]
    public async Task The_key_can_be_changed_or_forgotten_in_the_panel()
    {
        var keys = new MemoryKeyStore();
        keys.Save("sk-ant-first");
        var (_, view) = Open(keys);
        Click(Find<Button>(view, "ChatToggle"));
        await Until(() => Maybe<TextBox>(view, "ChatInput")?.IsEffectivelyVisible == true);

        // Change, then cancel: the key and the conversation stay.
        Click(Find<Button>(view, "ChangeKey"));
        Assert.True(Find<Panel>(view, "ChatSetup").IsVisible);
        Click(Find<Button>(view, "CancelKey"));
        Assert.False(Find<Panel>(view, "ChatSetup").IsVisible);
        Assert.Equal("sk-ant-first", keys.Load());

        // Change, and keep a new one.
        Click(Find<Button>(view, "ChangeKey"));
        Find<TextBox>(view, "ApiKey").Text = "sk-ant-second";
        Click(Find<Button>(view, "SaveKey"));
        Assert.Equal("sk-ant-second", keys.Load());
        Assert.False(Find<Panel>(view, "ChatSetup").IsVisible);

        // Forget: the store is empty and the panel asks again.
        Click(Find<Button>(view, "ForgetKey"));
        Assert.Null(keys.Load());
        Assert.True(Find<Panel>(view, "ChatSetup").IsVisible);
    }

    [AvaloniaFact]
    public async Task With_no_key_the_panel_asks_for_one_and_keeps_it()
    {
        var keys = new MemoryKeyStore();
        var (_, view) = Open(keys);
        Click(Find<Button>(view, "ChatToggle"));
        await Until(() => Maybe<Panel>(view, "ChatSetup")?.IsVisible == true);

        Find<TextBox>(view, "ApiKey").Text = "not a key";
        Click(Find<Button>(view, "SaveKey"));
        Assert.Null(keys.Load());

        Find<TextBox>(view, "ApiKey").Text = "sk-ant-test-key";
        Click(Find<Button>(view, "SaveKey"));
        Assert.Equal("sk-ant-test-key", keys.Load());
        Assert.False(Find<Panel>(view, "ChatSetup").IsVisible);
        Assert.Contains("your key, kept only until Swarf closes", Find<TextBlock>(view, "ChatCost").Text);
    }

    [AvaloniaFact]
    public async Task A_message_builds_on_the_open_graph_and_the_panel_shows_what_happened()
    {
        var keys = new MemoryKeyStore();
        keys.Save("sk-ant-test-key");
        _api.Reply(StandInApi.Message("tool_use", """{"type":"tool_use","id":"toolu_1","name":"add","input":{"operation":"Box","arguments":{"length":"40 mm"},"name":"plate"}}"""));
        _api.Reply(StandInApi.Message("end_turn", """{"type":"text","text":"I made a **40 mm** plate."}"""));
        var (window, view) = Open(keys);
        Click(Find<Button>(view, "ChatToggle"));
        await Until(() => Maybe<TextBox>(view, "ChatInput")?.IsEffectivelyVisible == true);

        var input = Find<TextBox>(view, "ChatInput");
        input.Focus();
        input.Text = "A plate 40 mm long, please.";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Until(() => !view.Chat!.IsWorking && _api.Requests.Count == 2);
        await Until(() => view.Store.Idle.IsCompleted);

        var node = Assert.Single(view.Store.State.Graph.Nodes);
        Assert.True(node.ByAssistant);
        Assert.Equal(node.Id, view.Store.State.Selected); // nothing was selected, so the node Claude made is
        Assert.False(Find<DockPanel>(view, "ChatWorking").IsVisible);
        var lines = view.Chat!.GetVisualDescendants().OfType<Control>().Where(c => c.Tag is string).Select(c => (string)c.Tag!).ToList();
        Assert.Equal(["Mine", "Tool", "Said"], lines);
        Assert.Contains(view.Chat!.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "I made a 40 mm plate."); // without the Markdown marks
        Assert.StartsWith("About $0.01 so far", Find<TextBlock>(view, "ChatCost").Text);
    }

    [AvaloniaFact]
    public async Task While_Claude_works_a_spinner_says_what_it_is_doing_and_the_selection_follows_its_edits()
    {
        var keys = new MemoryKeyStore();
        keys.Save("sk-ant-test-key");
        _api.Reply(StandInApi.Message("tool_use", """{"type":"tool_use","id":"toolu_1","name":"add","input":{"operation":"Box","name":"plate"}}"""));
        _api.Reply(StandInApi.Message("end_turn", """{"type":"text","text":"Done."}"""));
        var (window, view) = Open(keys);
        await view.OpenExampleAsync(Examples.SketchedLink(), "Sketched link example");
        var first = view.Store.State.Graph.Nodes[0].Id;
        view.Store.Dispatch(s => Commands.Select(s, first));
        Click(Find<Button>(view, "ChatToggle"));
        await Until(() => Maybe<TextBox>(view, "ChatInput")?.IsEffectivelyVisible == true);
        Assert.True(Find<ToggleButton>(view, "ChatWeb").IsChecked); // the web is on by default

        var held = new SemaphoreSlim(0);
        _api.Held = held;
        var input = Find<TextBox>(view, "ChatInput");
        input.Focus();
        input.Text = "Add a plate at the end.";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Until(() => Find<DockPanel>(view, "ChatWorking").IsVisible && _api.Requests.Count == 1);
        Assert.Equal("Claude is thinking…", Find<TextBlock>(view, "ChatStatus").Text);
        Dispatcher.UIThread.RunJobs();
        using (var frame = window.CaptureRenderedFrame()!)
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, "chat-working.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }

        held.Release(2);
        await Until(() => !view.Chat!.IsWorking);
        await Until(() => view.Store.Idle.IsCompleted);

        // The plate went in below the selected first node, so it's what's selected at the end.
        Assert.Equal("plate", view.Store.State.SelectedNode?.Name);
        Assert.False(Find<DockPanel>(view, "ChatWorking").IsVisible);
    }

    [AvaloniaFact]
    public async Task Attached_files_wait_above_the_box_and_go_with_the_next_message()
    {
        var keys = new MemoryKeyStore();
        keys.Save("sk-ant-test-key");
        _api.Reply(StandInApi.Message("end_turn", """{"type":"text","text":"I see a datasheet."}"""));
        var (window, view) = Open(keys);
        Click(Find<Button>(view, "ChatToggle"));
        await Until(() => Maybe<TextBox>(view, "ChatInput")?.IsEffectivelyVisible == true);

        view.Chat!.Attach("notes.docx", [0x50, 0x4B, 0x03, 0x04]); // a Word file: a zip
        Assert.True(Find<TextBlock>(view, "ChatAttachProblem").IsVisible); // said, not sent
        view.Chat!.Attach("datasheet.pdf", "%PDF-1.4 %%EOF"u8.ToArray());
        Assert.False(Find<TextBlock>(view, "ChatAttachProblem").IsVisible);
        Assert.Single(view.Chat!.Attachments);
        Assert.True(Find<WrapPanel>(view, "ChatAttachments").IsVisible);

        var input = Find<TextBox>(view, "ChatInput");
        input.Focus();
        input.Text = "What size is this motor?";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Until(() => !view.Chat!.IsWorking && _api.Requests.Count == 1);

        var content = _api.Requests[0]["messages"]![0]!["content"]!.AsArray();
        Assert.Equal(["document", "text"], content.Select(b => (string?)b!["type"]));
        Assert.Empty(view.Chat!.Attachments);
        Assert.False(Find<WrapPanel>(view, "ChatAttachments").IsVisible);
    }

    [AvaloniaFact]
    public async Task The_showcase_builds_the_link_for_real_from_a_recording()
    {
        var (_, view) = Open(new MemoryKeyStore());
        var playing = view.ShowcaseAsync(TimeSpan.Zero);
        await Until(() => playing.IsCompleted);
        await playing;
        await Until(() => view.Store.Idle.IsCompleted);
        var s = view.Store.State;
        var result = Assert.IsType<Kerf.Swarf.Core.Values.PartValue>(s.ResultOf(s.Graph.Nodes[^1].Id)).Part;
        // 50 mm between centres, 16 mm wide, two 6 mm holes, 4 mm thick: as a fresh Claude built it in the trial.
        Assert.Equal((50 * 16 + Math.PI * 64 - 2 * Math.PI * 9) * 4, result.Volume, 3);
        Assert.Empty(_api.Requests); // no API calls: it's a recording
        Assert.All(s.Graph.Nodes, r => Assert.True(r.ByAssistant));
    }

    [AvaloniaFact]
    public async Task The_showcase_while_a_rule_for_picks_is_being_found_finds_it_first_then_starts_anew_as_asked()
    {
        // A box, and a fillet choosing its edges: one picked, its rule found by a background search that never answers.
        var (_, view) = Open(new MemoryKeyStore());
        view.Model.Choosing.Finder.Suggest = (_, _, _) => new TaskCompletionSource<IReadOnlyList<Kerf.Swarf.Core.Selection.SelectorSteps>>().Task;
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        await Until(() => view.Store.Idle.IsCompleted);
        view.Store.Dispatch(s => Choose.Added(s, Commands.AddNode(s, registry, "op.fillet"), registry));
        await Until(() => view.Store.Idle.IsCompleted);
        var box = view.Store.State.Graph.Nodes[0].Id;
        var fillet = view.Store.State.Choosing!.Node;
        view.Store.Dispatch(s => Choose.Click(s, new Kerf.Swarf.Scene.ElementRef(box.Value, Kerf.Swarf.Scene.ElementKind.Edge, 0)));
        Assert.True(Choose.Pending(view.Store.State));
        var document = view.Store.State.Document;
        var seen = new List<AppState>();
        view.Store.Changed += (_, after) => seen.Add(after);

        // Asked first, as of any unsaved change; discarded: the picks' rule kept first, in the document as it was.
        var playing = view.ShowcaseAsync(TimeSpan.Zero);
        await Until(() => view.GetVisualDescendants().OfType<Button>().Any(b => Equals(b.Content, "Discard") && b.IsEffectivelyVisible));
        Assert.Empty(seen);
        Click(view.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "Discard") && b.IsEffectivelyVisible));
        await Until(() => playing.IsCompleted);
        await playing;
        var settled = seen[0];
        Assert.Same(document, settled.Document);
        Assert.False(Choose.Pending(settled));
        Assert.NotNull(Assert.IsType<Kerf.Swarf.Core.Graphs.Selector>(settled.Graph[fillet].Arguments["edges"]).Steps);
        Assert.NotSame(document, view.Store.State.Document);
        Assert.Null(view.Store.State.Graph.Find(fillet));
        Assert.All(view.Store.State.Graph.Nodes, r => Assert.True(r.ByAssistant)); // the showcase's link, built anew
    }

    /// <summary>
    /// A real conversation through the panel, with Opus 5.5 and the key in the environment: opt-in, as it costs a little
    /// (about ten cents), with SWARF_LIVE_CLAUDE=1. Headless: nothing on screen. Saves a screenshot.
    /// </summary>
    [AvaloniaFact]
    public async Task Live_a_real_conversation_through_the_panel()
    {
        if (Environment.GetEnvironmentVariable("SWARF_LIVE_CLAUDE") != "1" || ApiKeys.FromEnvironment() is not { } key)
        {
            Assert.Skip("Set SWARF_LIVE_CLAUDE=1, with ANTHROPIC_API_KEY, to talk to Claude for real (it costs about ten cents).");
            return;
        }

        var keys = new MemoryKeyStore();
        keys.Save(key);
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles()) { KeyStore = keys, EnvironmentKey = () => null };
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        Click(Find<Button>(view, "ChatToggle"));
        await Until(() => Maybe<TextBox>(view, "ChatInput")?.IsEffectivelyVisible == true);
        var input = Find<TextBox>(view, "ChatInput");
        input.Focus();
        input.Text = "Make a 30 mm cube with its top edges rounded to 3 mm.";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        var deadline = DateTime.UtcNow.AddMinutes(5);
        while (!view.Chat!.IsWorking && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        while (view.Chat!.IsWorking && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        await Until(() => view.Store.Idle.IsCompleted);
        var s = view.Store.State;
        var part = Assert.IsType<Kerf.Swarf.Core.Values.PartValue>(s.ResultOf(s.Graph.Nodes[^1].Id)).Part;
        // A 30 mm cube less its four rounded top edges: between the cube and the cube less a 3 mm skin.
        Assert.InRange(part.Volume, 26000, 27000);
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame()!;
        var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(folder);
        frame.Save(Path.Combine(folder, "chat-live.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    /// <summary>Screenshots of the panel, light and dark, mid-conversation (in the tests' screenshots folder).</summary>
    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Screenshots(string theme)
    {
        Application.Current!.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var keys = new MemoryKeyStore();
            keys.Save("sk-ant-test-key");
            var (window, view) = Open(keys);
            await view.OpenExampleAsync(Examples.SketchedLink(), "Sketched link example");
            Click(Find<Button>(view, "ChatToggle"));
            await Until(() => Maybe<TextBox>(view, "ChatInput")?.IsEffectivelyVisible == true);
            view.Chat!.ShowMine("Make the link's holes 8 mm across.");
            view.Chat!.Show(new ChatEvent.Web("Searched the web: M8 clearance hole size"));
            view.Chat!.Show(new ChatEvent.Said("I'll change the hole's radius to 4 mm."));
            view.Chat!.Show(new ChatEvent.UsedTool("set", "{}", new ToolOutcome("Changed 5 [yours, not yet looked over]: Circle: 4 mm -> sketch, 50.27 mm²")));
            view.Chat!.Show(new ChatEvent.Said("Done: both holes are now 8 mm across, and Swarf shows no errors."));
            view.Chat!.Show(new ChatEvent.Cost(0.04m, "Opus 5.5"));
            Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame()!;
            var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, $"chat-{theme}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }
}
