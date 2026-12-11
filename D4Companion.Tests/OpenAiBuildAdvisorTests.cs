using System.Text.Json;
using D4Companion.Services;

namespace D4Companion.Tests;

public class OpenAiBuildAdvisorTests
{
    [Test]
    public void ReadsRecommendationAndOnlyDistinctHttpsSources()
    {
        using var response = JsonDocument.Parse("""
            { "output": [
                { "type": "web_search_call" },
                { "type": "message", "content": [
                    { "type": "output_text", "text": "先追踪生命上限。", "annotations": [
                        { "type": "url_citation", "url": "https://example.com/patch", "title": "补丁说明" },
                        { "type": "url_citation", "url": "https://example.com/patch" },
                        { "type": "url_citation", "url": "file:///private" }
                    ]}
                ]}
            ]}
            """);
        var result = OpenAiBuildAdvisor.ReadAnswer(response.RootElement);

        Assert.That(result.Text, Is.EqualTo("先追踪生命上限。"));
        Assert.That(result.Sources, Is.EqualTo(new[] { new BuildAdviceSource("补丁说明", "https://example.com/patch") }));
    }
}
