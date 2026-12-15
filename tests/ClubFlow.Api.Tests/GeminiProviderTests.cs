using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClubFlow.Api.Ai;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace ClubFlow.Api.Tests;

public sealed class GeminiProviderTests
{
    [Fact]
    public async Task SendsStructuredRequestAndExtractsCandidateText()
    {
        using var handler = new GeminiFixture();
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://generativelanguage.googleapis.com/v1beta/") };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Ai:ApiKey"] = "fixture-only",
            ["Ai:Model"] = "gemini-fixture-model"
        }).Build();
        var provider = new GeminiChecklistProvider(client, configuration);
        var start = DateTimeOffset.UtcNow.AddDays(5);
        var result = await provider.GenerateAsync(
            new ChecklistPrompt("Robotics Lab", "Assemble a robot.", "Makerspace", start, start.AddHours(2), null, null),
            CancellationToken.None);
        Assert.Equal("""{"items":[{"text":"Inspect the kits","dueAtUtc":null}]}""", result);
    }

    private sealed class GeminiFixture : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-fixture-model:generateContent",
                request.RequestUri!.AbsoluteUri);
            Assert.Equal("fixture-only", Assert.Single(request.Headers.GetValues("x-goog-api-key")));
            var json = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
            Assert.Equal("application/json", json.GetProperty("generationConfig").GetProperty("responseMimeType").GetString());
            Assert.Equal("array", json.GetProperty("generationConfig").GetProperty("responseJsonSchema")
                .GetProperty("properties").GetProperty("items").GetProperty("type").GetString());
            Assert.Contains("Robotics Lab", json.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    candidates = new[]
                    {
                        new
                        {
                            finishReason = "STOP",
                            content = new
                            {
                                parts = new[]
                                {
                                    new { thought = true, text = "Consider the supplies." },
                                    new { thought = false, text = """{"items":[{"text":"Inspect the kits","dueAtUtc":null}]}""" }
                                }
                            }
                        }
                    }
                })
            };
        }
    }
}
