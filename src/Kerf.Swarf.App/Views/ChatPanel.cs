using Anthropic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Assist;
using Kerf.Swarf.Chat;
using Kerf.Swarf.State;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// Claude in Swarf (C21, roadmap step 11 part 4): a conversation beside the graph, using the maker's own API key. Claude
/// works through the assistant tools on the open graph, so its nodes appear as it adds them, each undoable and marked
/// until the maker accepts them. The panel shows what Claude says, each tool it uses (and the pictures it looks at), and
/// the conversation's estimated cost; a refusal or a failure is said in words, in its colour.
/// </summary>
public sealed class ChatPanel : UserControl
{
    private readonly AppStore _store;
    private readonly Func<IKeyStore> _keys;
    private readonly Func<string, AnthropicClient> _client;
    private readonly Func<string?> _environment;
    private readonly Func<IPreferences?>? _preferences;
    private readonly StackPanel _messages = new() { Spacing = Tokens.SpaceS, Margin = new Thickness(Tokens.SpaceM) };
    private readonly ScrollViewer _scroll;
    private readonly TextBlock _cost = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
    private readonly StackPanel _keyActions;
    private readonly TextBox _input;
    private readonly Button _send, _stop;
    private readonly ComboBox _model;
    private readonly ToggleButton _web;
    private readonly Control _spinner = Icons.Create(Icons.LoaderCircle, 14, Tokens.Accent);
    private readonly TextBlock _status = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
    // Pictures and PDFs to go with the next message (owner, 16 November 2026), shown above the box until sent.
    private readonly List<Attachment> _attachments = [];
    private readonly WrapPanel _attached = new() { Name = "ChatAttachments", IsVisible = false };
    private readonly TextBlock _attachProblem = Ui.Text("", Tokens.TextSmall, Tokens.Error);
    private readonly DockPanel _working = new() { Margin = new Thickness(Tokens.SpaceM, 0, Tokens.SpaceM, 0), IsVisible = false, Name = "ChatWorking" };
    private DispatcherTimer? _spinning;
    private readonly Panel _setup = new StackPanel { Spacing = Tokens.SpaceS, Margin = new Thickness(Tokens.SpaceM), Name = "ChatSetup" };
    private readonly DockPanel _chat = new();
    private Conversation? _conversation;
    private string? _key;
    private CancellationTokenSource? _running;

