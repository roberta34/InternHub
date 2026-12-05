using System.Collections.Concurrent;
using InternHub.Domain.Students;

namespace InternHub.Infrastructure.Repositories;

public sealed class InMemoryStudentRepository : IStudentRepository
{
    private readonly ConcurrentDictionary<Guid, Student> _store = new();

    public bool AddAndSave(Student student) => _store.TryAdd(student.Id, student);

    public Student? GetById(Guid id) => _store.TryGetValue(id, out var s) ? s : null;

    public IReadOnlyList<Student> GetAll() => _store.Values.ToList();

    public bool UpdateAndSave(Student student)
    {
        if (!_store.TryGetValue(student.Id, out var current))
        {
            return false;
        }

        return _store.TryUpdate(student.Id, student, current);
    }

    public bool DeleteAndSave(Guid id) => _store.TryRemove(id, out _);

    public Task<Student?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.TryGetValue(id, out var s) ? s : null);

    public void Add(Student student) => _store.TryAdd(student.Id, student);

    public void Remove(Student student) => _store.TryRemove(student.Id, out _);

    public Task<bool> EmailExistsAsync(
        string email,
        Guid? excludedStudentId,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        return Task.FromResult(_store.Values.Any(s =>
            s.Email == normalizedEmail && s.Id != excludedStudentId));
    }
}