using System.Text.Json.Serialization;
using ClubFlow.Api.Ai;
using ClubFlow.Api.Authentication;
using ClubFlow.Api.Data;
using ClubFlow.Api.Responses;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Prometheus;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("ClubFlow");
if (string.IsNullOrWhiteSpace(connectionString))
{
    var dataDirectory = Path.Combine(builder.Environment.ContentRootPath, "App_Data");
    Directory.CreateDirectory(dataDirectory);
    connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = Path.Combine(dataDirectory, "clubflow.db")
    }.ToString();
}

var sqlite = new SqliteConnectionStringBuilder(connectionString) { ForeignKeys = true, DefaultTimeout = 5 };
builder.Services.AddDbContext<ClubFlowDbContext>(options => options.UseSqlite(sqlite.ToString()));
builder.Services.AddIdentity<IdentityUser, IdentityRole>()
    .AddEntityFrameworkStores<ClubFlowDbContext>();
var cookieSecurity = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing")
    ? CookieSecurePolicy.SameAsRequest
    : CookieSecurePolicy.Always;
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "ClubFlow.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = cookieSecurity;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.SuppressReadingTokenFromFormBody = true;
    options.Cookie.Name = "ClubFlow.Csrf";
    options.Cookie.SecurePolicy = cookieSecurity;
});
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient<IChecklistProvider, GeminiChecklistProvider>(client =>
{
    client.BaseAddress = new Uri("https://generativelanguage.googleapis.com/v1beta/");
    client.Timeout = TimeSpan.FromSeconds(12);
    client.MaxResponseContentBufferSize = 64 * 1024;
})
.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
.RedactLoggedHeaders(new[] { "x-goog-api-key" });
builder.Services.AddScoped<ChecklistSuggestions>();
builder.Services.AddControllers(options => options.Filters.Add<ValidateApiAntiforgery>())
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.NumberHandling = JsonNumberHandling.Strict;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = ValidationErrorResponseFactory.Create;
    });
builder.Services.AddAuthorization();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<ClubFlowDbContext>();
    await database.Database.MigrateAsync();
    var demoPassword = app.Configuration["Demo:Password"];
    if ((app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
        && !string.IsNullOrWhiteSpace(demoPassword))
    {
        await DemoData.SeedAsync(scope.ServiceProvider, demoPassword);
    }
}

app.UseMiddleware<ApiMetricsMiddleware>();
app.UseMiddleware<ApiErrorMiddleware>();
app.UseStatusCodePages(async context =>
{
    var response = context.HttpContext.Response;
    var error = response.StatusCode switch
    {
        401 => new ApiError("UNAUTHORIZED", "Authentication is required."),
        403 => new ApiError("FORBIDDEN", "You do not have permission to perform this action."),
        404 => new ApiError("NOT_FOUND", "The resource was not found."),
        405 => new ApiError("METHOD_NOT_ALLOWED", "The HTTP method is not allowed for this resource."),
        _ => null
    };
    if (error is not null)
    {
        await response.WriteAsJsonAsync(new ApiErrorResponse(error), context.HttpContext.RequestAborted);
    }
});
app.UseAuthentication();
app.UseAuthorization();

app.MapMetrics();
app.MapControllers();

app.Run();

public partial class Program;
