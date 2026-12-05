using InternHub.Domain.Students;

namespace InternHub.Tests.Shared.Fakes;

internal sealed class FakeStudentRepository : IStudentRepository
{
    private readonly Dictionary<Guid, Student> _students = new();

    public bool AddResult { get; set; } = true;
    public bool UpdateResult { get; set; } = true;
    public int GetByIdCallCount { get; private set; }
    public List<Student> RemovedStudents { get; } = [];

    public bool AddAndSave(Student student) =>
        AddResult && _students.TryAdd(student.Id, student);

    public Student? GetById(Guid id)
    {
        GetByIdCallCount++;
        return _students.TryGetValue(id, out var student) ? student : null;
    }

    public IReadOnlyList<Student> GetAll() => _students.Values.ToList();

    public bool UpdateAndSave(Student student)
    {
        if (!UpdateResult)
        {
            return false;
        }

        if (!_students.ContainsKey(student.Id))
        {
            return false;
        }

        _students[student.Id] = student;
        return true;
    }

    public bool DeleteAndSave(Guid id) => _students.Remove(id);

    public Task<Student?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        GetByIdCallCount++;
        return Task.FromResult(_students.TryGetValue(id, out var student) ? student : null);
    }

    public void Add(Student student) => _students.Add(student.Id, student);

    public void Remove(Student student)
    {
        RemovedStudents.Add(student);
        _students.Remove(student.Id);
    }

    public Task<bool> EmailExistsAsync(
        string email,
        Guid? excludedStudentId,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        return Task.FromResult(_students.Values.Any(student =>
            student.Email == normalizedEmail && student.Id != excludedStudentId));
    }
}
