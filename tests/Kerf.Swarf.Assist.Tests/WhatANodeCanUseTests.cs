using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// The rule of what a node can use (C7) is told to the assistants, and to anyone reading a file's refusal, in one
/// wording: "before", the glossary's word for what was "above" (docs/conventions.md, "the node before"). The MCP
/// instructions, the skill, the tools' refusal and the file's refusal said it two ways.
/// </summary>
public sealed class WhatANodeCanUseTests
{
    private static string Skill()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var skill = Path.Combine(dir.FullName, "skills", "swarf", "SKILL.md");
            if (File.Exists(Path.Combine(dir.FullName, "Swarf.slnx")))
            {
                return File.ReadAllText(skill);
            }
        }

        throw new InvalidOperationException("The repository's root (Swarf.slnx) isn't above the tests.");
    }

    [Fact]
    public void The_instructions_and_the_skill_say_a_node_uses_only_nodes_before_it()
    {
        Assert.Contains("A node uses only nodes before it, in its", McpTools.Instructions, StringComparison.Ordinal);
        var skill = Skill();
        Assert.Contains("A node can use only nodes before it", skill, StringComparison.Ordinal);
        Assert.Contains("nodes before it, in its block or the blocks around it", skill, StringComparison.Ordinal);
        Assert.DoesNotContain("nodes above it", McpTools.Instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("nodes above it", skill, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_tools_and_the_file_refuse_a_node_below_in_the_same_words()
    {
        var tools = new AssistantTools(new FileWorkspace(Graph.Empty));
        await tools.Add("Box", cancellationToken: TestContext.Current.CancellationToken);
        await tools.Add("Sphere", name: "ball", cancellationToken: TestContext.Current.CancellationToken);
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.Add("op.cut",
            new Dictionary<string, string> { ["target"] = "@1", ["tool"] = "@ball" }, after: "1", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("a node can use only nodes before it, in its block or the blocks around it.", refused.Message, StringComparison.Ordinal);

        var file = $$"""
            { "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}}, {{FileSettings.Json}} "nodes": [
              { "id": "a", "name": "moved", "operation": "op.move", "arguments": { "shape": { "node": "b" } } },
              { "id": "b", "name": "plate", "operation": "part.box", "arguments": {} } ] }
            """;
        var read = Assert.Throws<GraphFileException>(() => GraphFile.Read(file));
        Assert.EndsWith("which it can't see: only nodes before it, and before the blocks it is in, and those blocks' owners.", read.Message, StringComparison.Ordinal);
    }
}
