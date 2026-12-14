using System.Text.Json;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers.Chat;
using Xunit;

namespace Pastel.Modules.Asistente.Tests.Providers;

public sealed class ChatHistoryTests
{
    [Fact]
    public void MergesSystemAndKeepsCallsPairedWithTheirResults()
    {
        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, "Regla A"),
            new(ChatRole.User, "Hola"),
            new(ChatRole.Assistant, [new FunctionCallContent("c1", "uno", null), new FunctionCallContent("c2", "dos", null)]),
            new(ChatRole.Tool, [new FunctionResultContent("c2", "r2"), new FunctionResultContent("zzz", "huérfano")]),
            new(ChatRole.Assistant, "Listo"),
        };

        var chat = ChatHistory.Prepare(messages, new ChatOptions { Instructions = "Instrucciones" });

        Assert.Equal("Instrucciones\n\nRegla A", chat.System);
        Assert.Collection(
            chat.Turns,
            t => Assert.Equal("Hola", ((UserTurn)t).Text),
            t => Assert.Equal(2, ((AssistantTurn)t).Calls.Count()),
            t =>
            {
                var results = ((ToolResultsTurn)t).Results;
                Assert.Equal(["c1", "c2"], results.Select(r => r.CallId));
                Assert.Equal(ChatHistory.MissingResultText, results[0].Text);
                Assert.True(results[0].IsError);
                Assert.Equal("r2", results[1].Text);
                Assert.Equal("dos", results[1].Name);
            },
            t => Assert.Equal("Listo", ((AssistantTurn)t).Text));
    }

    [Fact]
    public void MergesAdjacentTurnsDropsEmptyTextAndFlagsErrors()
    {
        var failed = new FunctionResultContent("c1", JsonDocument.Parse("""{"x":1}""").RootElement.Clone());
        failed.AdditionalProperties = new AdditionalPropertiesDictionary { [ChatHistory.IsErrorProperty] = true };
        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, "Uno"),
            new(ChatRole.User, "Dos"),
            new(ChatRole.User, "   "),
            new(ChatRole.Assistant, [new FunctionCallContent("c1", "uno", null)]),
            new(ChatRole.Tool, [failed]),
            new(ChatRole.Assistant, [new TextContent(string.Empty)]),
        };

        var chat = ChatHistory.Prepare(messages, null);

        Assert.Null(chat.System);
        Assert.Equal("Uno\n\nDos", ((UserTurn)chat.Turns[0]).Text);
        var result = ((ToolResultsTurn)chat.Turns[2]).Results.Single();
        Assert.True(result.IsError);
        Assert.Equal("""{"x":1}""", result.Text);
    }

    [Fact]
    public void SafeIdKeepsProviderAcceptedCharactersOnly()
    {
        Assert.Equal("call_1-a", ChatHistory.SafeId("call_1-a"));
        Assert.Equal("a_b_c", ChatHistory.SafeId("a.b c"));
        Assert.Equal(40, ChatHistory.SafeId(new string('z', 90)).Length);
    }
}
