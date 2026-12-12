using System.Text.Json.Nodes;
using Coworkee.Testing;

namespace Coworkee.Ai.Tests;

// the fake Claude ships in Coworkee.Testing for apps' own assistant tests
public sealed class FakeClaudeTests
{
    [Fact]
    public void Tool_results_are_the_tool_result_blocks_of_a_request()
    {
        var request = JsonNode.Parse("""
            {"messages":[{"role":"user","content":"hi"},
            {"role":"assistant","content":[{"type":"tool_use","id":"t1","name":"x","input":{}}]},
            {"role":"user","content":[{"type":"tool_result","tool_use_id":"t1","content":"Done."},{"type":"text","text":"and"}]}]}
            """)!.AsObject();

        FakeClaude.ToolResults(request).Select(r => r["tool_use_id"]!.GetValue<string>()).ShouldBe(["t1"]);
    }
}
