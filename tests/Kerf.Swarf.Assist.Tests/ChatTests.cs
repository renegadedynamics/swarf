using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Anthropic;
using Kerf.Modeling;
using Kerf.Swarf.Chat;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Tests;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>The chat panel's conversation (C21, roadmap step 11 part 4) against the stand-in: tools on the graph, pictures
/// sent back, the cost from usage, and refusals and failures said in words.</summary>
public sealed class ChatTests : IDisposable
{
    private readonly StandInApi _api = new();

    public void Dispose() => _api.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private (FileWorkspace Workspace, Conversation Conversation, List<ChatEvent> Events) Start()
    {
        var workspace = new FileWorkspace(Graph.Empty);
        var conversation = new Conversation(workspace, new AnthropicClient { ApiKey = "sk-ant-test", BaseUrl = _api.Url, MaxRetries = 0 });
        var events = new List<ChatEvent>();
        conversation.Happened += events.Add;
        return (workspace, conversation, events);
    }

    [Fact]
    public async Task Claude_adds_a_node_through_the_tools_then_says_what_it_made()
    {
        _api.Reply(StandInApi.Message("tool_use", """{"type":"tool_use","id":"toolu_1","name":"add","input":{"operation":"Box","arguments":{"length":"40 mm"},"name":"plate"}}"""));
        _api.Reply(StandInApi.Message("end_turn", """{"type":"text","text":"I made a 40 mm plate."}""", input: 2000, output: 50, cacheRead: 1500));
        var (workspace, conversation, events) = Start();

        await conversation.Send("Make a plate 40 mm long.", Token);

        var node = Assert.Single(workspace.State.Graph.Nodes);
        Assert.Equal("plate", node.Name);
        Assert.True(node.ByAssistant);
        Assert.Equal(4000, Assert.IsType<PartValue>(workspace.ResultOf(node.Id)).Part.Volume, 6);

        var used = Assert.Single(events.OfType<ChatEvent.UsedTool>());
        Assert.Contains("Added 1 plate", used.Outcome.Text);
        Assert.Equal("I made a 40 mm plate.", Assert.Single(events.OfType<ChatEvent.Said>()).Text);

        // The second request answers the tool call, and asks with the panel's settings.
        var second = _api.Requests[1];
        Assert.Equal("claude-opus-5-5", (string?)second["model"]);
        Assert.Equal("high", (string?)second["output_config"]!["effort"]);
        Assert.Contains(second["messages"]!.AsArray().Last()!["content"]!.AsArray(), b => (string?)b!["type"] == "tool_result" && (string?)b["tool_use_id"] == "toolu_1");
        // The 28 assistant tools (duplicate came with F3b, remember with F5, settings and table with F12, suppress with F15,
        // print_check with the print checks, fit_check with Check fit, how_sure with How sure?, edit_in_place and keep_as_copy with the part twice in a List), and
        // the web search and page read, which the API runs.
        Assert.Equal(30, second["tools"]!.AsArray().Count);
        Assert.Contains(second["tools"]!.AsArray(), t => (string?)t!["type"] == "web_search_20260209");

        // The cost from usage at Opus 5.5's list prices: (1000 × 4 + 100 × 20) + (2000 × 4 + 50 × 20 + 1500 × 0.2), per million.
        Assert.Equal((6000m + 9300m) / 1_000_000m, conversation.Cost);
        Assert.Equal(conversation.Cost, events.OfType<ChatEvent.Cost>().Last().Total);
    }

