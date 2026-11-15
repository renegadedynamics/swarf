using System.Text.Json;
using Kerf.Swarf.Assist;

namespace Kerf.Swarf.Chat;

/// <summary>One step of a recorded conversation: the maker's message, something Claude said, or a tool Claude used.</summary>
public sealed record ShowcaseStep(string Kind, string Text, string? Tool = null, JsonElement? Input = null);

/// <summary>
/// A recorded conversation for showing the panel without a key (owner, 15 November 2026: a demo), clearly marked as a
/// recording. Claude's words are as recorded; its tool calls run again, for real, on the open sheet, so the rows,
/// results and pictures are Swarf's own, not recorded ones.
/// </summary>
public static class Showcase
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Records a conversation as it happens: the maker's messages and the conversation's events.</summary>
    public sealed class Recorder
    {
        public List<ShowcaseStep> Steps { get; } = [];

        public void Mine(string text) => Steps.Add(new("mine", text));

        public void Record(ChatEvent e)
        {
            switch (e)
            {
                case ChatEvent.Said said:
                    Steps.Add(new("said", said.Text));
                    break;
                case ChatEvent.UsedTool used:
                    Steps.Add(new("tool", "", used.Name, JsonDocument.Parse(used.Input).RootElement.Clone()));
                    break;
            }
        }

        public string Json() => JsonSerializer.Serialize(Steps, Options);
    }

    public static IReadOnlyList<ShowcaseStep> Read(string json) =>
        JsonSerializer.Deserialize<List<ShowcaseStep>>(json, Options) ?? throw new JsonException("The recording is empty.");

    /// <summary>Plays a recording on the open sheet: the maker's messages and Claude's words shown, its tool calls run.</summary>
    /// <param name="mine">Shows one of the maker's messages.</param>
    /// <param name="show">Shows what happened.</param>
    /// <param name="pause">The pause between steps, so it can be followed.</param>
    public static async Task Play(IReadOnlyList<ShowcaseStep> steps, IWorkspace workspace, Action<string> mine, Action<ChatEvent> show, TimeSpan pause,
                                  CancellationToken cancellationToken = default)
    {
        foreach (var step in steps)
        {
            switch (step.Kind)
            {
                case "mine":
                    mine(step.Text);
                    break;
                case "said":
                    show(new ChatEvent.Said(step.Text));
                    break;
                case "tool" when step.Tool is { } tool:
                    var input = step.Input is { ValueKind: JsonValueKind.Object } i
                        ? i.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone())
                        : [];
                    var outcome = await ChatTools.Run(workspace, tool, input, cancellationToken).ConfigureAwait(false);
                    show(new ChatEvent.UsedTool(tool, step.Input?.GetRawText() ?? "{}", outcome));
                    break;
            }

            await Task.Delay(pause, cancellationToken).ConfigureAwait(false);
        }
    }
}
