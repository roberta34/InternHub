using InternHub.Api.Domain.AIHistory;

namespace InternHub.Tests.Integration.AIInsights;

/// <summary>Randuri sintetice de istoric AI; identificatorii sunt fixi si nu apartin nimanui.</summary>
internal static class SyntheticHistory
{
    public const string Fingerprint = "5f3c9a1e7b2d4c6f8a0e1d3b5c7f9a2e4d6b8c0f1a3e5d7b9c2f4a6e8d0b1c3f";
    public const string Provider = "SyntheticProviderX7";
    public const string PromptVersion = "synthetic-prompt-v9";
    public const string ConsentVersion = "synthetic-consent-v3";

    public static readonly DateTime DefaultExpiresAtUtc = new(2027, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    public static Guid StudentId(int number) => new($"5a000000-0000-0000-0000-{number:D12}");

    public static Guid OfferId(int number) => new($"0f000000-0000-0000-0000-{number:D12}");

    public static AiEvaluationHistory Evaluation(
        int studentNumber,
        int offerNumber,
        DateTime evaluatedAtUtc,
        params string[] missingSkills) =>
        Evaluation(studentNumber, offerNumber, evaluatedAtUtc, DefaultExpiresAtUtc, missingSkills);

    public static AiEvaluationHistory Evaluation(
        int studentNumber,
        int offerNumber,
        DateTime evaluatedAtUtc,
        DateTime expiresAtUtc,
        params string[] missingSkills) =>
        AiEvaluationHistory.Create(
                StudentId(studentNumber),
                OfferId(offerNumber),
                Provider,
                PromptVersion,
                Fingerprint,
                1,
                ["synthetic matched skill"],
                missingSkills,
                evaluatedAtUtc,
                expiresAtUtc,
                ConsentVersion)
            .Value!;

    // cate o evaluare pentru fiecare student din interval, toate pe oferta 1 si cu aceleasi skilluri lipsa
    public static IReadOnlyList<AiEvaluationHistory> OnePerStudent(
        int firstStudentNumber,
        int studentCount,
        DateTime evaluatedAtUtc,
        params string[] missingSkills) =>
        OnePerStudentOnOffer(1, firstStudentNumber, studentCount, evaluatedAtUtc, missingSkills);

    public static IReadOnlyList<AiEvaluationHistory> OnePerStudentOnOffer(
        int offerNumber,
        int firstStudentNumber,
        int studentCount,
        DateTime evaluatedAtUtc,
        params string[] missingSkills) =>
        Enumerable.Range(firstStudentNumber, studentCount)
            .Select(studentNumber => Evaluation(studentNumber, offerNumber, evaluatedAtUtc, missingSkills))
            .ToArray();
}
