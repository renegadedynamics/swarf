using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Anthropic;
using Kerf.Modeling;
using Kerf.Swarf.Chat;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Tests;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>The chat panel's conversation (C21, roadmap step 11 part 4) against the stand-in: tools on the sheet, pictures
/// sent back, the cost from usage, and refusals and failures said in words.</summary>
public sealed class ChatTests : IDisposable
{
    private readonly StandInApi _api = new();

    public void Dispose() => _api.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private (FileWorkspace Workspace, Conversation Conversation, List<ChatEvent> Events) Start()
    {
        var workspace = new FileWorkspace(Sheet.Empty);
        var conversation = new Conversation(workspace, new AnthropicClient { ApiKey = "sk-ant-test", BaseUrl = _api.Url, MaxRetries = 0 });
        var events = new List<ChatEvent>();
        conversation.Happened += events.Add;
        return (workspace, conversation, events);
    }

    [Fact]
    public async Task Claude_adds_a_row_through_the_tools_then_says_what_it_made()
    {
        _api.Reply(StandInApi.Message("tool_use", """{"type":"tool_use","id":"toolu_1","name":"add","input":{"operation":"Box","arguments":{"length":"40 mm"},"name":"plate"}}"""));
        _api.Reply(StandInApi.Message("end_turn", """{"type":"text","text":"I made a 40 mm plate."}""", input: 2000, output: 50, cacheRead: 1500));
        var (workspace, conversation, events) = Start();

        await conversation.Send("Make a plate 40 mm long.", Token);

        var row = Assert.Single(workspace.State.Sheet.Rows);
        Assert.Equal("plate", row.Name);
        Assert.True(row.ByAssistant);
        Assert.Equal(4000, Assert.IsType<PartValue>(workspace.ResultOf(row.Id)).Part.Volume, 6);

        var used = Assert.Single(events.OfType<ChatEvent.UsedTool>());
        Assert.Contains("Added 1 plate", used.Outcome.Text);
        Assert.Equal("I made a 40 mm plate.", Assert.Single(events.OfType<ChatEvent.Said>()).Text);

        // The second request answers the tool call, and asks with the panel's settings.
        var second = _api.Requests[1];
        Assert.Equal("claude-opus-5-5", (string?)second["model"]);
        Assert.Equal("high", (string?)second["output_config"]!["effort"]);
        Assert.Contains(second["messages"]!.AsArray().Last()!["content"]!.AsArray(), b => (string?)b!["type"] == "tool_result" && (string?)b["tool_use_id"] == "toolu_1");
        Assert.Equal(14, second["tools"]!.AsArray().Count);

        // The cost from usage at Opus 5.5's list prices: (1000 × 4 + 100 × 20) + (2000 × 4 + 50 × 20 + 1500 × 0.2), per million.
        Assert.Equal((6000m + 9300m) / 1_000_000m, conversation.Cost);
        Assert.Equal(conversation.Cost, events.OfType<ChatEvent.Cost>().Last().Total);
    }

    [Fact]
    public async Task A_picture_goes_back_to_Claude_as_an_image()
    {
        _api.Reply(StandInApi.Message("tool_use", """{"type":"tool_use","id":"toolu_1","name":"add","input":{"operation":"Sphere"}}"""));
        _api.Reply(StandInApi.Message("tool_use", """{"type":"tool_use","id":"toolu_2","name":"picture","input":{}}"""));
        _api.Reply(StandInApi.Message("end_turn", """{"type":"text","text":"A sphere."}"""));
        var (_, conversation, events) = Start();
        await conversation.Send("A ball, please.", Token);

        Assert.NotNull(events.OfType<ChatEvent.UsedTool>().Last().Outcome.Picture);
        var result = _api.Requests[2]["messages"]!.AsArray().Last()!["content"]!.AsArray().Single()!;
        var image = result["content"]!.AsArray().Single(b => (string?)b!["type"] == "image")!;
        Assert.Equal("image/png", (string?)image["source"]!["media_type"]);
    }

    [Fact]
    public async Task A_tool_mistake_goes_back_to_Claude_as_an_error_to_correct()
    {
        _api.Reply(StandInApi.Message("tool_use", """{"type":"tool_use","id":"toolu_1","name":"add","input":{"operation":"Box","arguments":{"length":"long"}}}"""));
        _api.Reply(StandInApi.Message("end_turn", """{"type":"text","text":"Sorry."}"""));
        var (workspace, conversation, _) = Start();
        await conversation.Send("A box.", Token);
        Assert.Empty(workspace.State.Sheet.Rows);
        var result = _api.Requests[1]["messages"]!.AsArray().Last()!["content"]!.AsArray().Single()!;
        Assert.True((bool?)result["is_error"]);
        Assert.Contains("a length", (string?)result["content"]);
    }

    [Fact]
    public async Task A_refusal_and_a_cut_short_reply_are_said()
    {
        _api.Reply(StandInApi.Message("refusal", """{"type":"text","text":""}"""));
        var (_, conversation, events) = Start();
        await conversation.Send("Something it won't do.", Token);
        Assert.StartsWith("Claude declined", Assert.Single(events.OfType<ChatEvent.Declined>()).Text);

        _api.Reply(StandInApi.Message("max_tokens", """{"type":"text","text":"Here is the start of"}"""));
        await conversation.Send("Go on.", Token);
        Assert.Contains("cut short", events.OfType<ChatEvent.Note>().Last().Text);
    }

    [Fact]
    public async Task A_refused_key_says_so_and_the_message_can_be_sent_again()
    {
        _api.Reply("""{"type":"error","error":{"type":"authentication_error","message":"invalid x-api-key"}}""", 401);
        var (_, conversation, events) = Start();
        await conversation.Send("Hello.", Token);
        Assert.Equal("The API key was refused. Check it, or enter it again.", Assert.Single(events.OfType<ChatEvent.Failed>()).Text);

        // The failed message isn't left half in the history: the next request is well formed.
        _api.Reply(StandInApi.Message("end_turn", """{"type":"text","text":"Hello."}"""));
        await conversation.Send("Hello again.", Token);
        Assert.Single(_api.Requests[1]["messages"]!.AsArray());
    }
}
