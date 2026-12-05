using InternHub.Domain.Students;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;

namespace InternHub.Api.Infrastructure.Persistence;

public sealed class EfCoreStudentRepository(InternHubDbContext db) : IStudentRepository
{
    public bool AddAndSave(Student student)
    {
        db.Students.Add(student);
        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateException exception)
            when (IsDuplicateStudentEmailConflict(exception))
        {
            return false;
        }

        return true;
    }

    private static bool IsDuplicateStudentEmailConflict(DbUpdateException exception) =>
        exception.InnerException is SqliteException
        {
            SqliteErrorCode: 19
        } sqliteException
        && sqliteException.Message.Contains(
            "Students.Email",
            StringComparison.OrdinalIgnoreCase);

    public Student? GetById(Guid id)
    {
        return db.Students
            .Include(s => s.InternshipCandidacies)
            .FirstOrDefault(s => s.Id == id);
    }

    public IReadOnlyList<Student> GetAll()
    {
        return db.Students
            .Include(s => s.InternshipCandidacies)
            .ToList();
    }

    public bool UpdateAndSave(Student student)
    {
        var exists = db.Students.Any(s => s.Id == student.Id);
        if (!exists)
        {
            return false;
        }

        db.Students.Update(student);
        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateException exception)
            when (IsDuplicateStudentEmailConflict(exception))
        {
            return false;
        }

        return true;
    }

    public bool DeleteAndSave(Guid id)
    {
        var student = db.Students.FirstOrDefault(s => s.Id == id);
        if (student is null)
        {
            return false;
        }

        db.Students.Remove(student);
        db.SaveChanges();
        return true;
    }

    public Task<Student?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return db.Students
            .Include(s => s.InternshipCandidacies)
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
    }

    public void Add(Student student)
    {
        ArgumentNullException.ThrowIfNull(student);
        db.Students.Add(student);
    }

    public void Remove(Student student)
    {
        ArgumentNullException.ThrowIfNull(student);
        db.Students.Remove(student);
    }

    public Task<bool> EmailExistsAsync(
        string email,
        Guid? excludedStudentId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);

        // Student stores emails trimmed and lower-cased, so the lookup normalizes the same way.
        var normalizedEmail = email.Trim().ToLowerInvariant();

        return excludedStudentId is Guid excludedId
            ? db.Students.AnyAsync(
                s => s.Email == normalizedEmail && s.Id != excludedId,
                cancellationToken)
            : db.Students.AnyAsync(
                s => s.Email == normalizedEmail,
                cancellationToken);
    }
}
