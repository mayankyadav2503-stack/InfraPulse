using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using InfraPulse.Infrastructure.Persistence;
using InfraPulse.IntegrationTests.TestData;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace InfraPulse.IntegrationTests;

/// <summary>
/// Hosts the real API in-process against a throw-away SQL Server database (created, migrated, seeded with the
/// starter master data plus the test-only users and complaints from TestData/test-pack.json, then dropped). Requires INFRAPULSE_TEST_SQL, e.g.
/// <c>Server=localhost,1433;User Id=sa;Password=...;TrustServerCertificate=True</c>. Tests are skipped when unset.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestPassword = "Test-Pass-2026";
    public const string AdminEmail = "admin@infrapulse.example";
    public const string AdminBootstrapPassword = "Bootstrap-Admin-2026";

    public static readonly string? ServerConnection = Environment.GetEnvironmentVariable("INFRAPULSE_TEST_SQL");
    public static bool Enabled => !string.IsNullOrWhiteSpace(ServerConnection);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly string _database = $"InfraPulse_Test_{Guid.NewGuid():N}";
    private readonly string _storage = Path.Combine(Path.GetTempPath(), "infrapulse-it-" + Guid.NewGuid().ToString("N"));

    public ApiFactory()
    {
        if (!Enabled) return;
        // Environment variables are visible to WebApplication.CreateBuilder (read before Build()).
        Set("ConnectionStrings__InfraPulse", $"{ServerConnection!.TrimEnd(';')};Database={_database}");
        Set("Jwt__SigningKey", "integration-test-signing-key-0123456789-abcdef");
        Set("Auth__SecureCookies", "false");
        Set("Bootstrap__AdminEmail", AdminEmail);
        Set("Bootstrap__AdminPassword", AdminBootstrapPassword);
        Set("Storage__RootPath", _storage);
        Set("RateLimiting__AuthPermitPerMinute", "10000");
        Set("Serilog__WriteTo__1__Args__path", Path.Combine(_storage, "logs", "it-.log"));
    }

    private static void Set(string key, string value) => Environment.SetEnvironmentVariable(key, value);

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment("Testing");

    public async ValueTask InitializeAsync()
    {
        if (!Enabled) return;
        _ = Server; // host boot hota hai: migrate + roles + admin + starter master data
        // Test users aur complaints sirf yahin load hote hain; product mein aisa koi seed nahi hai.
        using var scope = Services.CreateScope();
        var pack = TestDataImporter.Load(Path.Combine(AppContext.BaseDirectory, "TestData", "test-pack.json"));
        await ActivatorUtilities.CreateInstance<TestDataImporter>(scope.ServiceProvider).ImportAsync(pack, TestPassword, CancellationToken.None);
    }

    public override async ValueTask DisposeAsync()
    {
        if (Enabled)
        {
            using (var scope = Services.CreateScope())
                await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
            try { Directory.Delete(_storage, true); } catch (IOException) { }
        }
        await base.DisposeAsync();
    }

    public async Task<HttpClient> ClientForAsync(string email, string? password = null)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password = password ?? TestPassword });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());
        return client;
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}

internal static class HttpExtensions
{
    public static async Task<JsonElement> JsonAsync(this HttpResponseMessage r) =>
        await r.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json);

    public static Task<HttpResponseMessage> PostJsonAsync(this HttpClient c, string url, object body) =>
        c.PostAsJsonAsync(url, body, ApiFactory.Json);

    public static Task<HttpResponseMessage> PutJsonAsync(this HttpClient c, string url, object body) =>
        c.PutAsJsonAsync(url, body, ApiFactory.Json);

    public static MultipartFormDataContent ImageForm(byte[]? bytes = null)
    {
        var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes ?? TestImages.Png());
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(file, "file", "photo.png");
        return content;
    }
}

internal static class TestImages
{
    public static byte[] Png()
    {
        using var bmp = new SkiaSharp.SKBitmap(16, 12);
        bmp.Erase(SkiaSharp.SKColors.OrangeRed);
        using var img = SkiaSharp.SKImage.FromBitmap(bmp);
        using var data = img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
