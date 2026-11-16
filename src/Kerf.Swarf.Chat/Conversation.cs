using System.Text.Json;
using Anthropic;
using Anthropic.Models.Beta.Messages;
using Kerf.Swarf.Assist;

namespace Kerf.Swarf.Chat;

/// <summary>Something the panel shows as a conversation goes on.</summary>
public abstract record ChatEvent
{
    /// <summary>Claude said something.</summary>
    public sealed record Said(string Text) : ChatEvent;

    /// <summary>Claude used a tool on the sheet.</summary>
    public sealed record UsedTool(string Name, string Input, ToolOutcome Outcome) : ChatEvent;

    /// <summary>Claude searched the web or read a page (Anthropic runs these, not Swarf).</summary>
    public sealed record Web(string Text) : ChatEvent;

    /// <summary>What Claude is doing now, for the panel's spinner: thinking, or using a tool.</summary>
    public sealed record Busy(string Text) : ChatEvent;

    /// <summary>The conversation's estimated cost so far, after a response.</summary>
    public sealed record Cost(decimal Total, string Model) : ChatEvent;

    /// <summary>Worth saying, but not Claude's words: a reply cut short, a model whose price isn't known.</summary>
    public sealed record Note(string Text) : ChatEvent;

    /// <summary>Claude declined.</summary>
    public sealed record Declined(string Text) : ChatEvent;

    /// <summary>The request failed: the key refused, the network, the service.</summary>
    public sealed record Failed(string Text) : ChatEvent;
}

/// <summary>
/// A conversation with Claude about the sheet open in Swarf (C21, roadmap step 11 part 4), using the maker's own API key:
/// each message runs Claude's turns until it's done, using the assistant tools on the sheet, so its edits appear as it
/// makes them, undoable and marked. The cost so far is worked out from the API's usage at list prices.
/// </summary>
public sealed class Conversation(IWorkspace workspace, AnthropicClient client)
{
    // Enough turns for a sizeable design; a conversation going round longer than this is stopped, saying so.
    private const int MaxTurns = 60;

    public const string Instructions = McpTools.Instructions + """


        You are working in Swarf's own chat panel, beside the sheet: the maker watches your rows appear as you add them.
        Keep your messages short and plain. Before building, say in a sentence what you'll make; after, say what you made,
        naming the rows that matter, and any warning Swarf gave. Look at a picture of the result before you say it's done.
        If the maker refers to "this" or "these", use `selection` to see what they've selected and picked.
        The maker can attach pictures and PDFs to a message (a photo of the object, a drawing, a datasheet): look at them
        closely, and if a real object's sizes can't be found, ask for one.
        """;

    /// <summary>Added to the instructions when Claude may use the web.</summary>
    public const string WebInstructions = """


        You can search the web and read pages. Use them for real-world sizes you aren't sure of (a motor's mounting holes,
        a bearing's bore, a standard screw's head), and say in a few words where a size came from. Don't search for what
        Swarf's own tools can tell you.
        """;

    private readonly List<BetaMessageParam> _messages = [];

    public ChatModel Model { get; set; } = ChatModel.Default;

    /// <summary>Whether Claude may search the web and read pages: Anthropic's own tools, which it runs; each search is
    /// paid for ($10 per thousand), and the organisation's Console settings can turn them off.</summary>
    public bool Web { get; set; } = true;

    /// <summary>The conversation's estimated cost so far, in dollars.</summary>
    public decimal Cost { get; private set; }

    public event Action<ChatEvent>? Happened;

    /// <summary>Starts again: no history, no cost.</summary>
    public void Clear()
    {
        _messages.Clear();
        Cost = 0;
    }

