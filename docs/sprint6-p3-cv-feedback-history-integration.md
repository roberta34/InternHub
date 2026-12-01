# Sprint 6 P3: CV Feedback history integration

The P3-owned `IAiEvaluationHistorySaveAdapter` is registered by `AIHistoryModule`.
It accepts the completed `RecruiterEvaluationResult`, temporary CV text, offer ID,
authenticated principal, and opt-in flag. It forwards only matched/missing skills,
the traced provider, and the evaluation version from the P3-owned
`IAiEvaluationVersionContext` to `ISaveEvaluationHandler`. The version resolver
requires the metadata's provider to match the final provider in `AiExecutionTrace`.
Missing or mismatched metadata safely produces `Unavailable`, without attempting
to save history. Consent version remains required from trusted configuration at
`AIHistory:Evaluation:ConsentVersion`; it must correspond to the consent text
accepted through the future explicit opt-in mechanism.

The current provider/decorator code does not populate this P3-owned version
context, so opted-in history saves remain unavailable until the following shared
integration work is agreed:

1. In `src/InternHub.Api/Features/Offers/CvFeedback/CvFeedbackHandler.cs`, begin
   `IAiEvaluationVersionContext` before calling `IRecruiterEvaluationService`.
2. In `src/InternHub.Api/Infrastructure/AI/Ollama/OllamaRecruiterEvaluationService.cs`,
   record the existing prompt-version constant only when Ollama produces the
   returned result.
3. In `src/InternHub.Api/Infrastructure/AI/Baseline/KeywordRecruiterEvaluationService.cs`,
   record an evaluation version only after the team establishes and owns that
   version; no baseline version is assumed by P3.
4. In `src/InternHub.Api/Infrastructure/AI/Fallback/OllamaFallbackDecorator.cs`,
   clear or replace the metadata when fallback begins and ensure the final
   result's provider records its own metadata. If fallback returns the baseline
   result without an established baseline version, history saving remains
   unavailable.

When CV Feedback integration is approved, the minimal changes in the shared
feature are:

1. In `CvFeedbackRequest.cs` and `CvFeedbackCommand.cs`, add an opt-in property
   defaulting to `false` and carry the server-supplied `HttpContext.User`; do
   not accept a student ID, fingerprint, key version, or expiry from the client.
2. In `Endpoint.cs` and `CvFeedbackHandler.cs`, require an authenticated Student
   before AI evaluation when opted in. With opt-in off, preserve existing
   anonymous feedback behavior and do not call the adapter.
3. Inject `IAiEvaluationVersionContext` and `IAiEvaluationHistorySaveAdapter`
   into the CV Feedback handler. Begin metadata collection before evaluation,
   then pass the completed result and raw CV while still in memory. Keep the
   existing CV Feedback response unchanged. Treat `Unavailable` as non-fatal to
   the evaluation response, but preserve adapter `Unauthorized`/`Forbidden`
   results and propagate cancellation.

Before runtime integration, the shared persistence layer must register
`IAiEvaluationHistoryRepository` and apply its entity configuration to the
production DbContext. The current independent SQLite test DbContext does not
provide that production registration. `AiExecutionTrace` is registered by the existing CV Feedback module; the
version context, resolver, and adapter are registered by `AIHistoryModule`.
