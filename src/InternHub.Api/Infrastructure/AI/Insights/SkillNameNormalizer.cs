namespace InternHub.Api.Infrastructure.AI.Insights;

public static class SkillNameNormalizer
{
    public const int MaximumLength = 64;

    private const string AllowedSymbols = " +#./_-";

    public static bool TryNormalize(string? skill, out string normalizedSkill)
    {
        normalizedSkill = string.Empty;

        if (string.IsNullOrWhiteSpace(skill))
        {
            return false;
        }

        // spatiile multiple devin unul singur, iar literele mici fac "Docker" si "docker" acelasi skill
        var candidate = string
            .Join(' ', skill.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToLowerInvariant();

        if (candidate.Length > MaximumLength || !candidate.All(IsAllowedCharacter))
        {
            return false;
        }

        normalizedSkill = candidate;
        return true;
    }

    private static bool IsAllowedCharacter(char character) =>
        char.IsAsciiLetterLower(character)
        || char.IsAsciiDigit(character)
        || AllowedSymbols.Contains(character);
}
