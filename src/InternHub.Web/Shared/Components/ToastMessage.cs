namespace InternHub.Web.Shared.Components;

/// <summary>A notification published by the scoped toast service.</summary>
public sealed record ToastMessage(long Id, string Message, AlertVariant Variant);
