# Sprint 6 P3: CV Feedback history integration

CV Feedback and AI History are integrated. The request contract adds
`SaveToHistory` with a default of `false`; existing callers retain anonymous
feedback behavior and the response contract is unchanged.

## Request and authorization flow

`src/InternHub.Api/Features/Offers/CvFeedback/CvFeedbackRequest.cs` carries
the optional flag into `CvFeedbackCommand.cs`. `Endpoint.cs` passes
`HttpContext.User` as the authenticated principal; no Student ID, provider
version, consent version, fingerprint, or key version is accepted from the
client.

In `CvFeedbackHandler.cs`, an opt-in request resolves the Student identity
through `IStudentAccessGuard` before invoking the evaluator. Anonymous callers
receive Unauthorized; authenticated non-students receive Forbidden. With
opt-in disabled, this Student authorization and history save are not invoked.
After a successful evaluation, the handler calls
`IAiEvaluationHistorySaveAdapter.SaveAsync`. Authorization outcomes are
preserved, and cancellation propagates.

An unavailable or failed history save does not change successful feedback. A
sanitized warning is logged for unsuccessful/unavailable save outcomes and
unexpected save exceptions; the warning contains no CV, prompt, AI output,
HMAC key, or fingerprint.

## Successful provider/version provenance

`IAiEvaluationVersionContext` is scoped and reset at the start of each
evaluation by the provider tracing decorators. The final successful provider
and its version are recorded only after the result returns successfully:

- Ollama: `internhub-student-cv-feedback-v2`.
- Keyword baseline: `keyword-baseline-v1`.
- Ollama fallback: records baseline and `keyword-baseline-v1` after the
  fallback result succeeds, not the failed Ollama provider/version.

`AiEvaluationVersionResolver` requires the metadata provider to match the
final `AiExecutionTrace` provider and fails closed if metadata is absent,
unsupported, or inconsistent. Relevant code is in
`src/InternHub.Api/Infrastructure/AI/Fallback/ProviderTraceDecorator.cs`,
`OllamaFallbackDecorator.cs`, `AiExecutionTrace.cs`,
`src/InternHub.Api/Infrastructure/AI/History/AiEvaluationVersionContext.cs`,
and `AiEvaluationVersionResolver.cs`.

## Persistence and privacy

`AIHistoryModule` registers the save adapter and handlers. The shared
`PersistenceExtensions` registers `IAiEvaluationHistoryRepository` as scoped,
and `InternHubDbContext` applies `AiEvaluationHistoryConfiguration`.
`EnsureExistingSqliteSchema` additively creates the history table and indexes
for an existing SQLite database. Production-host tests cover fresh/existing
schema startup, preserved existing data, repeated initialization, and
repository resolution.

The adapter passes CV content only in memory to the save handler, which
computes an HMAC fingerprint. The history entity persists the fingerprint,
provider/version, normalized matched/missing skills, IDs, timestamps, and
consent version; it does not persist raw CV text, prompts, suggestions,
summaries, evidence, or the complete AI response.

## Consent and deployment requirements

`AIHistory:Evaluation:ConsentVersion` must be supplied through trusted
configuration. The current request opt-in flag performs the implemented
opt-in behavior and that configured version is stored with the history row.
The team must still approve the exact consent text and immutable version, and
the user-facing opt-in must clearly represent acceptance of that text before
real-user history saving is released. A placeholder configuration value is
not proof of consent.

Real HMAC keys must be provisioned through an approved secret manager or
environment configuration. The repository has no production key values.
See `docs/sprint6-p3-ai-history-configuration.md` for key requirements,
rotation, local synthetic configuration, retention and cleanup.

## Verification

`tests/InternHub.Tests/Unit/Offers/CvFeedback/CvFeedbackHandlerTests.cs`
covers opt-in/off behavior, pre-evaluation authorization, unavailable and
failed history saving, authorization-result preservation, and cancellation.
HTTP/SQLite coverage is in
`tests/InternHub.Tests/Integration/Offers/CvFeedback/CvFeedbackEndpointTests.cs`
and `tests/InternHub.Tests/Integration/AIHistory/AiHistoryHttpPrivacyIntegrationTests.cs`.
The latter uses fake evaluators and synthetic test values; no Ollama or
external service is required.
