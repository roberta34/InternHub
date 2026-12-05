namespace InternHub.Web.Shared.Components;

/// <summary>One feature-provided tab and its optional real result count.</summary>
public sealed record TabDefinition(string Label, string Value, int? Count = null);