    /// <param name="store">The app's store: the open graph.</param>
    /// <param name="keys">Where the maker's key is kept (the desktop's credential store, or memory).</param>
    /// <param name="client">Makes the API client for a key (tests point it at a stand-in server).</param>
    /// <param name="environment">ANTHROPIC_API_KEY from the environment, used when no key is stored (tests give none).</param>
    public ChatPanel(AppStore store, Func<IKeyStore> keys, Func<string, AnthropicClient>? client = null, Func<string?>? environment = null,
                     Func<IPreferences?>? preferences = null)
    {
        _store = store;
        _preferences = preferences;
        _keys = keys;
        _environment = environment ?? ApiKeys.FromEnvironment;
        _client = client ?? (key => new AnthropicClient { ApiKey = key });

        _model = new ComboBox
        {
            ItemsSource = ChatModel.All.Select(m => m.Label).ToList(), SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch, Name = "ChatModel",
        }.Named("Claude's model");
        _model.SelectionChanged += (_, _) =>
        {
            if (_conversation is not null && _model.SelectedIndex >= 0)
            {
                _conversation.Model = ChatModel.All[_model.SelectedIndex];
            }
        };
        _cost.Name = "ChatCost";
        _cost.TextWrapping = TextWrapping.Wrap;
        var title = new DockPanel();
        var fresh = Ui.IconButton(Icons.FilePlus, "New conversation", NewConversation, "NewConversation");
        DockPanel.SetDock(fresh, Dock.Right);
        title.Children.Add(fresh);
        // The web: Anthropic's own search and page reading, which it runs. On by default (owner, 16 November 2026).
        _web = new ToggleButton
        {
            Content = Icons.Create(Icons.Globe, 16, Tokens.Text), IsChecked = true, Name = "ChatWeb", Padding = new Thickness(6), Margin = new Thickness(0, 0, Tokens.SpaceXs, 0),
            Background = Brushes.Transparent, CornerRadius = new CornerRadius(Tokens.RadiusS),
        }.Named("Search the web"); // shown only as a globe: whether it may is its toggle's state, and its tooltip says more
        ToolTip.SetTip(_web, WebTip(true));
        _web.IsCheckedChanged += (_, _) =>
        {
            var on = _web.IsChecked == true;
            ToolTip.SetTip(_web, WebTip(on));
            if (_conversation is not null)
            {
                _conversation.Web = on;
            }
        };
        DockPanel.SetDock(_web, Dock.Right);
        title.Children.Add(_web);
        title.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS,
            Children = { Icons.Create(Icons.Sparkles, 16, Tokens.Accent), Ui.Text("Claude", Tokens.TextTitle, weight: FontWeight.SemiBold) },
        });
        // The key: changed or forgotten here (release-0.1.0.md, B4), where before it could only be removed from the
        // system's credential store by hand.
        var change = Ui.Button("Change key", () => ShowSetup(cancellable: true));
        change.Name = "ChangeKey";
        var forget = Ui.Button("Forget key", ForgetKey);
        forget.Name = "ForgetKey";
        _keyActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { change, forget } };
        var header = new StackPanel
        {
            Spacing = Tokens.SpaceXs, Margin = new Thickness(Tokens.SpaceM, Tokens.SpaceS, Tokens.SpaceM, Tokens.SpaceS), Children = { title, _model, _cost, _keyActions },
        };

        _input = new TextBox
        {
            PlaceholderText = "Ask Claude to design or change something…", TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 60, MaxHeight = 160, Name = "ChatInput",
        }.Named("Your message to Claude");
        // Enter sends; Shift+Enter starts a new line.
        _input.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                e.Handled = true;
                Send();
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _send = Ui.Button("Send", Send, accent: true);
        _send.Name = "ChatSend";
        _stop = Ui.Button("Stop", () => _running?.Cancel());
        _stop.Name = "ChatStop";
        _stop.IsVisible = false;
        var attach = Ui.IconButton(Icons.Paperclip, "Attach a picture or a PDF", () => Ui.Observe(PickAttachments()), "ChatAttach", help: "a photo of the object, a drawing, a datasheet");
        var buttons = new DockPanel { Children = { attach, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, HorizontalAlignment = HorizontalAlignment.Right, Children = { _stop, _send } } } };
        DockPanel.SetDock(attach, Dock.Left);
        _attachProblem.TextWrapping = TextWrapping.Wrap;
        _attachProblem.IsVisible = false;
        _attachProblem.Name = "ChatAttachProblem";
        var input = new StackPanel { Spacing = Tokens.SpaceXs, Margin = new Thickness(Tokens.SpaceM), Children = { _attached, _attachProblem, _input, buttons } };

        // Pictures and PDFs dropped on the panel, or a picture pasted into the box, are attached too.
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (e.DataTransfer.TryGetFiles() is { } files)
            {
                e.Handled = true;
                Ui.Observe(AttachFiles(files));
            }
        });
        _input.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (Ui.IsPaste(e))
            {
                Ui.Observe(PasteAttachment()); // the box pastes any text itself
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        // A spinner and what Claude is doing, while it works.
        _spinner.RenderTransform = new RotateTransform();
        _spinner.Margin = new Thickness(0, 0, Tokens.SpaceS, 0);
        _spinner.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(_spinner, Dock.Left);
        _status.Name = "ChatStatus";
        _status.VerticalAlignment = VerticalAlignment.Center;
        _working.Children.Add(_spinner);
        _working.Children.Add(_status);
        DockPanel.SetDock(_working, Dock.Bottom);

        _scroll = new ScrollViewer { Content = _messages, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(input, Dock.Bottom);
        _chat.Children.Add(header);
        _chat.Children.Add(input);
        _chat.Children.Add(_working);
        _chat.Children.Add(_scroll);

        Content = new Border
        {
            Child = new Panel { Children = { _chat, _setup } },
            BorderThickness = new Thickness(1, 0, 0, 0),
            Width = 400,
        }.Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Border);
        Name = "ChatPanel";
    }

    /// <summary>Shown or hidden by the main view; finds the maker's key when first shown.</summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible && _conversation is null)
        {
            Start();
        }
    }

    /// <summary>The conversation's events, as the panel shows them (for the showcase too).</summary>
    public void Show(ChatEvent e)
    {
        switch (e)
        {
            case ChatEvent.Said said:
                Add(Wrapped(Plain(said.Text), Tokens.Text), "Said");
                // Heard as it arrives, wherever the focus is: by its first sentence, which says what the reply is (C26).
                Announcer.Say(this, $"Claude: {FirstSentence(Plain(said.Text))}");
                break;
            case ChatEvent.UsedTool used:
                AddTool(used);
                break;
            case ChatEvent.Web web:
                AddLine(Icons.Globe, web.Text, Tokens.Muted, "Web");
                break;
            case ChatEvent.Busy busy:
                _status.Text = busy.Text;
                break;
            case ChatEvent.Cost cost:
                _cost.Text = $"About ${cost.Total:0.00} so far, at {cost.Model}'s list prices (an estimate from the API's usage figures).";
                break;
            case ChatEvent.Note note:
                Add(Wrapped(note.Text, Tokens.Muted, Tokens.TextSmall), "Note");
                break;
            case ChatEvent.Declined declined:
                Add(Wrapped(declined.Text, Tokens.Warning), "Declined");
                Announcer.Say(this, declined.Text);
                break;
            case ChatEvent.Failed failed:
                Add(Wrapped(failed.Text, Tokens.Error), "Failed");
                Announcer.Say(this, failed.Text, urgent: true);
                break;
        }
    }

    // A reply's first sentence, to be heard as it comes; the whole is in the panel to read on.
    private static string FirstSentence(string text)
    {
        var line = text.Trim().Split('\n', 2)[0];
        var end = line.IndexOf(". ", StringComparison.Ordinal);
        return end > 0 ? line[..(end + 1)] : line;
    }

    /// <summary>Shows the maker's message (the showcase shows its recorded ones this way).</summary>
    public void ShowMine(string text, IReadOnlyList<Attachment>? attachments = null)
    {
        var content = new StackPanel { Spacing = Tokens.SpaceXs };
        if (attachments is { Count: > 0 })
        {
            var shown = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            foreach (var a in attachments)
            {
                shown.Children.Add(Preview(a, 96));
            }

            content.Children.Add(shown);
        }

        content.Children.Add(Wrapped(text, Tokens.Text));
        var bubble = new Border
        {
            Child = content, Padding = new Thickness(Tokens.SpaceS, Tokens.SpaceXs), CornerRadius = new CornerRadius(Tokens.RadiusM),
            HorizontalAlignment = HorizontalAlignment.Right, MaxWidth = 320,
        }.Token(Border.BackgroundProperty, Tokens.Selected);
        Add(bubble, "Mine");
    }

    private void Start()
    {
        var (key, from) = ApiKeys.Find(_keys(), _environment);
        _key = key;
        _setup.IsVisible = key is null;
        _chat.IsVisible = key is not null;
        if (key is null)
        {
            ShowSetup();
            return;
        }

        _conversation = new Conversation(Workspace(), _client(key))
        {
            Model = ChatModel.All[Math.Max(0, _model.SelectedIndex)], Web = _web.IsChecked == true,
        };
        // Raised on the conversation's thread: posted to the panel's own dispatcher (never Dispatcher.UIThread looked up off
        // the UI thread; see MainView.PostingHere).
        _conversation.Happened += e => Dispatcher.Post(() => Show(e));
        _cost.Text = $"Using {from}. Each message is paid for by use; the cost so far shows here.";
    }

    /// <summary>Forgets the stored key and asks for one again; a key from the environment can't be forgotten here, so
    /// the panel says it's still in use and where it comes from.</summary>
    private void ForgetKey()
    {
        _running?.Cancel();
        _keys().Forget();
        _conversation = null;
        Start();
        if (_key is not null)
        {
            _cost.Text = "The stored key is forgotten, but ANTHROPIC_API_KEY is set in the environment, so Claude still uses that. " +
                         "Remove it there, and restart Swarf, to stop.";
        }
    }

    private void ShowSetup(bool cancellable = false)
    {
        _setup.IsVisible = true;
        _chat.IsVisible = false;
        _setup.Children.Clear();
        var store = _keys();
        _setup.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS,
            Children = { Icons.Create(Icons.Sparkles, 16, Tokens.Accent), Ui.Text("Claude in Swarf", Tokens.TextTitle, weight: FontWeight.SemiBold) },
        });
        _setup.Children.Add(Wrapped("Claude can design and change the open graph with you: its nodes appear as it adds them, each one undoable, marked until you accept them.", Tokens.Text));
        _setup.Children.Add(Wrapped("It uses your own Anthropic API key, and each message is paid for by use (the panel shows the cost as it goes). Make a key at console.anthropic.com.", Tokens.Muted, Tokens.TextSmall));
        var box = new TextBox { PasswordChar = '•', PlaceholderText = "sk-ant-…", Name = "ApiKey" }.Named("Your Anthropic API key");
        var problem = Wrapped("", Tokens.Error, Tokens.TextSmall);
        problem.IsVisible = false;
        var save = Ui.Button("Keep it and start", () =>
        {
            var key = box.Text?.Trim() ?? "";
            if (!key.StartsWith("sk-ant-", StringComparison.Ordinal))
            {
                (problem.Text, problem.IsVisible) = ("That doesn't look like an Anthropic API key (they start sk-ant-).", true);
                return;
            }

            try
            {
                store.Save(key);
                box.Text = "";
                Start();
            }
            catch (IOException e)
            {
                (problem.Text, problem.IsVisible) = (e.Message, true);
            }
        }, accent: true);
        save.Name = "SaveKey";
        _setup.Children.Add(box);
        _setup.Children.Add(problem);
        if (cancellable)
        {
            // Changing a key: the old one stays until a new one is kept.
            var cancel = Ui.Button("Cancel", () => (_setup.IsVisible, _chat.IsVisible) = (false, true));
            cancel.Name = "CancelKey";
            _setup.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { save, cancel } });
        }
        else
        {
            _setup.Children.Add(save);
        }

        _setup.Children.Add(Wrapped($"It's kept {store.Where}, never in a graph.", Tokens.Muted, Tokens.TextSmall));
    }

    private void Send()
    {
        var text = _input.Text?.Trim() ?? "";
        if (text.Length == 0 && _attachments.Count > 0)
        {
            text = "Here's what I've attached.";
        }

        if (text.Length == 0 || _conversation is null || _running is not null)
        {
            return;
        }

        _input.Text = "";
        var attachments = _attachments.ToList();
        ClearAttachments();
        ShowMine(text, attachments);
        var running = new CancellationTokenSource();
        _running = running;
        Working(true);
        var conversation = _conversation;
        // The selection follows Claude's edits, so the maker watches it build; where it ends up is decided at the end.
        var following = new FollowingWorkspace(Workspace());
        Ui.Observe(Task.Run(async () =>
        {
            try
            {
                await conversation.Send(text, running.Token, following, attachments).ConfigureAwait(false);
            }
            finally
            {
                Dispatcher.Post(() =>
                {
                    try
                    {
                        Finish(following);
                    }
                    finally
                    {
                        _running = null;
                        running.Dispose();
                        Working(false);
                    }
                });
            }
        }));
    }

    // Leaves the selection where the maker expects it once Claude has finished. A fault in Swarf there has been said
    // already, by the store (StoreWorkspace throws it on only for a tool's reply): it isn't said a second time, and the
    // panel comes back to rest whatever happened.
    private static void Finish(FollowingWorkspace following)
    {
        try
        {
            following.Finish();
        }
        catch (SwarfFaultException)
        {
            // Said once, in the banner; the selection is left where it was.
        }
    }

    // ----- Attachments

    /// <summary>Attaches files to the next message: pictures and PDFs, each checked; a problem is said, not hidden.</summary>
    public void Attach(string name, byte[] data)
    {
        var (attachment, problem) = Attachment.From(name, data);
        (_attachProblem.Text, _attachProblem.IsVisible) = (problem ?? "", problem is not null);
        if (attachment is null)
        {
            return;
        }

        _attachments.Add(attachment);
        var chip = new DockPanel { Margin = new Thickness(0, 0, Tokens.SpaceXs, Tokens.SpaceXs) };
        var remove = Ui.IconButton(Icons.X, $"Don't send {name}", () =>
        {
            _attachments.Remove(attachment);
            _attached.Children.Remove(chip);
            _attached.IsVisible = _attachments.Count > 0;
        });
        DockPanel.SetDock(remove, Dock.Right);
        remove.VerticalAlignment = VerticalAlignment.Top;
        chip.Children.Add(remove);
        chip.Children.Add(Preview(attachment, 64));
        _attached.Children.Add(chip);
        _attached.IsVisible = true;
    }

    /// <summary>The attachments waiting to be sent (for tests).</summary>
    public IReadOnlyList<Attachment> Attachments => _attachments;

    private void ClearAttachments()
    {
        _attachments.Clear();
        _attached.Children.Clear();
        _attached.IsVisible = false;
        _attachProblem.IsVisible = false;
    }

    // A picture as a thumbnail; a PDF as its name.
    private static Control Preview(Attachment a, double size)
    {
        if (!a.IsPdf)
        {
            try
            {
                using var stream = new MemoryStream(a.Data);
                var image = new Image { Source = new Bitmap(stream), MaxWidth = size, MaxHeight = size, Margin = new Thickness(2) };
                ToolTip.SetTip(image, a.Name);
                return image;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException)
            {
                // A picture Avalonia can't show (WebP, say) is still sent: Claude can read it. Shown by name.
            }
        }

        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(2),
            Children = { Icons.Create(a.IsPdf ? Icons.FileText : Icons.Paperclip, 14, Tokens.Muted), Ui.Text(a.Name, Tokens.TextSmall, Tokens.Muted) },
        };
    }

    private async Task PickAttachments()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
        {
            return;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Attach pictures or PDFs for Claude", AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Pictures and PDFs") { Patterns = ["*.jpg", "*.jpeg", "*.png", "*.gif", "*.webp", "*.pdf"] },
                FilePickerFileTypes.All,
            ],
        });
        await AttachFiles(files);
    }

    private async Task AttachFiles(IEnumerable<IStorageItem> items)
    {
        foreach (var file in items.OfType<IStorageFile>())
        {
            await using var stream = await file.OpenReadAsync();
            using var bytes = new MemoryStream();
            await stream.CopyToAsync(bytes);
            Attach(file.Name, bytes.ToArray());
        }
    }

    // A picture on the clipboard (a screenshot, say), or files copied in a file manager.
    private async Task PasteAttachment()
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        if (await clipboard.TryGetFilesAsync() is { Length: > 0 } files)
        {
            await AttachFiles(files);
        }
        else if (await clipboard.TryGetBitmapAsync() is { } bitmap)
        {
            using var png = new MemoryStream();
            bitmap.Save(png, new PngBitmapEncoderOptions());
            Attach("Pasted picture.png", png.ToArray());
        }
    }

    /// <summary>
    /// Plays the showcase: a real conversation, recorded, in which Claude designs a link. Its tool calls run again on the
    /// open graph (so the nodes and pictures are real); its words are the recording's. Said plainly to be a recording.
    /// </summary>
    public async Task PlayShowcase(TimeSpan pause)
    {
        if (_running is not null)
        {
            return;
        }

        string json;
        using (var stream = typeof(ChatPanel).Assembly.GetManifestResourceStream("Swarf.Showcase.Link.json")
                            ?? throw new InvalidOperationException("The showcase recording isn't embedded."))
        using (var reader = new StreamReader(stream))
        {
            json = await reader.ReadToEndAsync();
        }

        var steps = Kerf.Swarf.Chat.Showcase.Read(json);
        _messages.Children.Clear();
        _setup.IsVisible = false;
        _chat.IsVisible = true;
        _cost.Text = "A recording of a real conversation with Opus 5.5 (it cost $0.13). Claude's words are as recorded; its edits run again here, for real.";
        Show(new ChatEvent.Note("This is a recording, not a live conversation: no key is used and nothing is paid for."));
        var running = new CancellationTokenSource();
        _running = running;
        Working(true);
        _status.Text = "Playing the recording…";
        var workspace = new FollowingWorkspace(Workspace());
        try
        {
            await Task.Run(() => Kerf.Swarf.Chat.Showcase.Play(steps, workspace,
                text => Dispatcher.Post(() => ShowMine(text)),
                e => Dispatcher.Post(() => Show(e)), pause, running.Token));
        }
        catch (OperationCanceledException)
        {
            Show(new ChatEvent.Note("Stopped."));
        }
        finally
        {
            try
            {
                Finish(workspace);
            }
            finally
            {
                _running = null;
                running.Dispose();
                Working(false);
            }
        }
    }

    // The open graph, changed on the UI thread (the assistant works on another), with the app's preferences, where the
    // maker's own rows are kept.
    private StoreWorkspace Workspace() => new(_store, action => Dispatcher.Invoke(action), _preferences);

    private static string WebTip(bool on) => on
        ? "Claude may search the web and read pages, for real-world sizes (Anthropic runs these; a search costs about a cent). Click to turn it off."
        : "Claude can't use the web. Click to let it search and read pages.";

    // Turns the spinner while Claude works; stopped when it's done. A timer, not a looping Animation: Avalonia refuses to
    // run one of those as a task (Animation.RunAsync throws for an endless one), which, unwatched, it did in silence, and
    // the spinner never turned.
    private void Spin(bool on)
    {
        _spinning?.Stop();
        _spinning = null;
        if (!on || _spinner.RenderTransform is not RotateTransform turn)
        {
            return;
        }

        _spinning = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (_, _) => turn.Angle = (turn.Angle + 12) % 360);
        _spinning.Start();
    }

    /// <summary>Whether a message is being worked on (for tests and the showcase).</summary>
    public bool IsWorking => _running is not null;

    private void Working(bool working)
    {
        _send.IsVisible = !working;
        _stop.IsVisible = working;
        _input.IsEnabled = !working;
        _working.IsVisible = working;
        Spin(working);
        if (working && string.IsNullOrEmpty(_status.Text))
        {
            _status.Text = "Claude is thinking…";
        }
        else if (!working)
        {
            _status.Text = "";
        }
        if (!working)
        {
            _input.Focus();
        }
    }

    private void NewConversation()
    {
        if (_running is not null)
        {
            return;
        }

        _conversation?.Clear();
        _messages.Children.Clear();
        _cost.Text = "";
    }

    // One muted line with an icon: a web search, a page read.
    private void AddLine(string icon, string text, string colour, string kind)
    {
        var line = new DockPanel();
        var mark = Icons.Create(icon, 12, colour);
        mark.Margin = new Thickness(0, 2, Tokens.SpaceXs, 0);
        mark.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(mark, Dock.Left);
        line.Children.Add(mark);
        line.Children.Add(Wrapped(text, colour, Tokens.TextSmall));
        Add(line, kind);
    }

    private void AddTool(ChatEvent.UsedTool used)
    {
        // The graph shows which nodes are the assistant's, so the panel leaves that note out.
        var first = used.Outcome.Text.Split('\n')[0].Replace(" [yours, not yet looked over]", "", StringComparison.Ordinal);
        var line = new DockPanel();
        var mark = Icons.Create(Icons.Sparkles, 12, used.Outcome.IsError ? Tokens.Error : Tokens.Muted);
        mark.Margin = new Thickness(0, 2, Tokens.SpaceXs, 0);
        mark.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(mark, Dock.Left);
        line.Children.Add(mark);
        line.Children.Add(Wrapped($"{used.Name}: {first}", used.Outcome.IsError ? Tokens.Error : Tokens.Muted, Tokens.TextSmall));
        ToolTip.SetTip(line, used.Outcome.Text);
        var panel = new StackPanel { Spacing = Tokens.SpaceXs, Children = { line } };
        if (used.Outcome.Picture is { } png)
        {
            using var stream = new MemoryStream(png);
            panel.Children.Add(new Image { Source = new Bitmap(stream), Width = 240, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(18, 0, 0, 0) });
        }

        Add(panel, "Tool");
    }

    private void Add(Control control, string kind)
    {
        control.Tag = kind; // for tests: what each line is
        _messages.Children.Add(control);
        _scroll.ScrollToEnd();
    }

    private static TextBlock Wrapped(string text, string colour, double size = Tokens.TextBody)
    {
        var block = Ui.Text(text, size, colour);
        block.TextWrapping = TextWrapping.Wrap;
        return block;
    }

    // Claude writes a little Markdown; shown as plain text, without the marks that would only clutter it.
    private static string Plain(string text) => text.Replace("**", "", StringComparison.Ordinal).Replace("`", "", StringComparison.Ordinal);
}
