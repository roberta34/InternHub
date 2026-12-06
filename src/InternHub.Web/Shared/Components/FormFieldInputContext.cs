namespace InternHub.Web.Shared.Components;

/// <summary>Accessible identifiers and validation state supplied to a FormField input template.</summary>
public sealed record FormFieldInputContext(
    string InputId,
    string? DescribedBy,
    bool IsInvalid,
    bool IsRequired);
