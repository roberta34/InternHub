using System.Globalization;

namespace InternHub.Api.Features.Shared;

public static class DemoSeedIds
{
    // Support impersonation uses AccountId, including for a student with a separate StudentId.
    public static IReadOnlyList<(Guid AccountId, Guid StudentId)> Students { get; } =
        Array.AsReadOnly(Enumerable.Range(1, 12).Select(number =>
            (Id("17070001", number), Id("17070002", number))).ToArray());

    public static IReadOnlyList<(Guid AccountId, Guid RecruiterId)> Recruiters { get; } =
        Array.AsReadOnly(Enumerable.Range(1, 2).Select(number =>
            (Id("17070003", number), Id("17070004", number))).ToArray());

    public static Guid AdminAccountId { get; } = Id("17070005", 1);
    public static IReadOnlyList<Guid> Offers { get; } = Ids("17070006", 12);
    public static IReadOnlyList<Guid> Candidacies { get; } = Ids("17070007", 6);

    private static IReadOnlyList<Guid> Ids(string group, int count) =>
        Array.AsReadOnly(Enumerable.Range(1, count).Select(number => Id(group, number)).ToArray());

    private static Guid Id(string group, int number) =>
        Guid.ParseExact($"{group}-0000-4000-8000-{number.ToString("D12", CultureInfo.InvariantCulture)}", "D");
}
