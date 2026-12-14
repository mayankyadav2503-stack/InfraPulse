using System.Text.Json;
using System.Text.Json.Serialization;
using InfraPulse.Application.Common;
using InfraPulse.Domain;
using InfraPulse.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace InfraPulse.IntegrationTests.TestData;

/// <summary>
/// Sirf integration tests ke liye: test users aur complaints load karta hai. Yeh code product (API/Portal) mein ship
/// nahi hota. Master data (departments, wards, categories) production starter seed se aata hai, isliye yahan sirf
/// users aur complaints hain. Complaints real domain lifecycle se drive hote hain, taaki data wahi invariants follow
/// kare jo live data karta hai.
/// </summary>
public sealed class TestDataImporter(
    IAppDbContext db,
    UserManager<ApplicationUser> userManager,
    IComplaintNumberGenerator numbers,
    IFileStorage storage,
    TimeProvider clock)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static TestPack Load(string path) =>
        JsonSerializer.Deserialize<TestPack>(File.ReadAllText(path), JsonOptions)
        ?? throw new InvalidOperationException("Empty test pack.");

    public async Task ImportAsync(TestPack pack, string userPassword, CancellationToken ct)
    {
        var deptByCode = await db.Departments.ToDictionaryAsync(d => d.Code, ct);

        // ---- users (test password sab ke liye same)
        foreach (var u in pack.Users)
        {
            if (await userManager.FindByEmailAsync(u.Email) is not null) continue;
            int? deptId = null;
            if (Roles.RequiresDepartment(u.Role))
                deptId = deptByCode[u.Department!.ToUpperInvariant()].Id;
            var user = new ApplicationUser
            {
                Id = Guid.CreateVersion7(),
                UserName = u.Email,
                Email = u.Email,
                EmailConfirmed = true,
                FullName = u.FullName,
                PhoneNumber = u.Phone,
                DepartmentId = deptId,
                CreatedAt = clock.GetUtcNow(),
            };
            var created = await userManager.CreateAsync(user, userPassword);
            if (!created.Succeeded)
                throw new InvalidOperationException($"Test user '{u.Email}': {string.Join(" ", created.Errors.Select(e => e.Description))}");
            await userManager.AddToRoleAsync(user, u.Role);
        }

        // ---- complaints, domain lifecycle ke through
        var categories = await db.Categories.ToDictionaryAsync(c => c.Name, ct);
        var wardByCode = await db.Wards.ToDictionaryAsync(w => w.Code, ct);
        var now = clock.GetUtcNow();

        foreach (var f in pack.Complaints)
        {
            var citizen = await userManager.FindByEmailAsync(f.Citizen) ?? throw new InvalidOperationException($"'{f.Title}': unknown citizen.");
            var category = categories[f.Category];
            var ward = wardByCode[f.Ward.ToUpperInvariant()];

            var t0 = now.AddDays(-Math.Max(0, f.DaysAgo)).AddHours(-1);
            // Har step ka time t0 ke baad, lekin "now" se aage kabhi nahi (future timestamps se overdue logic bigadta hai).
            DateTimeOffset At(double hours) { var t = t0.AddHours(hours); return t < now ? t : now.AddMinutes(-1); }

            var number = await numbers.NextAsync(t0, ct);
            var complaint = Complaint.Create(number, f.Title, f.Description, category, ward.Id, f.Lat, f.Lng, f.Address,
                new Actor(citizen.Id, Roles.Citizen), t0);
            await AddPhotoAsync(complaint, null, PhotoKind.Report, citizen.Id, t0, ct);

            await DriveAsync(complaint, f, category.DepartmentId, At, ct);
            await RouteAndCallAsync(complaint, f, category.DepartmentId, At, ct);

            db.Complaints.Add(complaint);
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task DriveAsync(Complaint c, TestComplaint f, int deptId, Func<double, DateTimeOffset> at, CancellationToken ct)
    {
        var stage = f.Stage.Trim().ToLowerInvariant();
        if (stage == "submitted") return;

        var officer = await FirstInRoleAsync(Roles.Officer, deptId, null, ct);
        var officerActor = new Actor(officer.Id, Roles.Officer);

        if (stage == "rejected")
        {
            c.Reject(officerActor, "Duplicate of an existing report.", at(3));
            return;
        }

        var priority = f.Priority ?? Priority.Medium;
        c.Verify(officerActor, priority, await HoursAsync(priority, ct), at(3));
        if (stage == "verified") return;

        var worker = await FirstInRoleAsync(Roles.FieldWorker, deptId, f.Worker, ct);
        var workerActor = new Actor(worker.Id, Roles.FieldWorker);
        var a = c.Assign(worker.Id, officerActor, "Please inspect and resolve.", at(6));
        if (stage == "assigned") return;

        c.AcceptAssignment(a.Id, workerActor, at(8));
        c.StartWork(a.Id, workerActor, at(24));
        await AddPhotoAsync(c, a.Id, PhotoKind.Before, worker.Id, at(24), ct);
        a.WorkLogs.Add(new WorkLog { Id = Guid.CreateVersion7(), AssignmentId = a.Id, AuthorId = worker.Id, Note = "Site inspected; materials requested.", CreatedAt = at(25) });
        if (stage == "in_progress") return;

        await AddPhotoAsync(c, a.Id, PhotoKind.After, worker.Id, at(48), ct);
        c.SubmitForReview(a.Id, workerActor, "Work completed.", at(48));
        if (stage == "pending_review") return;

        c.ReviewCompletion(officerActor, true, "Verified on site photos.", at(60));
        if (stage == "reopened")
            c.Reopen(officerActor, "Issue recurred after resolution.", await HoursAsync(priority, ct), at(80));
    }

    // Policies startup par EnsurePoliciesAsync se ban chuki hoti hain, isliye har priority ka row milta hai.
    private Task<int> HoursAsync(Priority priority, CancellationToken ct) =>
        db.ResolutionPolicies.Where(p => p.Priority == priority).Select(p => p.ResolutionHours).SingleAsync(ct);

    /// <summary>Optional: ticket ko handling officer ko route karta hai (admin ki tarah) aur ek call log karta hai.</summary>
    private async Task RouteAndCallAsync(Complaint c, TestComplaint f, int deptId, Func<double, DateTimeOffset> at, CancellationToken ct)
    {
        if (f.HandlingOfficer is null) return;
        var officer = await FirstInRoleAsync(Roles.Officer, deptId, f.HandlingOfficer, ct);
        c.AssignHandlingOfficer(new Actor(Guid.Empty, Roles.Administrator), officer.Id, at(4));
        if (f.Call is { } outcome)
            c.LogCitizenCall(new Actor(officer.Id, Roles.Officer), outcome, "Called the citizen to confirm the exact location.", at(5));
    }

    private async Task AddPhotoAsync(Complaint c, Guid? assignmentId, PhotoKind kind, Guid uploader, DateTimeOffset when, CancellationToken ct)
    {
        var jpeg = TestJpeg();
        var id = Guid.CreateVersion7();
        var key = $"complaints/{c.Id:N}/{id:N}.jpg";
        await storage.SaveAsync(key, jpeg, ct);
        c.Photos.Add(new ComplaintPhoto
        {
            Id = id, ComplaintId = c.Id, AssignmentId = assignmentId, Kind = kind, StorageKey = key,
            ContentType = "image/jpeg", Width = 64, Height = 48, SizeBytes = jpeg.LongLength,
            UploadedById = uploader, UploadedAt = when,
        });
    }

    // Plain-colour JPEG: photo endpoints ko test karne ke liye real image bytes chahiye, content koi matter nahi karta.
    private static byte[] TestJpeg()
    {
        using var bmp = new SKBitmap(64, 48);
        bmp.Erase(SKColors.SlateGray);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Jpeg, 80);
        return data.ToArray();
    }

    private async Task<ApplicationUser> FirstInRoleAsync(string role, int deptId, string? preferredEmail, CancellationToken ct)
    {
        var roleId = db.Roles.Where(r => r.Name == role).Select(r => r.Id);
        var query = db.Users.Where(u => u.IsActive && u.DepartmentId == deptId && db.UserRoles.Any(ur => ur.UserId == u.Id && roleId.Contains(ur.RoleId)));
        if (preferredEmail is not null)
        {
            var normalized = preferredEmail.ToUpperInvariant();
            var preferred = await query.FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, ct);
            if (preferred is not null) return preferred;
        }
        return await query.OrderBy(u => u.Email).FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"No {role} in department {deptId}.");
    }
}

/// <summary>Test pack format: sirf users aur complaints (master data starter seed se aata hai).</summary>
public sealed class TestPack
{
    public List<TestUser> Users { get; set; } = [];
    public List<TestComplaint> Complaints { get; set; } = [];
}

public sealed record TestUser(string FullName, string Email, string Role, string? Department, string? Phone = null);

/// <summary>
/// Ek complaint aur woh stage jahan tak usse real domain model se le jaana hai:
/// submitted | verified | rejected | assigned | in_progress | pending_review | resolved | reopened.
/// </summary>
public sealed record TestComplaint(
    string Citizen, string Title, string Description, string Category, string Ward,
    double Lat, double Lng, string? Address, int DaysAgo, string Stage, Priority? Priority, string? Worker,
    string? HandlingOfficer = null, CallOutcome? Call = null);
