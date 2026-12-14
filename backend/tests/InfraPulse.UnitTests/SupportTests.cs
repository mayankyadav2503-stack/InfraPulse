using InfraPulse.Application.Common;
using InfraPulse.Domain;
using InfraPulse.Domain.Entities;
using InfraPulse.Infrastructure.Files;
using InfraPulse.Infrastructure.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace InfraPulse.UnitTests;

public class ComplaintNumberTests
{
    [Theory]
    [InlineData(2026, 1, "IP-2026-000001")]
    [InlineData(2026, 42, "IP-2026-000042")]
    [InlineData(2027, 1234567, "IP-2027-1234567")]
    public void Formats_with_year_and_zero_padded_sequence(int year, long seq, string expected)
    {
        Assert.Equal(expected, ComplaintNumber.Format(year, seq));
        Assert.True(ComplaintNumber.IsValid(expected));
    }

    [Fact]
    public void Rejects_invalid_sequence() => Assert.Throws<ArgumentOutOfRangeException>(() => ComplaintNumber.Format(2026, 0));

    [Theory]
    [InlineData("IP-26-000001")]
    [InlineData("XX-2026-000001")]
    [InlineData(null)]
    public void Detects_invalid_numbers(string? value) => Assert.False(ComplaintNumber.IsValid(value));
}

public class ValidatorTests
{
    [Fact]
    public void Collects_errors_per_field()
    {
        var ex = Assert.Throws<ValidationException>(() => new Validator()
            .Required("title", "  ")
            .Email("email", "not-an-email")
            .Range("latitude", 95, -90, 90)
            .Required("ok", "fine")
            .ThrowIfInvalid());

        Assert.Equal(3, ex.Errors.Count);
        Assert.Contains("title", ex.Errors.Keys);
        Assert.Contains("email", ex.Errors.Keys);
        Assert.Contains("latitude", ex.Errors.Keys);
        Assert.DoesNotContain("ok", ex.Errors.Keys);
    }

    [Fact]
    public void Enforces_length_bounds()
    {
        var v = new Validator().Required("t", "abc", maxLength: 2).Required("u", "a", minLength: 2);
        Assert.False(v.IsValid);
    }

    [Fact]
    public void Valid_input_does_not_throw() =>
        new Validator().Required("a", "value").Email("e", "person@example.test").Range("x", 1, 0, 2).ThrowIfInvalid();
}

/// <summary>
/// Production starter seed (seed/master-data.json) ko check karta hai: galat department code ya service area ke
/// bahar ward centroid hone par pehle deploy ka startup hi fail ho jaata, isliye yeh galti yahin pakadni hai.
/// </summary>
public class MasterDataSeedTests
{
    private sealed record Seed(List<Dept> Departments, List<WardRow> Wards, List<Cat> Categories);
    private sealed record Dept(string Code, string Name);
    private sealed record WardRow(string Code, string Name, double Lat, double Lng);
    private sealed record Cat(string Name, string Department, Priority DefaultPriority);

    private static Seed Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "seed", "master-data.json");
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
        {
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
            ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
        };
        return System.Text.Json.JsonSerializer.Deserialize<Seed>(File.ReadAllText(path), options)!;
    }

    [Fact]
    public void Every_category_routes_to_a_seeded_department()
    {
        var seed = Load();
        var codes = seed.Departments.Select(d => d.Code.ToUpperInvariant()).ToHashSet();
        Assert.NotEmpty(seed.Categories);
        Assert.All(seed.Categories, c => Assert.Contains(c.Department.ToUpperInvariant(), codes));
    }

    [Fact]
    public void Codes_and_names_are_unique()
    {
        var seed = Load();
        Assert.Equal(seed.Departments.Count, seed.Departments.Select(d => d.Code.ToUpperInvariant()).Distinct().Count());
        Assert.Equal(seed.Wards.Count, seed.Wards.Select(w => w.Code.ToUpperInvariant()).Distinct().Count());
        Assert.Equal(seed.Categories.Count, seed.Categories.Select(c => c.Name).Distinct().Count());
    }

    [Fact]
    public void Ward_centroids_are_inside_the_service_area()
    {
        var area = new ServiceAreaOptions();
        Assert.All(Load().Wards, w =>
        {
            Assert.InRange(w.Lat, area.MinLatitude, area.MaxLatitude);
            Assert.InRange(w.Lng, area.MinLongitude, area.MaxLongitude);
        });
    }
}

public class TokenServiceTests
{
    private static JwtTokenService Create() => new(Options.Create(new JwtOptions
    {
        SigningKey = "unit-test-signing-key-0123456789-abcdefghij",
        AccessTokenMinutes = 15,
        RefreshTokenDays = 7,
    }), TimeProvider.System);

    [Fact]
    public void Access_token_carries_role_subject_and_security_stamp()
    {
        var user = new ApplicationUser { Id = Guid.NewGuid(), FullName = "Test", Email = "t@x.example", SecurityStamp = "stamp-1", MustChangePassword = true };
        var result = Create().CreateAccessToken(user, Roles.Officer);
        var jwt = new JsonWebToken(result.Token);

        Assert.Equal(user.Id.ToString(), jwt.GetClaim(AppClaims.Subject).Value);
        Assert.Equal(Roles.Officer, jwt.GetClaim(AppClaims.Role).Value);
        Assert.Equal("stamp-1", jwt.GetClaim(AppClaims.SecurityStamp).Value);
        Assert.Equal("true", jwt.GetClaim(AppClaims.MustChangePassword).Value);
        Assert.InRange(result.ExpiresAt - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(16));
    }

    [Fact]
    public void Refresh_tokens_are_random_and_hashed_deterministically()
    {
        var svc = Create();
        var a = svc.CreateRefreshTokenValue();
        var b = svc.CreateRefreshTokenValue();
        Assert.NotEqual(a, b);
        Assert.True(a.Length >= 80);
        Assert.Equal(svc.Hash(a), svc.Hash(a));
        Assert.NotEqual(a, svc.Hash(a));
    }

    [Fact]
    public void Short_signing_key_is_refused() =>
        Assert.Throws<InvalidOperationException>(() => new JwtOptions { SigningKey = "too-short" }.GetKey());
}

public class LocalFileStorageTests
{
    [Theory]
    [InlineData("../escape.txt")]
    [InlineData("/etc/passwd")]
    [InlineData("a/../../b")]
    public async Task Rejects_path_traversal(string key)
    {
        var storage = new LocalFileStorage(Options.Create(new StorageOptions { RootPath = Path.Combine(Path.GetTempPath(), "ip-tests-" + Guid.NewGuid()) }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => storage.SaveAsync(key, [1], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Round_trips_content()
    {
        var storage = new LocalFileStorage(Options.Create(new StorageOptions { RootPath = Path.Combine(Path.GetTempPath(), "ip-tests-" + Guid.NewGuid()) }));
        var ct = TestContext.Current.CancellationToken;
        await storage.SaveAsync("complaints/a/b.jpg", [1, 2, 3], ct);
        await using var s = await storage.OpenReadAsync("complaints/a/b.jpg", ct);
        Assert.NotNull(s);
        Assert.Equal(3, s!.Length);
    }
}
