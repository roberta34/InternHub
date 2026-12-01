using InternHub.Api.Features.AIInsights.Calculation;
using InternHub.Api.Infrastructure.AI.Insights;

namespace InternHub.Tests.Unit.AIInsights.Evaluation;

/// <summary>
/// Dataset sintetic pentru evaluarea offline. Toti studentii, ofertele si skillurile sunt inventate,
/// iar valorile asteptate sunt calculate de mana in docs/AIInsightsOfflineEvaluation.md.
/// </summary>
internal static class SyntheticSkillGapDataset
{
    public static readonly DateTime NowUtc = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

    public static readonly ReportingPeriod CurrentPeriod = new(
        new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
        new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));

    public static readonly SkillGapInsightsSettings Settings = new(
        MinimumCohortSize: 10,
        SmoothingAlpha: 1.0,
        TrendTolerance: 0.05,
        MaximumSkills: 50);

    private static readonly DateTime FarExpiry = new(2027, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Scenariul principal, ambele perioade intr-o singura lista (ca in tabela reala):
    /// curent - studentii 1..20 pe oferta 1, 11..15 si pe oferta 2, reevaluari mai vechi, randuri expirate,
    /// randuri dupa sfarsitul perioadei, skilluri invalide si o clasa rara (kubernetes, 4 studenti);
    /// anterior - studentii 1..20 pe oferta 1.
    /// </summary>
    public static IReadOnlyList<AiInsightsObservation> MainScenario() =>
    [
        .. Students(1, 20, offer: 1, At(2026, 11, 10), CurrentOfferOneSkills),
        .. Students(11, 15, offer: 2, At(2026, 11, 12), _ => ["SQL"]),
        .. Students(1, 5, offer: 1, At(2026, 11, 5), _ => ["rust"]),
        .. Students(21, 30, offer: 1, At(2026, 11, 15), _ => ["docker"], expiresAtUtc: At(2026, 11, 30)),
        .. Students(31, 40, offer: 1, NowUtc.AddHours(-1), _ => ["docker"]),
        .. Students(1, 20, offer: 1, At(2026, 10, 15), PreviousOfferOneSkills)
    ];

    /// <summary>Aceleasi date plus copii mai vechi ale fiecarei evaluari curente: rezultatul nu trebuie sa se schimbe.</summary>
    public static IReadOnlyList<AiInsightsObservation> MainScenarioWithOlderDuplicates() =>
    [
        .. MainScenario(),
        .. Students(1, 20, offer: 1, At(2026, 11, 2), _ => ["docker", "sql", "kubernetes", "python"]),
        .. Students(11, 15, offer: 2, At(2026, 11, 3), _ => ["python"])
    ];

    /// <summary>Doar 9 studenti in perioada curenta: sub prag.</summary>
    public static IReadOnlyList<AiInsightsObservation> InsufficientCohortScenario() =>
    [
        .. Students(1, 9, offer: 1, At(2026, 11, 10), _ => ["docker", "sql"]),
        .. Students(1, 20, offer: 1, At(2026, 10, 15), _ => ["docker"])
    ];

    /// <summary>20 de studenti; skillul "rare" lipseste la primii <paramref name="studentsMissingRareSkill"/>.</summary>
    public static IReadOnlyList<AiInsightsObservation> RareSkillScenario(int studentsMissingRareSkill) =>
        Students(
                1,
                20,
                offer: 1,
                At(2026, 11, 10),
                student => student <= studentsMissingRareSkill ? ["rare", "docker"] : ["docker"])
            .ToArray();

    /// <summary>Cohorta cu proportie adevarata cunoscuta: <paramref name="missingCount"/> din <paramref name="studentCount"/>.</summary>
    public static IReadOnlyList<AiInsightsObservation> KnownProportionScenario(int studentCount, int missingCount) =>
        Students(
                1,
                studentCount,
                offer: 1,
                At(2026, 11, 10),
                student => student <= missingCount ? ["docker", "git"] : ["git"])
            .ToArray();

    private static string[] CurrentOfferOneSkills(int student) =>
        new[]
        {
            (Skill: student % 2 == 0 ? "Docker" : " docker ", Missing: student <= 14),
            (Skill: "sql", Missing: student <= 10),
            (Skill: "Kubernetes", Missing: student <= 4),
            (Skill: "<script>", Missing: student == 16),
            (Skill: "someone@example.com", Missing: student == 17)
        }
        .Where(entry => entry.Missing)
        .Select(entry => entry.Skill)
        .ToArray();

    private static string[] PreviousOfferOneSkills(int student) =>
        new[]
        {
            (Skill: "docker", Missing: student <= 10),
            (Skill: "sql", Missing: student <= 16)
        }
        .Where(entry => entry.Missing)
        .Select(entry => entry.Skill)
        .ToArray();

    private static IEnumerable<AiInsightsObservation> Students(
        int firstStudent,
        int lastStudent,
        int offer,
        DateTime evaluatedAtUtc,
        Func<int, string[]> missingSkillsForStudent,
        DateTime? expiresAtUtc = null) =>
        Enumerable.Range(firstStudent, lastStudent - firstStudent + 1)
            .Select(student => new AiInsightsObservation(
                new Guid($"{offer:D8}-{evaluatedAtUtc.Month:D4}-{evaluatedAtUtc.Day:D4}-{evaluatedAtUtc.Hour:D4}-{student:D12}"),
                new Guid($"5a000000-0000-0000-0000-{student:D12}"),
                new Guid($"0f000000-0000-0000-0000-{offer:D12}"),
                evaluatedAtUtc,
                expiresAtUtc ?? FarExpiry,
                missingSkillsForStudent(student)));

    private static DateTime At(int year, int month, int day) =>
        new(year, month, day, 12, 0, 0, DateTimeKind.Utc);
}
