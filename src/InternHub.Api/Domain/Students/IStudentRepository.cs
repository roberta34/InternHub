namespace InternHub.Domain.Students;

public interface IStudentRepository
{
    [Obsolete("Saves immediately. Use Add and IUnitOfWork.SaveChangesAsync.")]
    bool AddAndSave(Student student);

    [Obsolete("Synchronous read. Use GetByIdAsync.")]
    Student? GetById(Guid id);

    [Obsolete("Synchronous read.")]
    IReadOnlyList<Student> GetAll();

    [Obsolete("Saves immediately. Change the tracked entity and call IUnitOfWork.SaveChangesAsync.")]
    bool UpdateAndSave(Student student);

    [Obsolete("Saves immediately. Use Remove and IUnitOfWork.SaveChangesAsync.")]
    bool DeleteAndSave(Guid id);

    Task<Student?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    void Add(Student student);

    void Remove(Student student);

    Task<bool> EmailExistsAsync(
        string email,
        Guid? excludedStudentId,
        CancellationToken cancellationToken = default);
}
