using System.Globalization;
using InternHub.Api.Domain.Auth;
using InternHub.Api.Domain.InternshipCandidacies;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Features.Shared;
using InternHub.Domain.Students;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace InternHub.Api.Infrastructure.Persistence.DemoData;

internal sealed class CommonDemoDataSeeder(
    InternHubDbContext db,
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole<Guid>> roles,
    IConfiguration configuration,
    TimeProvider timeProvider) : IDemoDataSeeder
{
    private const int MaximumActiveCandidacies = 5;

    private static readonly (string Title, string Requirements)[] OfferDetails =
    [
        ("Backend Engineering Intern", "C#, ASP.NET Core, SQL"),
        ("Data Engineering Intern", "Python, SQL, Docker"),
        ("Quality Engineering Intern", "C#, Unit Testing, Git"),
        ("Web API Intern", "C#, REST API, PostgreSQL"),
        ("Cloud Engineering Intern", "Docker, Kubernetes, Git"),
        ("Application Developer Intern", ".NET, C#, SQLite"),
        ("Frontend Engineering Intern", "TypeScript, React, Git"),
        ("Data Analytics Intern", "Python, SQL, Pandas"),
        ("Platform Engineering Intern", "Linux, Docker, Git"),
        ("Full Stack Engineering Intern", "C#, TypeScript, PostgreSQL"),
        ("Software Testing Intern", "Python, Unit Testing, Git"),
        ("Database Engineering Intern", "SQL Server, SQL, C#")
    ];

    private static readonly (int StudentIndex, int OfferIndex, InternshipCandidacyStatus Status)[] CandidacyDetails =
    [
        (0, 1, InternshipCandidacyStatus.Shortlisted),
        (0, 2, InternshipCandidacyStatus.Submitted),
        (0, 3, InternshipCandidacyStatus.Rejected),
        (0, 4, InternshipCandidacyStatus.Withdrawn),
        (1, 0, InternshipCandidacyStatus.Submitted),
        (2, 0, InternshipCandidacyStatus.Submitted)
    ];

    public int Order => 10;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var students = DemoSeedIds.Students.Select((student, index) => new DemoAccount(
            student.AccountId, NumberedEmail("student", index), "Student", StudentId: student.StudentId,
            FullName: $"Demo Student {DemoNumber(index)}"));
        var recruiters = DemoSeedIds.Recruiters.Select((recruiter, index) => new DemoAccount(
            recruiter.AccountId, NumberedEmail("recruiter", index), "Recruiter", RecruiterId: recruiter.RecruiterId));
        DemoAccount admin = new(DemoSeedIds.AdminAccountId, "admin@demo.test", "Admin");
        var accounts = students.Concat(recruiters).Append(admin).ToArray();
        EnsureSeparateLegacyAccounts(accounts);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var account in accounts)
        {
            var existing = await EnsureAccountAsync(account, cancellationToken);
            if (account.StudentId is Guid studentId)
            {
                await EnsureStudentAsync(account.Email, account.FullName!, studentId, existing, cancellationToken);
            }
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var offers = await EnsureOffersAsync(now, cancellationToken);
        await EnsureCandidaciesAsync(now, offers, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private void EnsureSeparateLegacyAccounts(IEnumerable<DemoAccount> accounts)
    {
        foreach (var key in new[] { "Seed:Admin", "Seed:Recruiter" })
        {
            var email = configuration[$"{key}:Email"];
            if (!string.IsNullOrWhiteSpace(configuration[$"{key}:Password"]) &&
                accounts.Any(account => string.Equals(account.Email, email?.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException($"{key}:Email overlaps a reserved demo account email.");
            }
        }
    }

    private async Task<bool> EnsureAccountAsync(DemoAccount account, CancellationToken cancellationToken)
    {
        var normalizedEmail = users.NormalizeEmail(account.Email);
        var normalizedName = users.NormalizeName(account.Email);
        var matches = await db.Users.Where(user =>
                user.Id == account.Id ||
                user.NormalizedEmail == normalizedEmail ||
                user.NormalizedUserName == normalizedName ||
                (user.Email != null && user.Email.Trim().ToUpper() == normalizedEmail) ||
                (user.UserName != null && user.UserName.Trim().ToUpper() == normalizedName) ||
                (account.StudentId != null && user.StudentId == account.StudentId) ||
                (account.RecruiterId != null && user.RecruiterId == account.RecruiterId))
            .ToListAsync(cancellationToken);

        if (matches.Any(user => user.Id != account.Id))
        {
            throw AccountCollision(account);
        }

        var existing = matches.SingleOrDefault();
        if (existing is not null)
        {
            if (existing.NormalizedEmail != normalizedEmail || existing.NormalizedUserName != normalizedName ||
                users.NormalizeEmail(existing.Email) != normalizedEmail ||
                users.NormalizeName(existing.UserName) != normalizedName ||
                existing.StudentId != account.StudentId || existing.RecruiterId != account.RecruiterId ||
                !(await users.GetRolesAsync(existing)).SequenceEqual([account.Role], StringComparer.OrdinalIgnoreCase))
            {
                throw AccountCollision(account);
            }

            return true;
        }

        var passwordKey = $"Seed:DemoPasswords:{account.Role}";
        var password = configuration[passwordKey];
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException($"Set {passwordKey} in the API user-secrets before creating demo accounts.");
        }

        if (!await roles.RoleExistsAsync(account.Role))
        {
            EnsureSucceeded(await roles.CreateAsync(new IdentityRole<Guid>(account.Role) { Id = Guid.NewGuid() }),
                $"create the {account.Role} role");
        }

        var user = new ApplicationUser
        {
            Id = account.Id,
            Email = account.Email,
            UserName = account.Email,
            StudentId = account.StudentId,
            RecruiterId = account.RecruiterId
        };
        EnsureSucceeded(await users.CreateAsync(user, password), $"create demo account {account.Email}");
        EnsureSucceeded(await users.AddToRoleAsync(user, account.Role), $"assign the role for {account.Email}");
        return false;
    }

    private async Task EnsureStudentAsync(
        string email, string fullName, Guid studentId, bool accountExisted, CancellationToken cancellationToken)
    {
        var matches = await db.Students.Where(student => student.Id == studentId || student.Email == email)
            .ToListAsync(cancellationToken);
        if (matches.Any(student => student.Id != studentId) || (matches.Count > 0 && !accountExisted))
        {
            throw new InvalidOperationException($"Demo Student collision for {email}. The existing profile was preserved.");
        }

        if (matches.Count == 0)
        {
            db.Students.Add(new Student(studentId, fullName, email));
        }
    }

    private async Task<Dictionary<Guid, Offer>> EnsureOffersAsync(DateTime now, CancellationToken cancellationToken)
    {
        var ids = DemoSeedIds.Offers.ToArray();
        var offers = await db.Offers.Where(offer => ids.Contains(offer.Id))
            .ToDictionaryAsync(offer => offer.Id, cancellationToken);
        for (var index = 0; index < ids.Length; index++)
        {
            var id = ids[index];
            var recruiterIndex = index < 6 ? 0 : 1;
            var ownerId = DemoSeedIds.Recruiters[recruiterIndex].RecruiterId;
            if (offers.TryGetValue(id, out var existing))
            {
                if (existing.RecruiterId != ownerId)
                {
                    throw new InvalidOperationException($"Demo offer {id} already belongs to a different owner.");
                }

                continue;
            }

            var (title, requirements) = OfferDetails[index];
            var company = recruiterIndex == 0 ? "Northbridge Labs" : "Cedar Software";
            var result = Offer.Create(id, title, company, requirements, now.AddDays(14 + index),
                index == 0 ? 1 : 3, ownerId);
            var offer = result.Value
                ?? throw new InvalidOperationException($"Demo offer {id} is invalid: {result.Error}");
            db.Offers.Add(offer);
            offers.Add(id, offer);
        }

        return offers;
    }

    private async Task EnsureCandidaciesAsync(
        DateTime now, IReadOnlyDictionary<Guid, Offer> offers, CancellationToken cancellationToken)
    {
        var ids = DemoSeedIds.Candidacies.ToArray();
        var studentIds = CandidacyDetails.Select(details => DemoSeedIds.Students[details.StudentIndex].StudentId)
            .Distinct().ToArray();
        var candidacies = await db.InternshipCandidacies
            .Where(item => ids.Contains(item.Id) || studentIds.Contains(item.StudentId))
            .ToListAsync(cancellationToken);

        for (var index = 0; index < ids.Length; index++)
        {
            var (studentIndex, offerIndex, status) = CandidacyDetails[index];
            var studentId = DemoSeedIds.Students[studentIndex].StudentId;
            var offer = offers[DemoSeedIds.Offers[offerIndex]];
            var existing = candidacies.Find(item => item.Id == ids[index]);
            if (existing is not null)
            {
                if (existing.StudentId != studentId || existing.OfferId != offer.Id)
                {
                    throw new InvalidOperationException($"Demo candidacy {existing.Id} already has a different student or offer.");
                }

                continue;
            }

            var active = candidacies.Where(item => item.StudentId == studentId && item.IsActive).ToArray();
            if (offer.IsClosed || offer.Deadline <= now || active.Length >= MaximumActiveCandidacies ||
                active.Any(item => item.OfferId == offer.Id))
            {
                throw new InvalidOperationException($"Current student or offer data prevents creating demo candidacy {ids[index]}.");
            }

            var candidacy = new InternshipCandidacy(ids[index], studentId, offer.Id, now.AddDays(-1), status);
            db.InternshipCandidacies.Add(candidacy);
            candidacies.Add(candidacy);
        }
    }

    private static string NumberedEmail(string role, int index) =>
        $"{role}{DemoNumber(index)}@demo.test";

    private static string DemoNumber(int index) => (index + 1).ToString("D2", CultureInfo.InvariantCulture);

    private static InvalidOperationException AccountCollision(DemoAccount account) =>
        new($"Demo identity collision for {account.Email}. The account ID, login, role and profile IDs must match.");

    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not {operation}: {string.Join(", ", result.Errors.Select(error => error.Code))}.");
        }
    }

    private sealed record DemoAccount(
        Guid Id, string Email, string Role, Guid? StudentId = null, Guid? RecruiterId = null, string? FullName = null);
}
