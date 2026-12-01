using FluentAssertions;
using InternHub.Api.Features.AIHistory.SaveEvaluation;
using InternHub.Api.Features.InternshipCandidacies.StudentAccess;
using InternHub.Api.Features.RecruiterEvaluation;
using InternHub.Api.Features.Shared;
using InternHub.Api.Infrastructure.AI.Fallback;
using InternHub.Api.Infrastructure.AI.History;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace InternHub.Tests.Unit.AIHistory;

public sealed class AiEvaluationHistorySaveAdapterTests
{
    private const string SyntheticCv = "Synthetic CV content for adapter testing.";
    private const string OllamaPromptVersion = "internhub-student-cv-feedback-v2";
    private const string ConsentVersion = "configured-consent-v2";

    [Fact]
    public async Task Given_OptInOff_When_SavingEvaluation_Then_DoesNotProcessOrCallSaveHandler()
    {
        // Arrange
        var saveHandler = new FakeSaveEvaluationHandler();
        var adapter = CreateAdapter(saveHandler);

        // Act
        var result = await adapter.SaveAsync(
            null,
            false,
            Guid.Empty,
            null!,
            null!);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value.Should().Be(AiEvaluationHistorySaveOutcome.NotRequested);
        saveHandler.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Given_OptedInStudent_When_SavingEvaluation_Then_ForwardsOnlyPersistableEvaluationFields()
    {
        // Arrange
        var studentId = Guid.NewGuid();
        var saveHandler = new FakeSaveEvaluationHandler
        {
            Response = Result<SaveEvaluationResponse>.Success(
                new SaveEvaluationResponse(Guid.NewGuid(), true))
        };
        var executionTrace = new AiExecutionTrace
        {
            Provider = "Ollama",
            FallbackUsed = false
        };
        var versionContext = CreateVersionContext("Ollama", OllamaPromptVersion);
        var adapter = CreateAdapter(saveHandler, executionTrace, versionContext);
        var offerId = Guid.NewGuid();
        var evaluation = new RecruiterEvaluationResult(
            ["C#", ".NET"],
            ["Docker"],
            ["Use more measurable experience."],
            "Synthetic summary that must not be persisted.");

        // Act
        var result = await adapter.SaveAsync(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(studentId),
            true,
            offerId,
            SyntheticCv,
            evaluation);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value.Should().Be(AiEvaluationHistorySaveOutcome.Saved);
        saveHandler.CallCount.Should().Be(1);
        saveHandler.Command.Should().NotBeNull();
        saveHandler.Command!.User.Should().BeOfType<System.Security.Claims.ClaimsPrincipal>();
        saveHandler.Command.User!.FindFirst("student_id")!.Value.Should().Be(studentId.ToString("D"));
        saveHandler.Command.OfferId.Should().Be(offerId);
        saveHandler.Command.RawCvContent.Should().Be(SyntheticCv);
        saveHandler.Command.Provider.Should().Be("Ollama");
        saveHandler.Command.PromptVersion.Should().Be(OllamaPromptVersion);
        saveHandler.Command.MatchedSkills.Should().Equal("C#", ".NET");
        saveHandler.Command.MissingSkills.Should().Equal("Docker");
        saveHandler.Command.ConsentVersion.Should().Be(ConsentVersion);
        saveHandler.Command.HasOptedIn.Should().BeTrue();
        typeof(SaveEvaluationCommand).GetProperties()
            .Select(property => property.Name)
            .Should()
            .NotContain(["Suggestions", "Summary", "RawAiResponse"]);
        saveHandler.Command!.RawCvContent.Should().Be(SyntheticCv);
    }

    [Fact]
    public async Task Given_BaselineResultWithoutEstablishedVersion_When_SavingEvaluation_Then_DoesNotSaveHistory()
    {
        // Arrange
        var saveHandler = new FakeSaveEvaluationHandler();
        var executionTrace = new AiExecutionTrace
        {
            Provider = "Baseline",
            FallbackUsed = false
        };
        var adapter = CreateAdapter(saveHandler, executionTrace);

        // Act
        var result = await adapter.SaveAsync(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(Guid.NewGuid()),
            true,
            Guid.NewGuid(),
            SyntheticCv,
            CreateEvaluation());

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value.Should().Be(AiEvaluationHistorySaveOutcome.Unavailable);
        saveHandler.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Given_BaselineFallbackWithStaleOllamaVersion_When_SavingEvaluation_Then_DoesNotSaveHistory()
    {
        // Arrange
        var saveHandler = new FakeSaveEvaluationHandler();
        var executionTrace = new AiExecutionTrace
        {
            Provider = "Baseline",
            FallbackUsed = true
        };
        var staleOllamaVersion = CreateVersionContext("Ollama", OllamaPromptVersion);
        var adapter = CreateAdapter(saveHandler, executionTrace, staleOllamaVersion);

        // Act
        var result = await adapter.SaveAsync(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(Guid.NewGuid()),
            true,
            Guid.NewGuid(),
            SyntheticCv,
            CreateEvaluation());

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value.Should().Be(AiEvaluationHistorySaveOutcome.Unavailable);
        saveHandler.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Given_FallbackTraceIdentifiesOllamaAsFinalProvider_When_SavingEvaluation_Then_DoesNotSaveHistory()
    {
        // Arrange
        var saveHandler = new FakeSaveEvaluationHandler();
        var executionTrace = new AiExecutionTrace
        {
            Provider = "Ollama",
            FallbackUsed = true
        };
        var versionContext = CreateVersionContext("Ollama", OllamaPromptVersion);
        var adapter = CreateAdapter(saveHandler, executionTrace, versionContext);

        // Act
        var result = await adapter.SaveAsync(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(Guid.NewGuid()),
            true,
            Guid.NewGuid(),
            SyntheticCv,
            CreateEvaluation());

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value.Should().Be(AiEvaluationHistorySaveOutcome.Unavailable);
        saveHandler.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Given_OllamaResultWithoutVersionMetadata_When_SavingEvaluation_Then_DoesNotSaveHistory()
    {
        // Arrange
        var saveHandler = new FakeSaveEvaluationHandler();
        var executionTrace = new AiExecutionTrace
        {
            Provider = "Ollama",
            FallbackUsed = false
        };
        var adapter = CreateAdapter(saveHandler, executionTrace);

        // Act
        var result = await adapter.SaveAsync(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(Guid.NewGuid()),
            true,
            Guid.NewGuid(),
            SyntheticCv,
            CreateEvaluation());

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value.Should().Be(AiEvaluationHistorySaveOutcome.Unavailable);
        saveHandler.CallCount.Should().Be(0);
    }

    [Fact]
    public void Given_PreviousProviderVersion_When_BeginningEvaluation_Then_ClearsPreviousMetadata()
    {
        // Arrange
        var context = CreateVersionContext("Ollama", OllamaPromptVersion);

        // Act
        context.BeginEvaluation();

        // Assert
        context.Current.Should().BeNull();
    }

    [Fact]
    public async Task Given_OptedInUnauthenticatedUser_When_SavingEvaluation_Then_PreservesUnauthorizedOutcome()
    {
        // Arrange
        var saveHandler = new FakeSaveEvaluationHandler();
        var adapter = CreateAdapter(saveHandler);
        var evaluation = CreateEvaluation();

        // Act
        var result = await adapter.SaveAsync(
            null,
            true,
            Guid.NewGuid(),
            SyntheticCv,
            evaluation);

        // Assert
        result.Status.Should().Be(ResultStatus.Unauthorized);
        saveHandler.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Given_OptedInRecruiter_When_SavingEvaluation_Then_PreservesForbiddenOutcome()
    {
        // Arrange
        var saveHandler = new FakeSaveEvaluationHandler();
        var adapter = CreateAdapter(saveHandler);

        // Act
        var result = await adapter.SaveAsync(
            AiEvaluationHistoryTestSupport.CreateRecruiterPrincipal(),
            true,
            Guid.NewGuid(),
            SyntheticCv,
            CreateEvaluation());

        // Assert
        result.Status.Should().Be(ResultStatus.Forbidden);
        saveHandler.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Given_HistoryPersistenceUnavailable_When_SavingEvaluation_Then_ReturnsNonFatalUnavailableOutcome()
    {
        // Arrange
        var saveHandler = new FakeSaveEvaluationHandler
        {
            Response = Result<SaveEvaluationResponse>.ServiceUnavailable(
                "Synthetic storage failure detail.")
        };
        var adapter = CreateAdapter(saveHandler);

        // Act
        var result = await adapter.SaveAsync(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(Guid.NewGuid()),
            true,
            Guid.NewGuid(),
            SyntheticCv,
            CreateEvaluation());

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value.Should().Be(AiEvaluationHistorySaveOutcome.Unavailable);
        result.Error.Should().BeNull();
    }

    [Fact]
    public async Task Given_HistoryValidationFailure_When_SavingEvaluation_Then_DoesNotHideTheFailure()
    {
        // Arrange
        var saveHandler = new FakeSaveEvaluationHandler
        {
            Response = Result<SaveEvaluationResponse>.Validation(
                "Synthetic validation detail.")
        };
        var adapter = CreateAdapter(
            saveHandler,
            new AiExecutionTrace { Provider = "Ollama" },
            CreateVersionContext("Ollama", OllamaPromptVersion));

        // Act
        var result = await adapter.SaveAsync(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(Guid.NewGuid()),
            true,
            Guid.NewGuid(),
            SyntheticCv,
            CreateEvaluation());

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("AI evaluation history could not be saved.");
    }

    [Fact]
    public async Task Given_CancellationRequested_When_SavingEvaluation_Then_PropagatesCancellation()
    {
        // Arrange
        var saveHandler = new FakeSaveEvaluationHandler();
        var adapter = CreateAdapter(saveHandler);
        using var cancellationSource = new CancellationTokenSource();
        cancellationSource.Cancel();

        // Act
        var action = () => adapter.SaveAsync(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(Guid.NewGuid()),
            true,
            Guid.NewGuid(),
            SyntheticCv,
            CreateEvaluation(),
            cancellationSource.Token);

        // Assert
        await action.Should().ThrowAsync<OperationCanceledException>();
        saveHandler.CallCount.Should().Be(0);
    }

    private static AiEvaluationHistorySaveAdapter CreateAdapter(
        FakeSaveEvaluationHandler saveHandler,
        AiExecutionTrace? executionTrace = null,
        IAiEvaluationVersionContext? versionContext = null,
        IConfiguration? configuration = null) =>
        new(
            saveHandler,
            new ClaimsPrincipalStudentAccessGuard(),
            executionTrace ?? new AiExecutionTrace { Provider = "Baseline" },
            versionContext ?? new AiEvaluationVersionContext(),
            new AiEvaluationVersionResolver(),
            configuration ?? CreateConfiguration());

    private static AiEvaluationVersionContext CreateVersionContext(
        string provider,
        string version)
    {
        var context = new AiEvaluationVersionContext();
        context.BeginEvaluation();
        context.Record(provider, version);
        return context;
    }

    private static IConfiguration CreateConfiguration() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AIHistory:Evaluation:ConsentVersion"] = ConsentVersion
            })
            .Build();

    private static RecruiterEvaluationResult CreateEvaluation() =>
        new(["C#"], ["Docker"], ["Suggestion not stored."], "Summary not stored.");

    private sealed class FakeSaveEvaluationHandler : ISaveEvaluationHandler
    {
        public Result<SaveEvaluationResponse> Response { get; init; } =
            Result<SaveEvaluationResponse>.Success(
                new SaveEvaluationResponse(Guid.NewGuid(), true));

        public int CallCount { get; private set; }
        public SaveEvaluationCommand? Command { get; private set; }

        public Task<Result<SaveEvaluationResponse>> HandleAsync(
            SaveEvaluationCommand command,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            Command = command;
            return Task.FromResult(Response);
        }
    }
}