    /// <summary>Sends the maker's message and runs Claude's turns until it's done (or declines, fails or is stopped).</summary>
    /// <param name="on">Where this message's edits go, if not the conversation's workspace (the panel's follows the
    /// selection, a fresh one each message).</param>
    /// <param name="attachments">Pictures and PDFs the maker gives with the message, which Claude sees before the words.</param>
    public async Task Send(string text, CancellationToken cancellationToken = default, IWorkspace? on = null, IReadOnlyList<Attachment>? attachments = null)
    {
        var sheet = on ?? workspace;
        var mark = _messages.Count;
        _messages.Add(attachments is { Count: > 0 }
            ? new BetaUserMessageParam { Content = new List<BetaContentBlockParam>([.. attachments.Select(a => a.Block()), new BetaTextBlockParam { Text = text }]) }
            : new BetaUserMessageParam { Content = text });
        try
        {
            for (var turn = 0; turn < MaxTurns; turn++)
            {
                Happened?.Invoke(new ChatEvent.Busy("Claude is thinking…"));
                var response = await client.Beta.Messages.Create(Parameters(), cancellationToken).ConfigureAwait(false);
                Count(response);
                var said = new List<BetaContentBlockParam>();
                var results = new List<BetaContentBlockParam>();
                // Text citing a page comes in pieces (the words, the quote, the words after): shown as one message.
                var words = new System.Text.StringBuilder();
                void Say()
                {
                    if (words.ToString().Trim() is { Length: > 0 } text)
                    {
                        Happened?.Invoke(new ChatEvent.Said(text));
                    }

                    words.Clear();
                }

                foreach (var block in response.Content)
                {
                    if (block.TryPickText(out var t))
                    {
                        said.Add(new BetaTextBlockParam { Text = t.Text });
                        words.Append(t.Text);
                        continue;
                    }

                    Say();
                    if (block.TryPickThinking(out var thinking))
                    {
                        // Passed back unchanged, signature and all: the API checks it.
                        said.Add(new BetaThinkingBlockParam { Thinking = thinking.Thinking, Signature = thinking.Signature });
                    }
                    else if (block.TryPickRedactedThinking(out var redacted))
                    {
                        said.Add(new BetaRedactedThinkingBlockParam { Data = redacted.Data });
                    }
                    else if (block.TryPickToolUse(out var use))
                    {
                        said.Add(new BetaToolUseBlockParam { ID = use.ID, Name = use.Name, Input = use.Input });
                        Happened?.Invoke(new ChatEvent.Busy($"Using {use.Name}…"));
                        var outcome = await ChatTools.Run(sheet, use.Name, use.Input, cancellationToken).ConfigureAwait(false);
                        Happened?.Invoke(new ChatEvent.UsedTool(use.Name, JsonSerializer.Serialize(use.Input), outcome));
                        results.Add(Result(use.ID, outcome));
                    }
                    else
                    {
                        // Anthropic's own tools (the web search, the page read, and the code that filters what they
                        // find) ran on its side: their blocks go back exactly as they came, as the API requires.
                        said.Add(JsonSerializer.Deserialize<BetaContentBlockParam>(JsonSerializer.Serialize(block))
                                 ?? throw new JsonException("A block from the API couldn't be passed back."));
                        if (block.TryPickServerToolUse(out var server) && Searched(server) is { } searched)
                        {
                            Happened?.Invoke(new ChatEvent.Web(searched));
                        }
                    }
                }

                Say();
                _messages.Add(new BetaAssistantMessageParam { Content = said });
                if (results.Count > 0)
                {
                    // Every tool call answered, in one message, before Claude goes on.
                    _messages.Add(new BetaUserMessageParam { Content = results });
                    continue;
                }

                var stop = response.StopReason?.ToString() ?? "";
                if (stop.Contains("pause_turn", StringComparison.OrdinalIgnoreCase))
                {
                    // The API paused a long run of its own tools: sending the conversation again, as it is, resumes it.
                    continue;
                }

                if (stop.Contains("refusal", StringComparison.OrdinalIgnoreCase))
                {
                    var why = response.StopDetails?.Explanation;
                    Happened?.Invoke(new ChatEvent.Declined($"Claude declined{(string.IsNullOrWhiteSpace(why) ? "." : $": {why}")}"));
                }
                else if (stop.Contains("max_tokens", StringComparison.OrdinalIgnoreCase))
                {
                    Happened?.Invoke(new ChatEvent.Note("Claude's reply was cut short (it reached the length limit). Ask it to carry on."));
                }

                return;
            }

            Happened?.Invoke(new ChatEvent.Note($"Stopped after {MaxTurns} turns without finishing. Ask Claude to carry on, or try a smaller step."));
        }
        catch (OperationCanceledException)
        {
            Undo(mark);
            Happened?.Invoke(new ChatEvent.Note("Stopped. The rows already added stay; undo takes them back."));
        }
        catch (Exception e)
        {
            // Loud: what failed, in words. The conversation goes back to before this message, so it can be sent again.
            Undo(mark);
            Happened?.Invoke(new ChatEvent.Failed(Describe(e)));
        }
    }

