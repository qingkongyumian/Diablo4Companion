using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace D4Companion.Services;

public sealed record BuildAdviceSource(string Title, string Url);
public sealed record BuildAdviceAnswer(string Text, IReadOnlyList<BuildAdviceSource> Sources);

public static class OpenAiBuildAdvisor
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(2) };

    public static async Task<BuildAdviceAnswer> AskAsync(string prompt, string apiKey, string model, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/responses")
        {
            Content = JsonContent.Create(new
            {
                model,
                input = prompt,
                store = false,
                tools = new[] { new { type = "web_search" } },
                tool_choice = "required"
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        using var response = await Client.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"HTTP {(int)response.StatusCode}", null, response.StatusCode);

        using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var parsed = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
        return ReadAnswer(parsed.RootElement);
    }

    internal static BuildAdviceAnswer ReadAnswer(JsonElement response)
    {
        var text = new List<string>();
        var sources = new Dictionary<string, BuildAdviceSource>(StringComparer.Ordinal);
        foreach (var item in response.GetProperty("output").EnumerateArray())
        {
            if (!item.TryGetProperty("content", out var content))
                continue;

            foreach (var part in content.EnumerateArray())
            {
                if (part.GetProperty("type").GetString() != "output_text")
                    continue;
                if (part.TryGetProperty("text", out var value) && value.GetString() is { Length: > 0 } paragraph)
                    text.Add(paragraph);

                if (!part.TryGetProperty("annotations", out var annotations))
                    continue;
                foreach (var annotation in annotations.EnumerateArray())
                {
                    if (annotation.GetProperty("type").GetString() != "url_citation" ||
                        !annotation.TryGetProperty("url", out var url) ||
                        !Uri.TryCreate(url.GetString(), UriKind.Absolute, out var uri) ||
                        uri.Scheme != Uri.UriSchemeHttps)
                        continue;
                    string title = annotation.TryGetProperty("title", out var label) ? label.GetString() ?? uri.Host : uri.Host;
                    sources.TryAdd(uri.AbsoluteUri, new BuildAdviceSource(title, uri.AbsoluteUri));
                }
            }
        }

        if (text.Count == 0)
            throw new InvalidOperationException("The model did not return a build recommendation.");
        return new BuildAdviceAnswer(string.Join("\n\n", text), sources.Values.ToArray());
    }
}
