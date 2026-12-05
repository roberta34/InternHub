namespace InternHub.Web.Shared.Components;

internal static class CssClassBuilder
{
    public static string Build(
        string baseClass,
        string variantClass,
        IReadOnlyDictionary<string, object>? additionalAttributes) =>
        Build(baseClass, [variantClass], additionalAttributes);

    public static string Build(
        string baseClass,
        string variantClass,
        string sizeClass,
        IReadOnlyDictionary<string, object>? additionalAttributes) =>
        Build(baseClass, [variantClass, sizeClass], additionalAttributes);

    public static string Build(
        string baseClass,
        IReadOnlyCollection<string> modifierClasses,
        IReadOnlyDictionary<string, object>? additionalAttributes)
    {
        var classes = new List<string>(modifierClasses.Count + 2)
        {
            baseClass
        };
        classes.AddRange(modifierClasses.Where(value => !string.IsNullOrWhiteSpace(value)));

        if (additionalAttributes is not null &&
            additionalAttributes.TryGetValue("class", out var customClass) &&
            customClass is not null &&
            !string.IsNullOrWhiteSpace(customClass.ToString()))
        {
            classes.Add(customClass.ToString()!);
        }

        return string.Join(' ', classes);
    }
}
