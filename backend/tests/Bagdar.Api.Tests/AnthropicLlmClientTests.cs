using Bagdar.Agent.Llm;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Tests;

public class AnthropicLlmClientTests
{
    [Theory]
    [InlineData("{\"a\":1}", "{\"a\":1}")]
    [InlineData("```json\n{\"a\":1}\n```", "{\"a\":1}")]
    [InlineData("Вот ответ: {\"a\":{\"b\":2}} — готово", "{\"a\":{\"b\":2}}")]
    [InlineData("без json", "без json")]
    public void ExtractsJsonObject(string text, string expected) =>
        Assert.Equal(expected, AnthropicLlmClient.ExtractJson(text));

    [Fact]
    public void WithoutKeyAgentIsOff()
    {
        using var client = new AnthropicLlmClient(Options.Create(new LlmOptions { TimeoutSeconds = 20 }));

        Assert.False(client.IsConfigured);
        Assert.True(new LlmOptions().IsConsistent);
        Assert.False(new LlmOptions { Model = "claude-opus-5-5" }.IsConsistent);
    }
}
