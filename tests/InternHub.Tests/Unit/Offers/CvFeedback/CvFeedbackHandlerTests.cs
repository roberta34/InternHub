using System.Net;
using FluentAssertions;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Features.Offers.CvFeedback;
using InternHub.Api.Features.InternshipCandidacies.StudentAccess;
using InternHub.Api.Features.RecruiterEvaluation;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.StudentCvFeedback;
using InternHub.Api.Infrastructure.AI.History;
using System.Security.Claims;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace InternHub.Tests.Unit.Offers.CvFeedback;

public sealed class CvFeedbackHandlerTests
{
    private static readonly DateTime Deadline =
        new(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Given_ValidCvAndExistingOffer_When_Analyzing_Then_ReturnsMappedFeedback()
    {
        // Arrange
        var offer = CreateOffer();
        var evaluation = new RecruiterEvaluationResult(
            ["Python", "SQL"],
            ["Docker"],
            ["Consider gaining experience with Docker."],
            "Matched 2 of 3 recognized required skills.");
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService(evaluation);
        var studentAccessGuard = new FakeStudentAccessGuard();
        var historySaveAdapter = new FakeAiEvaluationHistorySaveAdapter();
        var handler = CreateHandler(
            offers,
            evaluator,
            studentAccessGuard,
            historySaveAdapter);
        const string cvText = "Experience with Python and SQL.";

        // Act
        var result = await handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, cvText),
            null,
            CancellationToken.None);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value.Should().BeEquivalentTo(new CvFeedbackResponse(
            evaluation.MatchedSkills,
            evaluation.MissingSkills,
            evaluation.Suggestions,
            evaluation.Summary));
        evaluator.CvContent.Should().Be(cvText);
        evaluator.OfferRequirements.Should().Be(offer.Requirements);
        offers.GetByIdCallCount.Should().Be(1);
        studentAccessGuard.ResolveCallCount.Should().Be(0);
        historySaveAdapter.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Given_StudentOptsIn_When_Analyzing_Then_SavesHistoryWithPrincipalAndEvaluationAfterSuccess()
    {
        // Arrange
        var offer = CreateOffer();
        var evaluation = new RecruiterEvaluationResult(
            ["Python"],
            ["Docker"],
            ["Suggestion that is not persisted."],
            "Summary that is not persisted.");
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService(evaluation);
        var studentAccessGuard = new FakeStudentAccessGuard();
        var historySaveAdapter = new FakeAiEvaluationHistorySaveAdapter();
        var handler = CreateHandler(
            offers,
            evaluator,
            studentAccessGuard,
            historySaveAdapter);
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())],
            "test"));
        const string cvText = "Synthetic CV content.";

        // Act
        var result = await handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, cvText, SaveToHistory: true),
            user,
            CancellationToken.None);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value.Should().BeEquivalentTo(new CvFeedbackResponse(
            evaluation.MatchedSkills,
            evaluation.MissingSkills,
            evaluation.Suggestions,
            evaluation.Summary));
        studentAccessGuard.ResolveCallCount.Should().Be(1);
        studentAccessGuard.User.Should().BeSameAs(user);
        evaluator.CallCount.Should().Be(1);
        historySaveAdapter.CallCount.Should().Be(1);
        historySaveAdapter.User.Should().BeSameAs(user);
        historySaveAdapter.HasOptedIn.Should().BeTrue();
        historySaveAdapter.OfferId.Should().Be(offer.Id);
        historySaveAdapter.RawCvContent.Should().Be(cvText);
        historySaveAdapter.Evaluation.Should().BeSameAs(evaluation);
    }

    [Fact]
    public async Task Given_UnauthenticatedUserOptsIn_When_Analyzing_Then_ReturnsUnauthorizedWithoutCallingEvaluator()
    {
        // Arrange
        var offer = CreateOffer();
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService();
        var studentAccessGuard = new FakeStudentAccessGuard(
            StudentAccessResult.Unauthorized("Authentication is required."));
        var historySaveAdapter = new FakeAiEvaluationHistorySaveAdapter();
        var handler = CreateHandler(
            offers,
            evaluator,
            studentAccessGuard,
            historySaveAdapter);

        // Act
        var result = await handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, "Synthetic CV.", SaveToHistory: true),
            null,
            CancellationToken.None);

        // Assert
        result.Status.Should().Be(ResultStatus.Unauthorized);
        evaluator.CallCount.Should().Be(0);
        historySaveAdapter.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Given_RecruiterOptsIn_When_Analyzing_Then_ReturnsForbiddenWithoutCallingEvaluator()
    {
        // Arrange
        var offer = CreateOffer();
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService();
        var studentAccessGuard = new FakeStudentAccessGuard(
            StudentAccessResult.Forbidden("Only students can save history."));
        var historySaveAdapter = new FakeAiEvaluationHistorySaveAdapter();
        var handler = CreateHandler(
            offers,
            evaluator,
            studentAccessGuard,
            historySaveAdapter);

        // Act
        var result = await handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, "Synthetic CV.", SaveToHistory: true),
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.Role, "Recruiter")],
                "test")),
            CancellationToken.None);

        // Assert
        result.Status.Should().Be(ResultStatus.Forbidden);
        evaluator.CallCount.Should().Be(0);
        historySaveAdapter.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Given_HistoryPersistenceThrows_When_AnalyzingWithOptIn_Then_ReturnsSuccessfulFeedback()
    {
        // Arrange
        var offer = CreateOffer();
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService();
        var historySaveAdapter = new FakeAiEvaluationHistorySaveAdapter
        {
            Exception = new InvalidOperationException("Synthetic persistence failure.")
        };
        var handler = CreateHandler(
            offers,
            evaluator,
            new FakeStudentAccessGuard(),
            historySaveAdapter);

        // Act
        var result = await handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, "Synthetic CV.", SaveToHistory: true),
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())],
                "test")),
            CancellationToken.None);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        evaluator.CallCount.Should().Be(1);
        historySaveAdapter.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task Given_HistorySaveIsUnavailable_When_AnalyzingWithOptIn_Then_LogsOneSanitizedWarningAndReturnsFeedback()
    {
        // Arrange
        const string cvText = "SYNTHETIC_PRIVATE_CV_91f6";
        const string suggestion = "SYNTHETIC_PRIVATE_SUGGESTION_23a8";
        const string summary = "SYNTHETIC_PRIVATE_SUMMARY_6c14";
        var offer = CreateOffer();
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService(
            new RecruiterEvaluationResult(
                ["SyntheticSkill"],
                [],
                [suggestion],
                summary));
        var historySaveAdapter = new FakeAiEvaluationHistorySaveAdapter(
            Result<AiEvaluationHistorySaveOutcome>.Success(
                AiEvaluationHistorySaveOutcome.Unavailable));
        var logger = new RecordingLogger<CvFeedbackHandler>();
        var handler = CreateHandler(
            offers,
            evaluator,
            historySaveAdapter: historySaveAdapter,
            logger: logger);

        // Act
        var result = await handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, cvText, SaveToHistory: true),
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())],
                "test")),
            CancellationToken.None);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value!.Suggestions.Should().Contain(suggestion);
        result.Value.Summary.Should().Be(summary);
        logger.Entries.Should().ContainSingle()
            .Which.Level.Should().Be(LogLevel.Warning);
        logger.Entries[0].Message.Should().NotContain(cvText);
        logger.Entries[0].Message.Should().NotContain(suggestion);
        logger.Entries[0].Message.Should().NotContain(summary);
    }

    [Fact]
    public async Task Given_HistorySaveReturnsFailure_When_AnalyzingWithOptIn_Then_LogsOneSanitizedWarningAndReturnsFeedback()
    {
        // Arrange
        const string cvText = "SYNTHETIC_PRIVATE_CV_4d2b";
        var offer = CreateOffer();
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService();
        var historySaveAdapter = new FakeAiEvaluationHistorySaveAdapter(
            Result<AiEvaluationHistorySaveOutcome>.ServiceUnavailable(
                $"Failure details containing {cvText}"));
        var logger = new RecordingLogger<CvFeedbackHandler>();
        var handler = CreateHandler(
            offers,
            evaluator,
            historySaveAdapter: historySaveAdapter,
            logger: logger);

        // Act
        var result = await handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, cvText, SaveToHistory: true),
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())],
                "test")),
            CancellationToken.None);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        logger.Entries.Should().ContainSingle()
            .Which.Level.Should().Be(LogLevel.Warning);
        logger.Entries[0].Message.Should().NotContain(cvText);
    }

    [Fact]
    public async Task Given_HistoryAdapterReturnsForbidden_When_AnalyzingWithOptIn_Then_PreservesAuthorizationFailure()
    {
        // Arrange
        var offer = CreateOffer();
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService();
        var historySaveAdapter = new FakeAiEvaluationHistorySaveAdapter(
            Result<AiEvaluationHistorySaveOutcome>.Forbidden(
                "Student authorization is required."));
        var handler = CreateHandler(
            offers,
            evaluator,
            new FakeStudentAccessGuard(),
            historySaveAdapter);

        // Act
        var result = await handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, "Synthetic CV.", SaveToHistory: true),
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())],
                "test")),
            CancellationToken.None);

        // Assert
        result.Status.Should().Be(ResultStatus.Forbidden);
        evaluator.CallCount.Should().Be(1);
        historySaveAdapter.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task Given_HistorySaveIsCanceled_When_AnalyzingWithOptIn_Then_PropagatesCancellation()
    {
        // Arrange
        var offer = CreateOffer();
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService();
        var historySaveAdapter = new FakeAiEvaluationHistorySaveAdapter
        {
            Exception = new OperationCanceledException("Synthetic cancellation.")
        };
        var handler = CreateHandler(
            offers,
            evaluator,
            new FakeStudentAccessGuard(),
            historySaveAdapter);

        // Act
        var action = () => handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, "Synthetic CV.", SaveToHistory: true),
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())],
                "test")),
            CancellationToken.None);

        // Assert
        await action.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Given_MissingOffer_When_AnalyzingCv_Then_ReturnsNotFoundWithoutCallingEvaluator()
    {
        // Arrange
        var offers = new FakeOfferRepository();
        var evaluator = new FakeRecruiterEvaluationService();
        var handler = CreateHandler(offers, evaluator);
        var offerId = Guid.NewGuid();

        // Act
        var result = await handler.HandleAsync(
            new CvFeedbackCommand(offerId, "A valid CV."),
            null,
            CancellationToken.None);

        // Assert
        result.Status.Should().Be(ResultStatus.NotFound);
        result.Error.Should().Contain(offerId.ToString());
        evaluator.CallCount.Should().Be(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t\r\n ")]
    public async Task Given_EmptyOrWhitespaceCv_When_Analyzing_Then_ReturnsValidation(
        string? cvText)
    {
        // Arrange
        var offers = new FakeOfferRepository();
        var evaluator = new FakeRecruiterEvaluationService();
        var handler = CreateHandler(offers, evaluator);

        // Act
        var result = await handler.HandleAsync(
            new CvFeedbackCommand(Guid.NewGuid(), cvText),
            null,
            CancellationToken.None);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        evaluator.CallCount.Should().Be(0);
        offers.GetByIdCallCount.Should().Be(0);
    }

    [Fact]
    public async Task Given_CvExceedingMaximumLength_When_Analyzing_Then_ReturnsValidation()
    {
        // Arrange
        var offers = new FakeOfferRepository();
        var evaluator = new FakeRecruiterEvaluationService();
        var handler = CreateHandler(offers, evaluator);
        var cvText = new string('a', CvFeedbackHandler.MaximumCvLength + 1);

        // Act
        var result = await handler.HandleAsync(
            new CvFeedbackCommand(Guid.NewGuid(), cvText),
            null,
            CancellationToken.None);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Contain(CvFeedbackHandler.MaximumCvLength.ToString());
        evaluator.CallCount.Should().Be(0);
        offers.GetByIdCallCount.Should().Be(0);
    }

    [Fact]
    public async Task Given_CancellationToken_When_AnalyzingCv_Then_ForwardsTokenToEvaluator()
    {
        // Arrange
        var offer = CreateOffer();
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService();
        var handler = CreateHandler(offers, evaluator);
        using var cancellationSource = new CancellationTokenSource();
        var cancellationToken = cancellationSource.Token;

        // Act
        var result = await handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, "A valid CV."),
            null,
            cancellationToken);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        evaluator.CancellationToken.Should().Be(cancellationToken);
    }

    [Fact]
    public async Task Given_TypedProviderUnavailable_When_AnalyzingCv_Then_ReturnsServiceUnavailable()
    {
        // Arrange
        var offer = CreateOffer();
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService
        {
            Exception = new StudentCvFeedbackProviderException(
                StudentCvFeedbackFailureKind.ProviderUnavailable,
                "Provider unavailable.")
        };
        var handler = CreateHandler(offers, evaluator);

        // Act
        var result = await handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, "A valid CV."),
            null,
            CancellationToken.None);

        // Assert
        result.Status.Should().Be(ResultStatus.ServiceUnavailable);
        result.Error.Should().Be("CV feedback is temporarily unavailable.");
    }

    [Fact]
    public async Task Given_TypedInvalidEvaluation_When_AnalyzingCv_Then_ReturnsServiceUnavailable()
    {
        // Arrange
        var offer = CreateOffer();
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService
        {
            Exception = new StudentCvFeedbackProviderException(
                StudentCvFeedbackFailureKind.InvalidEvaluation,
                "Invalid provider response.")
        };
        var handler = CreateHandler(offers, evaluator);

        // Act
        var result = await handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, "A valid CV."),
            null,
            CancellationToken.None);

        // Assert
        result.Status.Should().Be(ResultStatus.ServiceUnavailable);
        result.Error.Should().Be("CV feedback is temporarily unavailable.");
    }

    [Fact]
    public async Task Given_TypedProviderTimeout_When_AnalyzingCv_Then_ReturnsServiceUnavailable()
    {
        // Arrange
        var offer = CreateOffer();
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService
        {
            Exception = new StudentCvFeedbackProviderException(
                StudentCvFeedbackFailureKind.Timeout,
                "Provider timed out.")
        };
        var handler = CreateHandler(offers, evaluator);

        // Act
        var result = await handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, "A valid CV."),
            null,
            CancellationToken.None);

        // Assert
        result.Status.Should().Be(ResultStatus.ServiceUnavailable);
        result.Error.Should().Be("CV feedback is temporarily unavailable.");
    }

    [Fact]
    public async Task Given_UnrelatedHttpFailure_When_AnalyzingCv_Then_RethrowsWithoutFallback()
    {
        // Arrange
        var offer = CreateOffer();
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService
        {
            Exception = new HttpRequestException("Unexpected HTTP failure.")
        };
        var handler = CreateHandler(offers, evaluator);

        // Act
        var action = () => handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, "A valid CV."),
            null,
            CancellationToken.None);

        // Assert
        await action.Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task Given_UnexpectedBug_When_AnalyzingCv_Then_RethrowsWithoutFallback()
    {
        // Arrange
        var offer = CreateOffer();
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService
        {
            Exception = new InvalidOperationException("Unexpected bug.")
        };
        var handler = CreateHandler(offers, evaluator);

        // Act
        var action = () => handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, "A valid CV."),
            null,
            CancellationToken.None);

        // Assert
        await action.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Given_ClientCancellation_When_AnalyzingCv_Then_RethrowsCancellation()
    {
        // Arrange
        var offer = CreateOffer();
        var offers = new FakeOfferRepository();
        offers.AddAndSave(offer);
        var evaluator = new FakeRecruiterEvaluationService
        {
            Exception = new OperationCanceledException("Canceled by caller.")
        };
        var handler = CreateHandler(offers, evaluator);
        using var cancellationSource = new CancellationTokenSource();
        cancellationSource.Cancel();

        // Act
        var action = () => handler.HandleAsync(
            new CvFeedbackCommand(offer.Id, "A valid CV."),
            null,
            cancellationSource.Token);

        // Assert
        await action.Should().ThrowAsync<OperationCanceledException>();
    }

    private static Offer CreateOffer() =>
        new("Backend Intern", "Example Co", "Python, SQL, Docker", Deadline, 2);

    private static CvFeedbackHandler CreateHandler(
        FakeOfferRepository offers,
        FakeRecruiterEvaluationService evaluator,
        FakeStudentAccessGuard? studentAccessGuard = null,
        FakeAiEvaluationHistorySaveAdapter? historySaveAdapter = null,
        ILogger<CvFeedbackHandler>? logger = null) =>
        new(
            offers,
            evaluator,
            studentAccessGuard ?? new FakeStudentAccessGuard(),
            historySaveAdapter ?? new FakeAiEvaluationHistorySaveAdapter(),
            logger ?? NullLogger<CvFeedbackHandler>.Instance);

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));

        private sealed class NullScope : IDisposable
        {
            public static NullScope Instance { get; } = new();

            public void Dispose()
            {
            }
        }
    }

    private sealed class FakeOfferRepository : IOfferRepository
    {
        private readonly List<Offer> _offers = [];

        public int GetByIdCallCount { get; private set; }

        public bool AddAndSave(Offer offer)
        {
            _offers.Add(offer);
            return true;
        }

        public Offer? GetById(Guid id)
        {
            GetByIdCallCount++;
            return _offers.SingleOrDefault(offer => offer.Id == id);
        }

        public IReadOnlyCollection<Offer> GetAll() => _offers.ToArray();

        public bool UpdateAndSave(Offer offer) =>
            _offers.Any(existingOffer => existingOffer.Id == offer.Id);

        public bool DeleteAndSave(Guid id)
        {
            var offer = GetById(id);
            return offer is not null && _offers.Remove(offer);
        }

        public Task<Offer?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            GetByIdCallCount++;
            return Task.FromResult(_offers.SingleOrDefault(offer => offer.Id == id));
        }

        public void Add(Offer offer) => _offers.Add(offer);

        public void Remove(Offer offer) => _offers.Remove(offer);
    }

    private sealed class FakeRecruiterEvaluationService(
        RecruiterEvaluationResult? evaluation = null) : IRecruiterEvaluationService
    {
        public Exception? Exception { get; init; }
        public int CallCount { get; private set; }
        public string? CvContent { get; private set; }
        public string? OfferRequirements { get; private set; }
        public CancellationToken CancellationToken { get; private set; }

        public Task<RecruiterEvaluationResult> AnalyzeAsync(
            string cvContent,
            string offerRequirements,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            CvContent = cvContent;
            OfferRequirements = offerRequirements;
            CancellationToken = cancellationToken;

            return Exception is null
                ? Task.FromResult(evaluation ?? new RecruiterEvaluationResult(
                    [],
                    [],
                    [],
                    "No recognized skills were found in the internship requirements."))
                : Task.FromException<RecruiterEvaluationResult>(Exception);
        }
    }

    private sealed class FakeStudentAccessGuard(
        StudentAccessResult? result = null) : IStudentAccessGuard
    {
        public int ResolveCallCount { get; private set; }
        public ClaimsPrincipal? User { get; private set; }

        public Task<StudentAccessResult> ResolveAuthenticatedStudentAsync(
            ClaimsPrincipal? user,
            CancellationToken cancellationToken = default)
        {
            ResolveCallCount++;
            User = user;
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(result ?? StudentAccessResult.Authorized(Guid.NewGuid()));
        }

        public Task<StudentAccessResult> AuthorizeStudentAccessAsync(
            ClaimsPrincipal? user,
            Guid requestedStudentId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeAiEvaluationHistorySaveAdapter(
        Result<AiEvaluationHistorySaveOutcome>? result = null) : IAiEvaluationHistorySaveAdapter
    {
        public int CallCount { get; private set; }
        public ClaimsPrincipal? User { get; private set; }
        public bool HasOptedIn { get; private set; }
        public Guid OfferId { get; private set; }
        public string? RawCvContent { get; private set; }
        public RecruiterEvaluationResult? Evaluation { get; private set; }
        public Exception? Exception { get; init; }

        public Task<Result<AiEvaluationHistorySaveOutcome>> SaveAsync(
            ClaimsPrincipal? user,
            bool hasOptedIn,
            Guid offerId,
            string rawCvContent,
            RecruiterEvaluationResult evaluation,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            User = user;
            HasOptedIn = hasOptedIn;
            OfferId = offerId;
            RawCvContent = rawCvContent;
            Evaluation = evaluation;

            if (Exception is not null)
            {
                return Task.FromException<Result<AiEvaluationHistorySaveOutcome>>(Exception);
            }

            return Task.FromResult(result ??
                Result<AiEvaluationHistorySaveOutcome>.Success(
                    AiEvaluationHistorySaveOutcome.Saved));
        }
    }
}