    [Fact]
    public async Task A_web_search_is_shown_paid_for_and_passed_back_as_it_came()
    {
        const string search = """{"type":"server_tool_use","id":"srvtoolu_1","name":"web_search","input":{"query":"NEMA 17 hole spacing"}}""";
        const string found = """{"type":"web_search_tool_result","tool_use_id":"srvtoolu_1","content":[{"type":"web_search_result","url":"https://example.com/nema17","title":"NEMA 17","encrypted_content":"opaque-1","page_age":null}]}""";
        // A pause in the API's own tool loop, then the answer: the pause is resumed by sending the conversation again.
        _api.Reply(StandInApi.Message("pause_turn", search + "," + found, searches: 1));
        // The answer in pieces, as text citing a page comes: shown as one message.
        _api.Reply(StandInApi.Message("end_turn", """{"type":"text","text":"The holes are "},{"type":"text","text":"31 mm"},{"type":"text","text":" apart."}"""));
        var (_, conversation, events) = Start();
        await conversation.Send("How far apart are a NEMA 17's mounting holes?", Token);

        Assert.Equal("Searched the web: NEMA 17 hole spacing", Assert.Single(events.OfType<ChatEvent.Web>()).Text);
        Assert.Equal("The holes are 31 mm apart.", Assert.Single(events.OfType<ChatEvent.Said>()).Text);
        var messages = _api.Requests[1]["messages"]!.AsArray();
        Assert.Equal("assistant", (string?)messages.Last()!["role"]); // resumed as it was, with no "carry on" added
        var passed = messages.Last()!["content"]!.AsArray();
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(search), passed[0]), passed[0]!.ToJsonString());
        Assert.Equal("opaque-1", (string?)passed[1]!["content"]![0]!["encrypted_content"]);
        Assert.Contains("real-world sizes", _api.Requests[0]["system"]!.ToJsonString());
        // Two responses at 1000 in and 100 out, and one search at a cent.
        Assert.Equal(2 * 6000m / 1_000_000m + 0.01m, conversation.Cost);
    }

    /// <summary>
    /// A real conversation that uses the web, with Opus 5.5 and the key in the environment: opt-in, as it costs a little
    /// (a few cents), with SWARF_LIVE_CLAUDE=1. It shows that the web tools' blocks, passed back as they came, are
    /// accepted by the real API.
    /// </summary>
    [Fact]
    public async Task Live_a_conversation_that_looks_something_up()
    {
        if (Environment.GetEnvironmentVariable("SWARF_LIVE_CLAUDE") != "1" || ApiKeys.FromEnvironment() is not { } key)
        {
            Assert.Skip("Set SWARF_LIVE_CLAUDE=1, with ANTHROPIC_API_KEY, to talk to Claude for real (it costs a few cents).");
            return;
        }

        var workspace = new FileWorkspace(Graph.Empty);
        var conversation = new Conversation(workspace, new AnthropicClient { ApiKey = key });
        var events = new List<ChatEvent>();
        conversation.Happened += events.Add;
        await conversation.Send("Look up the spacing of a NEMA 17 stepper motor's mounting holes, then make a square plate 42.3 mm across " +
                                "and 4 mm thick with those four holes, 3.4 mm across.", Token);

        foreach (var e in events.Where(e => e is not ChatEvent.Busy))
        {
            TestContext.Current.TestOutputHelper?.WriteLine(e.ToString());
        }

        Assert.Empty(events.OfType<ChatEvent.Failed>());
        Assert.NotEmpty(events.OfType<ChatEvent.Web>());
        var part = Assert.IsType<PartValue>(workspace.ResultOf(workspace.State.Graph.Nodes[^1].Id)).Part;
        // 31 mm between the holes' centres is the standard; the volume says only that four holes went through.
        Assert.Equal((42.3 * 42.3 - 4 * Math.PI * 1.7 * 1.7) * 4, part.Volume, 0);
    }

    [Fact]
    public async Task With_the_web_off_there_are_no_web_tools()
    {
        _api.Reply(StandInApi.Message("end_turn", """{"type":"text","text":"Hello."}"""));
        var (_, conversation, _) = Start();
        conversation.Web = false;
        await conversation.Send("Hello.", Token);
        Assert.Equal(28, _api.Requests[0]["tools"]!.AsArray().Count);
        Assert.DoesNotContain("search the web", _api.Requests[0]["system"]!.ToJsonString());
    }

    // The smallest files of each kind: their signatures, which is how an attachment is told apart.
    internal static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
    internal static readonly byte[] Pdf = "%PDF-1.4 %%EOF"u8.ToArray();

    [Fact]
    public void An_attachment_is_told_by_its_contents_and_one_Claude_cant_take_says_why()
    {
        Assert.Equal("image/png", Attachment.From("photo.png", Png).Attachment?.MediaType);
        Assert.Equal("image/jpeg", Attachment.From("photo", [0xFF, 0xD8, 0xFF, 0xE0]).Attachment?.MediaType); // the name doesn't matter
        Assert.Equal("application/pdf", Attachment.From("datasheet.pdf", Pdf).Attachment?.MediaType);
        Assert.Equal("image/webp", Attachment.From("a.webp", [.. "RIFF"u8, 0, 0, 0, 0, .. "WEBP"u8]).Attachment?.MediaType);

        var (none, why) = Attachment.From("notes.docx", [0x50, 0x4B, 0x03, 0x04]); // a Word file: a zip
        Assert.Null(none);
        Assert.Contains("isn't a picture (JPEG, PNG, GIF or WebP) or a PDF", why);

        var huge = new byte[Attachment.MaxImageBytes + 1];
        Png.CopyTo(huge, 0);
        Assert.Contains("Make it smaller", Attachment.From("huge.png", huge).Problem);
    }

    [Fact]
    public async Task Attachments_go_to_Claude_before_the_words()
    {
        _api.Reply(StandInApi.Message("end_turn", """{"type":"text","text":"A bracket, 40 mm across."}"""));
        var (_, conversation, _) = Start();
        await conversation.Send("Model this bracket.", Token, attachments: [Attachment.From("photo.png", Png).Attachment!, Attachment.From("drawing.pdf", Pdf).Attachment!]);

        var content = _api.Requests[0]["messages"]![0]!["content"]!.AsArray();
        Assert.Equal(["image", "document", "text"], content.Select(b => (string?)b!["type"]));
        Assert.Equal("image/png", (string?)content[0]!["source"]!["media_type"]);
        Assert.Equal(Convert.ToBase64String(Png), (string?)content[0]!["source"]!["data"]);
        Assert.Equal("application/pdf", (string?)content[1]!["source"]!["media_type"]);
        Assert.Equal("drawing.pdf", (string?)content[1]!["title"]);
        Assert.Equal("Model this bracket.", (string?)content[2]!["text"]);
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
        Assert.Empty(workspace.State.Graph.Nodes);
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
