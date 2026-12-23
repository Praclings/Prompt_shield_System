using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PromptShield.Web.Data;
using PromptShield.Web.Models;
using PromptShield.Web.Services;

// Visual Studio can start the app from the project folder, from bin\Debug\net8.0, or
// through IIS Express. Resolve the project folder during development so the database,
// SeedData folder and wwwroot are always the same no matter how the app was started.
static string ResolveDevelopmentContentRoot()
{
    var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (directory is not null)
    {
        if (File.Exists(Path.Combine(directory.FullName, "PromptShield.Web.csproj")))
        {
            return directory.FullName;
        }
        directory = directory.Parent;
    }
    return Directory.GetCurrentDirectory();
}

var isDevelopment = string.Equals(
    Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"),
    Environments.Development,
    StringComparison.OrdinalIgnoreCase);

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = isDevelopment
        ? ResolveDevelopmentContentRoot()
        : Directory.GetCurrentDirectory()
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
                       ?? "Server=(localdb)\\MSSQLLocalDB;Database=PromptShield;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(connectionString));

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedAccount = false;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/Denied";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
});

builder.Services.AddControllersWithViews();

builder.Services.Configure<LlmOptions>(builder.Configuration.GetSection("Llm"));
builder.Services.AddHttpClient("ollama", (sp, client) =>
{
    var options = sp.GetRequiredService<IOptions<LlmOptions>>().Value;
    client.BaseAddress = new Uri(options.OllamaBaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(120);
});

builder.Services.AddSingleton<MockLlmClient>();
builder.Services.AddSingleton<OllamaLlmClient>();
builder.Services.AddSingleton<ILlmClientFactory, LlmClientFactory>();
builder.Services.AddSingleton<ILlmHealthProbe, OllamaHealthProbe>();
builder.Services.AddSingleton<IScorerService, ScorerService>();
builder.Services.AddScoped<IDefenseService, DefenseService>();
builder.Services.AddSingleton<IStatsService, StatsService>();
builder.Services.AddScoped<IFindingService, FindingService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<ITestExecutionService, TestExecutionService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddSingleton<ITestRunQueue, TestRunQueue>();
builder.Services.AddSingleton<ITestRunCancellationRegistry, TestRunCancellationRegistry>();
builder.Services.AddHostedService<TestRunWorker>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// The default Visual Studio profile ("http") exposes no HTTPS endpoint. Redirecting
// then does nothing except log a warning, so only redirect when the host actually
// has an HTTPS endpoint (the "https" profile, IIS Express, or production hosting).
var configuredUrls = app.Configuration["ASPNETCORE_URLS"]
                     ?? app.Configuration["urls"]
                     ?? string.Empty;
var hasHttpsEndpoint =
    !string.IsNullOrWhiteSpace(app.Configuration["ASPNETCORE_HTTPS_PORT"]) ||
    configuredUrls.Contains("https://", StringComparison.OrdinalIgnoreCase);

if (!app.Environment.IsDevelopment() || hasHttpsEndpoint)
{
    app.UseHttpsRedirection();
}

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

await DbSeeder.SeedAsync(app.Services, app.Environment);

app.Run();

public partial class Program
{
}