    // A message that didn't finish is taken out of the history, so the next request is well formed (every tool call
    // answered): the sheet keeps what was done, and the maker can send it again.
    private void Undo(int mark) => _messages.RemoveRange(mark, _messages.Count - mark);

    private MessageCreateParams Parameters() => new()
    {
        Model = Model.Id,
        MaxTokens = 16000,
        System = Web ? Instructions + WebInstructions : Instructions,
        Tools = [.. ChatTools.Definitions.Select(t => (BetaToolUnion)t), .. WebTools()],
        Messages = [.. _messages],
        // Design work is multi-step and spatial: high effort (Opus 5.5 defaults to medium).
        OutputConfig = new BetaOutputConfig { Effort = Effort.High },
        // The instructions and tools are the same every turn: cached, so each turn costs less.
        CacheControl = new BetaCacheControlEphemeral(),
        // If a request is declined, the API re-serves it on a model chosen by the refusal's kind, in the same call.
        Betas = ["server-side-fallback-2026-07-01"],
        Fallbacks = new Default(),
    };

    private IEnumerable<BetaToolUnion> WebTools()
    {
        if (!Web)
        {
            return [];
        }

        return Model.FilteredWeb
            ? [new BetaWebSearchTool20260209 { MaxUses = 5 }, new BetaWebFetchTool20260209 { MaxUses = 5 }]
            : [new BetaWebSearchTool20250305 { MaxUses = 5 }, new BetaWebFetchTool20250910 { MaxUses = 5 }];
    }

    // What a web tool did, in words: the search or the page.
    private static string? Searched(BetaServerToolUseBlock use)
    {
        string? Field(string field) =>
            use.Input.TryGetValue(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        return use.Name.ToString().Trim('"') switch
        {
            "web_search" => $"Searched the web: {Field("query")}",
            "web_fetch" => $"Read {Field("url")}",
            _ => null, // the code that filters results: not worth a line
        };
    }

    private static BetaToolResultBlockParam Result(string id, ToolOutcome outcome)
    {
        if (outcome.Picture is { } png)
        {
            return new BetaToolResultBlockParam
            {
                ToolUseID = id,
                Content = new List<Block>
                {
                    new BetaTextBlockParam { Text = outcome.Text },
                    new BetaImageBlockParam { Source = new BetaBase64ImageSource { Data = Convert.ToBase64String(png), MediaType = MediaType.ImagePng } },
                },
            };
        }

        return new BetaToolResultBlockParam { ToolUseID = id, Content = outcome.Text, IsError = outcome.IsError };
    }

    private void Count(BetaMessage response)
    {
        // The model as the API names it (its text form is quoted, as JSON writes it).
        var id = response.Model.ToString().Trim('"');
        var model = ChatModel.All.FirstOrDefault(m => id.StartsWith(m.Id, StringComparison.Ordinal));
        if (model is null)
        {
            Happened?.Invoke(new ChatEvent.Note($"This reply came from {id}, whose price Swarf doesn't know, so the cost shown leaves it out."));
            return;
        }

        var u = response.Usage;
        Cost += model.Cost(u.InputTokens, u.OutputTokens, u.CacheReadInputTokens ?? 0, u.CacheCreationInputTokens ?? 0)
                + (u.ServerToolUse?.WebSearchRequests ?? 0) * ChatModel.WebSearch;
        Happened?.Invoke(new ChatEvent.Cost(Cost, model.Name));
    }

    private static string Describe(Exception e)
    {
        var text = e.Message;
        if (text.Contains("401", StringComparison.Ordinal) || text.Contains("authentication", StringComparison.OrdinalIgnoreCase))
        {
            return "The API key was refused. Check it, or enter it again.";
        }

        return text.Contains("web_search", StringComparison.OrdinalIgnoreCase) || text.Contains("web_fetch", StringComparison.OrdinalIgnoreCase)
            ? $"The request failed over the web tools: {text} Your organisation may have them turned off in the Claude Console: turn them on there, or turn the web off here."
            : $"The request failed: {text}";
    }
}
