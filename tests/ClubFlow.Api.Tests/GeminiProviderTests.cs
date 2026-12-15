using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClubFlow.Api.Ai;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ClubFlow.Api.Tests;

public sealed class GeminiProviderTests
{
    [Theory]
    [InlineData(HttpStatusCode.OK, 1, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, 2, true)]
    [InlineData(HttpStatusCode.TooManyRequests, 1, false)]
    public async Task SendsStructuredRequestsAndRetriesTemporaryServiceFailuresOnly(
        HttpStatusCode firstStatus, int expectedAttempts, bool expectedSuccess)
    {
        using var handler = new GeminiFixture(firstStatus);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://generativelanguage.googleapis.com/v1beta/") };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Ai:ApiKey"] = "fixture-only",
            ["Ai:Model"] = "gemini-fixture-model"
        }).Build();
        var provider = new GeminiChecklistProvider(client, configuration, NullLogger<GeminiChecklistProvider>.Instance);
        var start = DateTimeOffset.UtcNow.AddDays(5);
        var result = await provider.GenerateAsync(
            new ChecklistPrompt("Robotics Lab", "Assemble a robot.", "Makerspace", start, start.AddHours(2), null, null),
            CancellationToken.None);

        Assert.Equal(expectedAttempts, handler.Attempts);
        Assert.Equal(expectedSuccess ? """{"items":[{"text":"Inspect the kits","dueAtUtc":null}]}""" : null, result);
    }

    private sealed class GeminiFixture(HttpStatusCode firstStatus) : HttpMessageHandler
    {
        public int Attempts { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Attempts++;
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-fixture-model:generateContent",
                request.RequestUri!.AbsoluteUri);
            Assert.Equal("fixture-only", Assert.Single(request.Headers.GetValues("x-goog-api-key")));
            var json = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
            Assert.Equal("application/json", json.GetProperty("generationConfig").GetProperty("responseMimeType").GetString());
            Assert.Equal("array", json.GetProperty("generationConfig").GetProperty("responseJsonSchema")
                .GetProperty("properties").GetProperty("items").GetProperty("type").GetString());
            Assert.Contains("Robotics Lab", json.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString());
            if (Attempts == 1 && firstStatus != HttpStatusCode.OK)
            {
                return new HttpResponseMessage(firstStatus);
            }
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
