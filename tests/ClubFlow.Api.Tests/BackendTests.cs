using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClubFlow.Api.Ai;
using ClubFlow.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ClubFlow.Api.Tests;

public sealed class BackendTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("clubflow-test-").FullName;

    [Fact]
    public async Task LoginRequiresPasswordAndCsrfAndLogoutClearsTheSession()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var anonymous = await client.GetAsync("/api/v1/auth/me");
        await AssertErrorAsync(anonymous, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
        var credentials = new { email = "organizer@example.test", password = FixturePassword };
        using var withoutToken = await client.PostAsJsonAsync("/api/v1/auth/login", credentials);
        await AssertErrorAsync(withoutToken, HttpStatusCode.BadRequest, "INVALID_CSRF_TOKEN");
        await RefreshRequestTokenAsync(client);
        using var wrongPassword = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { credentials.email, password = "Incorrect-password!" });
        await AssertErrorAsync(wrongPassword, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
        using var signedIn = await client.PostAsJsonAsync("/api/v1/auth/login", credentials);
        signedIn.EnsureSuccessStatusCode();
        Assert.Contains(signedIn.Headers.GetValues("Set-Cookie"), cookie =>
            cookie.StartsWith("ClubFlow.Session=", StringComparison.Ordinal)
            && cookie.Contains("httponly", StringComparison.OrdinalIgnoreCase));
        using var me = await client.GetAsync("/api/v1/auth/me");
        me.EnsureSuccessStatusCode();
        Assert.Equal("Organizer", (await ReadAsync(me)).GetProperty("data").GetProperty("role").GetString());
        using var staleToken = await client.PostAsync("/api/v1/auth/logout", null);
        await AssertErrorAsync(staleToken, HttpStatusCode.BadRequest, "INVALID_CSRF_TOKEN");
        await RefreshRequestTokenAsync(client);
        using var loggedOut = await client.PostAsync("/api/v1/auth/logout", null);
        loggedOut.EnsureSuccessStatusCode();
        using var afterLogout = await client.GetAsync("/api/v1/auth/me");
        await AssertErrorAsync(afterLogout, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
    }

    [Fact]
    public async Task EventAndApprovedChecklistSurviveRestart()
    {
        int id;
        using (var factory = CreateFactory())
        using (var organizer = await SignInAsync(factory, DemoData.OrganizerId))
        using (var attendee = await SignInAsync(factory, DemoData.AttendeeOneId))
        {
            using var created = await organizer.PostAsJsonAsync("/api/v1/events", EventInput("Design Workshop", 5));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var draft = (await ReadAsync(created)).GetProperty("data");
            Assert.Equal("Draft", draft.GetProperty("status").GetString());
            id = draft.GetProperty("id").GetInt32();

            using var hidden = await attendee.GetAsync($"/api/v1/events/{id}");
            Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
            using var forbidden = await attendee.PutAsync($"/api/v1/events/{id}/publish", null);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            using var published = await organizer.PutAsync($"/api/v1/events/{id}/publish", null);
            Assert.Equal(HttpStatusCode.OK, published.StatusCode);
            using var saved = await organizer.PutAsJsonAsync($"/api/v1/events/{id}/checklist",
                new { items = new[] { new { text = "Book the lab" }, new { text = "Confirm the projector" } } });
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            using var invalid = await organizer.PutAsJsonAsync($"/api/v1/events/{id}/checklist",
                new { items = new[] { new { text = "Late item", dueAtUtc = DateTimeOffset.UtcNow.AddDays(30) } } });
            await AssertErrorAsync(invalid, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        }

        using var restarted = CreateFactory();
        using var reader = await SignInAsync(restarted, DemoData.AttendeeOneId);
        using var owner = await SignInAsync(restarted, DemoData.OrganizerId);
        using var visible = await reader.GetAsync($"/api/v1/events/{id}");
        visible.EnsureSuccessStatusCode();
        Assert.Equal("Published", (await ReadAsync(visible)).GetProperty("data").GetProperty("status").GetString());
        using var checklist = await owner.GetAsync($"/api/v1/events/{id}/checklist");
        checklist.EnsureSuccessStatusCode();
        var items = (await ReadAsync(checklist)).GetProperty("data").GetProperty("items");
        Assert.Equal(2, items.GetArrayLength());
        Assert.Equal("Book the lab", items[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task LastSeatIsAllocatedOnceAndCancellationReleasesIt()
    {
        using var factory = CreateFactory();
        using var organizer = await SignInAsync(factory, DemoData.OrganizerId);
        using var first = await SignInAsync(factory, DemoData.AttendeeOneId);
        using var second = await SignInAsync(factory, DemoData.AttendeeTwoId);
        using var created = await organizer.PostAsJsonAsync("/api/v1/events", EventInput("Last Seat", 1));
        created.EnsureSuccessStatusCode();
        var id = (await ReadAsync(created)).GetProperty("data").GetProperty("id").GetInt32();
        using var published = await organizer.PutAsync($"/api/v1/events/{id}/publish", null);
        published.EnsureSuccessStatusCode();

        var route = $"/api/v1/events/{id}/registrations";
        var attempts = await Task.WhenAll(Task.Run(() => first.PostAsync(route, null)),
            Task.Run(() => second.PostAsync(route, null)));
        using var firstResult = attempts[0];
        using var secondResult = attempts[1];
        var firstWon = firstResult.StatusCode == HttpStatusCode.Created;
        var winner = firstWon ? first : second;
        var loser = firstWon ? second : first;
        var accepted = firstWon ? firstResult : secondResult;
        var rejected = firstWon ? secondResult : firstResult;
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        await AssertErrorAsync(rejected, HttpStatusCode.Conflict, "EVENT_FULL");
        var registrationId = (await ReadAsync(accepted)).GetProperty("data").GetProperty("id").GetInt32();
        var cancel = $"/api/v1/registrations/{registrationId}/cancel";

        using var duplicate = await winner.PostAsync(route, null);
        await AssertErrorAsync(duplicate, HttpStatusCode.Conflict, "ALREADY_REGISTERED");
        using var otherCancellation = await loser.PutAsync(cancel, null);
        await AssertErrorAsync(otherCancellation, HttpStatusCode.NotFound, "NOT_FOUND");
        using var cancelled = await winner.PutAsync(cancel, null);
        cancelled.EnsureSuccessStatusCode();
        using var repeated = await winner.PutAsync(cancel, null);
        repeated.EnsureSuccessStatusCode();
        using var reactivated = await winner.PostAsync(route, null);
        Assert.Equal(HttpStatusCode.OK, reactivated.StatusCode);
        Assert.Equal(registrationId, (await ReadAsync(reactivated)).GetProperty("data").GetProperty("id").GetInt32());
        using var history = await winner.GetAsync("/api/v1/registrations/me");
        history.EnsureSuccessStatusCode();
        Assert.Contains((await ReadAsync(history)).GetProperty("data").EnumerateArray(),
            item => item.GetProperty("id").GetInt32() == registrationId);
        var metrics = await organizer.GetStringAsync("/metrics");
        Assert.Contains("clubflow_registration_capacity_rejections_total 1", metrics);
    }

    [Fact]
    public async Task CapacityReductionAndNormalizedDuplicateLeaveEventUnchanged()
    {
        using var factory = CreateFactory();
        using var organizer = await SignInAsync(factory, DemoData.OrganizerId);
        using var first = await SignInAsync(factory, DemoData.AttendeeOneId);
        using var second = await SignInAsync(factory, DemoData.AttendeeTwoId);
        var start = DateTimeOffset.UtcNow.AddDays(2);
        object EventFields(string title, int capacity) => new
        {
            title, capacity, description = "Workshop", location = "Room 210",
            startTimeUtc = start, endTimeUtc = start.AddHours(1)
        };
        using var created = await organizer.PostAsJsonAsync("/api/v1/events", EventFields("Research Skills", 2));
        created.EnsureSuccessStatusCode();
        var id = (await ReadAsync(created)).GetProperty("data").GetProperty("id").GetInt32();
        using var duplicate = await organizer.PostAsJsonAsync("/api/v1/events", EventFields("  research skills  ", 3));
        await AssertErrorAsync(duplicate, HttpStatusCode.Conflict, "DUPLICATE_EVENT");
        using var published = await organizer.PutAsync($"/api/v1/events/{id}/publish", null);
        published.EnsureSuccessStatusCode();
        using var seatOne = await first.PostAsync($"/api/v1/events/{id}/registrations", null);
        using var seatTwo = await second.PostAsync($"/api/v1/events/{id}/registrations", null);
        Assert.Equal(HttpStatusCode.Created, seatOne.StatusCode);
        Assert.Equal(HttpStatusCode.Created, seatTwo.StatusCode);

        using var reduction = await organizer.PutAsJsonAsync($"/api/v1/events/{id}", EventFields("Research Skills", 1));
        await AssertErrorAsync(reduction, HttpStatusCode.Conflict, "CAPACITY_BELOW_REGISTRATIONS");
        using var details = await organizer.GetAsync($"/api/v1/events/{id}");
        details.EnsureSuccessStatusCode();
        var data = (await ReadAsync(details)).GetProperty("data");
        Assert.Equal(2, data.GetProperty("capacity").GetInt32());
        Assert.Equal(0, data.GetProperty("availableSeats").GetInt32());
    }

    [Fact]
    public async Task ChecklistAiUsesEventContextAndLeavesApprovalToOrganizer()
    {
        var provider = new ChecklistFixture(prompt => prompt.Instruction is null
            ? """{"items":[{"text":"Book a room","dueAtUtc":null}]}"""
            : """{"items":[{"text":"Reserve one room","dueAtUtc":null}]}""");
        using var factory = CreateFactory(provider);
        using var organizer = await SignInAsync(factory, DemoData.OrganizerId);
        using var attendee = await SignInAsync(factory, DemoData.AttendeeOneId);
        const string route = "/api/v1/events/1/checklist";

        using var forbidden = await attendee.PostAsync(route + "/draft", null);
        await AssertErrorAsync(forbidden, HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Null(provider.LastPrompt);
        using var draft = await organizer.PostAsync(route + "/draft", null);
        draft.EnsureSuccessStatusCode();
        Assert.Equal("Campus API Design Workshop", provider.LastPrompt?.Title);
        var items = (await ReadAsync(draft)).GetProperty("data").GetProperty("items");

        using var badInstruction = await organizer.PostAsJsonAsync(route + "/revise", new { items, instruction = "   " });
        await AssertErrorAsync(badInstruction, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        using var revised = await organizer.PostAsJsonAsync(route + "/revise", new { items, instruction = "Use one room" });
        revised.EnsureSuccessStatusCode();
        Assert.Equal("Use one room", provider.LastPrompt?.Instruction);
        Assert.Equal("Book a room", Assert.Single(provider.LastPrompt!.CurrentItems!).Text);
        var revisedData = (await ReadAsync(revised)).GetProperty("data");

        using var beforeApproval = await organizer.GetAsync(route);
        Assert.Empty((await ReadAsync(beforeApproval)).GetProperty("data").GetProperty("items").EnumerateArray());
        using var approved = await organizer.PutAsJsonAsync(route, revisedData);
        approved.EnsureSuccessStatusCode();
        using var persisted = await organizer.GetAsync(route);
        var saved = Assert.Single((await ReadAsync(persisted)).GetProperty("data").GetProperty("items").EnumerateArray());
        Assert.Equal("Reserve one room", saved.GetProperty("text").GetString());
    }

    [Fact]
    public async Task ChecklistAiRejectsBadOutputAndTimeoutsAndCountsFallbacks()
    {
        var badOutputs = new Queue<string?>([
            null,
            "not JSON",
            """{"items":[]}""",
            """{"items":[{"text":"Too late","dueAtUtc":"2200-01-01T00:00:00Z"}]}""",
            """{"items":[{"text":"   ","dueAtUtc":null}]}""",
            """{"items":[{"text":"No offset","dueAtUtc":"2020-01-01T00:00:00"}]}"""
        ]);
        var provider = new ChecklistFixture(_ => badOutputs.TryDequeue(out var output)
            ? output
            : throw new TaskCanceledException("Simulated provider timeout."));
        using var factory = CreateFactory(provider);
        using var organizer = await SignInAsync(factory, DemoData.OrganizerId);
        const string route = "/api/v1/events/1/checklist";
        var total = badOutputs.Count + 1;
        var before = await ReadFallbacksAsync(organizer);
        using var saved = await organizer.PutAsJsonAsync(route, new { items = new[] { new { text = "Manual entry" } } });
        saved.EnsureSuccessStatusCode();

        for (var index = 0; index < total; index++)
        {
            using var failure = await organizer.PostAsync(route + "/draft", null);
            await AssertErrorAsync(failure, HttpStatusCode.ServiceUnavailable, "AI_UNAVAILABLE");
        }

        using var existing = await organizer.GetAsync(route);
        var original = Assert.Single((await ReadAsync(existing)).GetProperty("data").GetProperty("items").EnumerateArray());
        Assert.Equal("Manual entry", original.GetProperty("text").GetString());
        using var updated = await organizer.PutAsJsonAsync(route, new { items = new[] { new { text = "Manual edit" } } });
        updated.EnsureSuccessStatusCode();
        Assert.Equal(total, await ReadFallbacksAsync(organizer) - before);
    }

    private static async Task<int> ReadFallbacksAsync(HttpClient client)
    {
        const string name = "clubflow_ai_checklist_fallbacks_total ";
        var metrics = await client.GetStringAsync("/metrics");
        var line = metrics.Split('\n').FirstOrDefault(value => value.StartsWith(name, StringComparison.Ordinal));
        return line is null ? 0 : int.Parse(line[name.Length..], System.Globalization.CultureInfo.InvariantCulture);
    }

    private WebApplicationFactory<Program> CreateFactory(IChecklistProvider? provider = null) => new WebApplicationFactory<Program>()
        .WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:ClubFlow", $"Data Source={Path.Combine(_directory, "test.db")}");
            builder.UseSetting("Demo:Password", FixturePassword);
            if (provider is not null)
            {
                builder.ConfigureTestServices(services => services.AddSingleton(provider));
            }
        });

    private sealed class ChecklistFixture(Func<ChecklistPrompt, string?> respond) : IChecklistProvider
    {
        public ChecklistPrompt? LastPrompt { get; private set; }

        public Task<string?> GenerateAsync(ChecklistPrompt prompt, CancellationToken cancellationToken)
        {
            LastPrompt = prompt;
            return Task.FromResult(respond(prompt));
        }
    }

    private const string FixturePassword = "Test-only-fixture-9!";

    private static async Task<HttpClient> SignInAsync(WebApplicationFactory<Program> factory, string user)
    {
        var email = user switch
        {
            DemoData.OrganizerId => "organizer@example.test",
            DemoData.AttendeeOneId => "attendee1@example.test",
            DemoData.AttendeeTwoId => "attendee2@example.test",
            _ => throw new ArgumentException("Unknown fixture user.", nameof(user))
        };
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await RefreshRequestTokenAsync(client);
        using var signIn = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = FixturePassword });
        signIn.EnsureSuccessStatusCode();
        await RefreshRequestTokenAsync(client);
        return client;
    }

    private static async Task RefreshRequestTokenAsync(HttpClient client)
    {
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using var csrf = await client.GetAsync("/api/v1/auth/csrf");
        csrf.EnsureSuccessStatusCode();
        var token = (await ReadAsync(csrf)).GetProperty("data").GetProperty("requestToken").GetString();
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token);
    }

    private static object EventInput(string title, int capacity) => new
    {
        title, capacity, description = "A campus test event.", location = "Room 208",
        startTimeUtc = DateTimeOffset.UtcNow.AddDays(2), endTimeUtc = DateTimeOffset.UtcNow.AddDays(2).AddHours(1)
    };

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await ReadAsync(response)).GetProperty("error").GetProperty("code").GetString());
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }

}
