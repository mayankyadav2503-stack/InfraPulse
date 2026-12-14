using InfraPulse.Application.Common;
using System.Text.Json;
using System.Text.Json.Serialization;
using InfraPulse.Domain;
using InfraPulse.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InfraPulse.Infrastructure.Persistence;

/// <summary>
/// Startup tasks: apply migrations, ensure the four fixed roles and default resolution policies, bootstrap the
/// first administrator from configuration (no hard-coded credentials), and seed the starter master data
/// (departments, wards, categories) on an empty database.
/// </summary>
public static partial class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var config = sp.GetRequiredService<IConfiguration>();
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseInitializer));
        var db = sp.GetRequiredService<AppDbContext>();

        if (config.GetValue("Database:ApplyMigrations", true))
            await MigrateWithRetryAsync(db, logger, ct);

        await EnsureRolesAsync(sp.GetRequiredService<RoleManager<IdentityRole<Guid>>>());
        await EnsurePoliciesAsync(db, ct);
        await BootstrapAdminAsync(sp, config, logger, ct);

        if (config.GetValue("Seed:MasterData", true))
            await SeedMasterDataAsync(sp, config, logger, ct);
    }

    private static async Task MigrateWithRetryAsync(AppDbContext db, ILogger logger, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.Database.MigrateAsync(ct);
                LogMigrated(logger);
                return;
            }
            catch (Exception ex) when (attempt < 20 && ex is Microsoft.Data.SqlClient.SqlException or InvalidOperationException)
            {
                LogWaiting(logger, attempt, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
            }
        }
    }

    private static async Task EnsureRolesAsync(RoleManager<IdentityRole<Guid>> roles)
    {
        foreach (var role in Roles.All)
        {
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole<Guid>(role) { Id = Guid.CreateVersion7() });
        }
    }

    private static async Task EnsurePoliciesAsync(AppDbContext db, CancellationToken ct)
    {
        var existing = await db.ResolutionPolicies.Select(p => p.Priority).ToListAsync(ct);
        foreach (var p in Enum.GetValues<Priority>().Except(existing))
            db.ResolutionPolicies.Add(new ResolutionPolicy { Priority = p, ResolutionHours = DefaultHours(p) });
        await db.SaveChangesAsync(ct);
    }

    private static int DefaultHours(Priority p) => p switch
    {
        Priority.Critical => 24,
        Priority.High => 72,
        Priority.Medium => 168,
        _ => 336,
    };

    private static async Task BootstrapAdminAsync(IServiceProvider sp, IConfiguration config, ILogger logger, CancellationToken ct)
    {
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        if ((await users.GetUsersInRoleAsync(Roles.Administrator)).Count > 0) return;

        var email = config["Bootstrap:AdminEmail"];
        var password = config["Bootstrap:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            LogNoAdmin(logger);
            return;
        }

        var admin = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = config["Bootstrap:AdminName"] ?? "System Administrator",
            // The bootstrap password is single-use: it must be changed at first sign-in.
            MustChangePassword = true,
            CreatedAt = sp.GetRequiredService<TimeProvider>().GetUtcNow(),
        };
        var result = await users.CreateAsync(admin, password);
        if (!result.Succeeded)
        {
            LogAdminFailed(logger, string.Join("; ", result.Errors.Select(e => e.Description)));
            return;
        }
        await users.AddToRoleAsync(admin, Roles.Administrator);
        await sp.GetRequiredService<IAuditLog>().WriteAsync(AuditEvents.AdminBootstrapped, admin.Id, "System", "User", admin.Id.ToString(), ct: ct);
        LogAdminCreated(logger);
    }

    /// <summary>
    /// Starter master data sirf tab load hota hai jab departments, wards aur categories teeno tables khaali hon,
    /// yaani pehli baar deploy par. Uske baad admin Master data page se sab edit karta hai, aur restart par
    /// yeh seed admin ke changes ko kabhi overwrite nahi karta.
    /// </summary>
    private static async Task SeedMasterDataAsync(IServiceProvider sp, IConfiguration config, ILogger logger, CancellationToken ct)
    {
        var db = sp.GetRequiredService<AppDbContext>();
        if (await db.Departments.AnyAsync(ct) || await db.Wards.AnyAsync(ct) || await db.Categories.AnyAsync(ct)) return;

        var env = sp.GetRequiredService<IHostEnvironment>();
        var relative = config["Seed:MasterDataPath"] ?? "seed/master-data.json";
        // Path absolute bhi ho sakta hai; relative ho to content root aur phir app folder mein dhoondte hain.
        var path = Path.IsPathRooted(relative) ? relative : new[] { env.ContentRootPath, AppContext.BaseDirectory }
            .Select(root => Path.Combine(root, relative))
            .FirstOrDefault(File.Exists) ?? Path.Combine(env.ContentRootPath, relative);
        if (!File.Exists(path))
        {
            LogMasterDataMissing(logger, path);
            return;
        }

        var seed = JsonSerializer.Deserialize<MasterDataSeed>(await File.ReadAllTextAsync(path, ct), SeedJson)
            ?? throw new InvalidOperationException($"Master data seed '{path}' is empty.");

        foreach (var d in seed.Departments)
            db.Departments.Add(new Department { Code = d.Code.Trim().ToUpperInvariant(), Name = d.Name.Trim() });
        foreach (var w in seed.Wards)
            db.Wards.Add(new Ward { Code = w.Code.Trim().ToUpperInvariant(), Name = w.Name.Trim(), CentroidLatitude = w.Lat, CentroidLongitude = w.Lng });
        await db.SaveChangesAsync(ct);

        // Category apne department ke code se link hoti hai; galat code ho to startup fail karna behtar hai,
        // warna citizens ko ek aisi category dikhegi jo kisi department tak route hi nahi hoti.
        var deptByCode = await db.Departments.ToDictionaryAsync(d => d.Code, ct);
        foreach (var c in seed.Categories)
        {
            if (!deptByCode.TryGetValue(c.Department.Trim().ToUpperInvariant(), out var dept))
                throw new InvalidOperationException($"Master data seed: category '{c.Name}' names unknown department '{c.Department}'.");
            db.Categories.Add(new Category { Name = c.Name.Trim(), DepartmentId = dept.Id, DefaultPriority = c.DefaultPriority });
        }
        await db.SaveChangesAsync(ct);
        LogMasterDataSeeded(logger, seed.Departments.Count, seed.Wards.Count, seed.Categories.Count);
    }

    private static readonly JsonSerializerOptions SeedJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private sealed record MasterDataSeed(List<SeedDepartment> Departments, List<SeedWard> Wards, List<SeedCategory> Categories);
    private sealed record SeedDepartment(string Code, string Name);
    private sealed record SeedWard(string Code, string Name, double Lat, double Lng);
    private sealed record SeedCategory(string Name, string Department, Priority DefaultPriority);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database migrations applied.")]
    private static partial void LogMigrated(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Database not ready (attempt {Attempt}): {Reason}")]
    private static partial void LogWaiting(ILogger logger, int attempt, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No administrator exists and Bootstrap:AdminEmail/AdminPassword are not configured.")]
    private static partial void LogNoAdmin(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Bootstrap administrator could not be created: {Errors}")]
    private static partial void LogAdminFailed(ILogger logger, string errors);

    [LoggerMessage(Level = LogLevel.Information, Message = "Bootstrap administrator created; password change is required at first sign-in.")]
    private static partial void LogAdminCreated(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Master data seed file not found ({Path}); create departments, wards and categories in the admin UI.")]
    private static partial void LogMasterDataMissing(ILogger logger, string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "Starter master data loaded: {Departments} departments, {Wards} wards, {Categories} categories.")]
    private static partial void LogMasterDataSeeded(ILogger logger, int departments, int wards, int categories);
}
