namespace InternHub.Api.Features.Offers.CvFeedback;

public sealed record CvFeedbackRequest(string? CvText, bool SaveToHistory = false);
