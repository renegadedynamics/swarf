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
        """;

    private readonly List<BetaMessageParam> _messages = [];

    public ChatModel Model { get; set; } = ChatModel.Default;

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
    public async Task Send(string text, CancellationToken cancellationToken = default)
    {
        var mark = _messages.Count;
        _messages.Add(new BetaUserMessageParam { Content = text });
        try
        {
            for (var turn = 0; turn < MaxTurns; turn++)
            {
                var response = await client.Beta.Messages.Create(Parameters(), cancellationToken).ConfigureAwait(false);
                Count(response);
                var said = new List<BetaContentBlockParam>();
                var results = new List<BetaContentBlockParam>();
                foreach (var block in response.Content)
                {
                    if (block.TryPickText(out var t))
                    {
                        said.Add(new BetaTextBlockParam { Text = t.Text });
                        if (t.Text.Trim().Length > 0)
                        {
                            Happened?.Invoke(new ChatEvent.Said(t.Text.Trim()));
                        }
                    }
                    else if (block.TryPickThinking(out var thinking))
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
                        var outcome = await ChatTools.Run(workspace, use.Name, use.Input, cancellationToken).ConfigureAwait(false);
                        Happened?.Invoke(new ChatEvent.UsedTool(use.Name, JsonSerializer.Serialize(use.Input), outcome));
                        results.Add(Result(use.ID, outcome));
                    }
                }

                _messages.Add(new BetaAssistantMessageParam { Content = said });
                if (results.Count > 0)
                {
                    // Every tool call answered, in one message, before Claude goes on.
                    _messages.Add(new BetaUserMessageParam { Content = results });
                    continue;
                }

                var stop = response.StopReason?.ToString() ?? "";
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
        System = Instructions,
        Tools = [.. ChatTools.Definitions.Select(t => (BetaToolUnion)t)],
        Messages = [.. _messages],
        // Design work is multi-step and spatial: high effort (Opus 5.5 defaults to medium).
        OutputConfig = new BetaOutputConfig { Effort = Effort.High },
        // The instructions and tools are the same every turn: cached, so each turn costs less.
        CacheControl = new BetaCacheControlEphemeral(),
        // If a request is declined, the API re-serves it on a model chosen by the refusal's kind, in the same call.
        Betas = ["server-side-fallback-2026-07-01"],
        Fallbacks = new Default(),
    };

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
        Cost += model.Cost(u.InputTokens, u.OutputTokens, u.CacheReadInputTokens ?? 0, u.CacheCreationInputTokens ?? 0);
        Happened?.Invoke(new ChatEvent.Cost(Cost, model.Name));
    }

    private static string Describe(Exception e)
    {
        var text = e.Message;
        return text.Contains("401", StringComparison.Ordinal) || text.Contains("authentication", StringComparison.OrdinalIgnoreCase)
            ? "The API key was refused. Check it, or enter it again."
            : $"The request failed: {text}";
    }
}
