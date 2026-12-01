using InternHub.Api.Domain.Auth;
using InternHub.Api.Features.SupportImpersonation.Domain;
using Microsoft.AspNetCore.Identity;

namespace InternHub.Api.Infrastructure.Identity.Impersonation;

/// <summary>
/// Development and Testing environment seeder for an Administrator account configured via
/// Seed:Admin:Email and Seed:Admin:Password. Never runs in Production and never embeds credentials.
/// </summary>
public static class AdminSeeder
{
    public static async Task SeedAsync(
        IServiceProvider services,
        IConfiguration configuration,
        IHostEnvironment environment,
        CancellationToken ct = default)
    {
        if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
        {
            return;
        }

        var email = configuration["Seed:Admin:Email"];
        var password = configuration["Seed:Admin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        ct.ThrowIfCancellationRequested();
        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        if (!await roles.RoleExistsAsync(ImpersonationSecurityConstants.AdminRole))
        {
            var createRoleResult = await roles.CreateAsync(new IdentityRole<Guid>
            {
                Id = Guid.NewGuid(),
                Name = ImpersonationSecurityConstants.AdminRole
            });
            EnsureSucceeded(createRoleResult, "create the Admin role");
        }

        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = email,
                Email = email
            };

            var createUserResult = await users.CreateAsync(user, password);
            EnsureSucceeded(createUserResult, "create the configured admin account");
        }
        else
        {
            if (user.StudentId is not null
                || await users.IsInRoleAsync(user, ImpersonationSecurityConstants.StudentRole))
            {
                throw new InvalidOperationException(
                    "The configured admin email belongs to a student account.");
            }

            if (user.RecruiterId is not null
                || await users.IsInRoleAsync(user, ImpersonationSecurityConstants.RecruiterRole))
            {
                throw new InvalidOperationException(
                    "The configured admin email belongs to a recruiter account.");
            }
        }

        if (!await users.IsInRoleAsync(user, ImpersonationSecurityConstants.AdminRole))
        {
            var addRoleResult = await users.AddToRoleAsync(user, ImpersonationSecurityConstants.AdminRole);
            EnsureSucceeded(addRoleResult, "assign the Admin role");
        }
    }

    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            var errors = string.Join(" ", result.Errors.Select(error => error.Description));
            throw new InvalidOperationException($"Failed to {operation}: {errors}");
        }
    }
}
