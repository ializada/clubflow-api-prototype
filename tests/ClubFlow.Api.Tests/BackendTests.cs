using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using ClubFlow.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace ClubFlow.Api.Tests;

public sealed class BackendTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("clubflow-test-").FullName;

    [Fact]
    public async Task EventAndApprovedChecklistSurviveRestart()
    {
        int id;
        using (var factory = CreateFactory())
        using (var organizer = CreateClient(factory, DemoData.OrganizerId))
        using (var attendee = CreateClient(factory, DemoData.AttendeeOneId))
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
        using var reader = CreateClient(restarted, DemoData.AttendeeOneId);
        using var owner = CreateClient(restarted, DemoData.OrganizerId);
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
        using var organizer = CreateClient(factory, DemoData.OrganizerId);
        using var first = CreateClient(factory, DemoData.AttendeeOneId);
        using var second = CreateClient(factory, DemoData.AttendeeTwoId);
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
        using var organizer = CreateClient(factory, DemoData.OrganizerId);
        using var first = CreateClient(factory, DemoData.AttendeeOneId);
        using var second = CreateClient(factory, DemoData.AttendeeTwoId);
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

    private WebApplicationFactory<Program> CreateFactory() => new WebApplicationFactory<Program>()
        .WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:ClubFlow", $"Data Source={Path.Combine(_directory, "test.db")}");
            builder.UseSetting("Demo:Password", "Test-only-fixture-9!");
            builder.ConfigureTestServices(services => services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = TestAuthentication.SchemeName;
                options.DefaultChallengeScheme = TestAuthentication.SchemeName;
                options.DefaultForbidScheme = TestAuthentication.SchemeName;
            }).AddScheme<AuthenticationSchemeOptions, TestAuthentication>(TestAuthentication.SchemeName, _ => { }));
        });

    private static HttpClient CreateClient(WebApplicationFactory<Program> factory, string user)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Identity", user);
        return client;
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

    private sealed class TestAuthentication(
        IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "IntegrationTests";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var id = Request.Headers["X-Test-Identity"].ToString();
            var role = id switch
            {
                DemoData.OrganizerId => DemoData.OrganizerRole,
                DemoData.AttendeeOneId or DemoData.AttendeeTwoId => DemoData.AttendeeRole,
                _ => null
            };
            if (role is null)
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }
            var claims = new[] { new Claim(ClaimTypes.NameIdentifier, id), new Claim(ClaimTypes.Role, role) };
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(
                new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName)), SchemeName)));
        }
    }
}
