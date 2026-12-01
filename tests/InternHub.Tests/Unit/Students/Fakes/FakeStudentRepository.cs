using InternHub.Domain.Students;

namespace InternHub.Tests.Unit.Students.Fakes;

internal sealed class FakeStudentRepository : IStudentRepository
{
    private readonly Dictionary<Guid, Student> _students = new();

    public bool AddResult { get; set; } = true;
    public bool UpdateResult { get; set; } = true;
    public int GetByIdCallCount { get; private set; }

    public bool Add(Student student) =>
        AddResult && _students.TryAdd(student.Id, student);

    public Student? GetById(Guid id)
    {
        GetByIdCallCount++;
        return _students.TryGetValue(id, out var student) ? student : null;
    }

    public IReadOnlyList<Student> GetAll() => _students.Values.ToList();

    public bool Update(Student student)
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

    public bool Delete(Guid id) => _students.Remove(id);
}
