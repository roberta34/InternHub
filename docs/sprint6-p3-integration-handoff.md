# Sprint 6 Person 3 — AI History Integration Handoff

**Status: P3 history components are implemented and independently tested, but production integration is incomplete.** Do not treat AI History persistence, CV Feedback opt-in, or automatic cleanup as active in the production host.

## 1. P3 implementation inventory

### Domain and CQRS

- `src/InternHub.Api/Domain/AIHistory/AiEvaluationHistory.cs` — validated history record; stores student/offer IDs, provider and prompt version, HMAC fingerprint/key version, matched/missing skills, timestamps, and consent version. It has no raw CV, prompt, suggestions, summary, evidence, or complete AI-result properties.
- `src/InternHub.Api/Domain/AIHistory/IAiEvaluationHistoryRepository.cs` — asynchronous add, per-student read/delete, and expired-record delete contract.
- `src/InternHub.Api/Features/AIHistory/AIHistoryModule.cs` — registers P3 handlers/services and maps the history endpoints through the discovered feature-module mechanism. It deliberately does not register persistence or the cleanup worker.
- `src/InternHub.Api/Features/AIHistory/SaveEvaluation/SaveEvaluationCommand.cs`
- `src/InternHub.Api/Features/AIHistory/SaveEvaluation/ISaveEvaluationHandler.cs`
- `src/InternHub.Api/Features/AIHistory/SaveEvaluation/SaveEvaluationHandler.cs`
- `src/InternHub.Api/Features/AIHistory/SaveEvaluation/SaveEvaluationResponse.cs`
- `src/InternHub.Api/Features/AIHistory/GetMyHistory/GetMyHistoryQuery.cs`
- `src/InternHub.Api/Features/AIHistory/GetMyHistory/IGetMyHistoryHandler.cs`
- `src/InternHub.Api/Features/AIHistory/GetMyHistory/GetMyHistoryHandler.cs`
- `src/InternHub.Api/Features/AIHistory/GetMyHistory/GetMyHistoryResponse.cs`
- `src/InternHub.Api/Features/AIHistory/GetMyHistory/Endpoint.cs` — authenticated `GET /api/v1/ai-history`.
- `src/InternHub.Api/Features/AIHistory/DeleteMyHistory/DeleteMyHistoryCommand.cs`
- `src/InternHub.Api/Features/AIHistory/DeleteMyHistory/IDeleteMyHistoryHandler.cs`
- `src/InternHub.Api/Features/AIHistory/DeleteMyHistory/DeleteMyHistoryHandler.cs`
- `src/InternHub.Api/Features/AIHistory/DeleteMyHistory/Endpoint.cs` — authenticated, idempotent `DELETE /api/v1/ai-history`; Student ID is derived from the authenticated principal.

### History infrastructure

- `src/InternHub.Api/Infrastructure/AI/History/ICvFingerprintService.cs`
- `src/InternHub.Api/Infrastructure/AI/History/CvFingerprint.cs`
- `src/InternHub.Api/Infrastructure/AI/History/HmacSha256CvFingerprintService.cs`
- `src/InternHub.Api/Infrastructure/AI/History/IAiEvaluationHistoryRetentionPolicy.cs`
- `src/InternHub.Api/Infrastructure/AI/History/ConfiguredAiEvaluationHistoryRetentionPolicy.cs`
- `src/InternHub.Api/Infrastructure/AI/History/AiEvaluationHistoryConfiguration.cs`
- `src/InternHub.Api/Infrastructure/AI/History/EfCoreAiEvaluationHistoryRepository.cs`
- `src/InternHub.Api/Infrastructure/AI/History/IAiEvaluationHistorySaveAdapter.cs`
- `src/InternHub.Api/Infrastructure/AI/History/AiEvaluationHistorySaveAdapter.cs`
- `src/InternHub.Api/Infrastructure/AI/History/AiEvaluationHistorySaveOutcome.cs`
- `src/InternHub.Api/Infrastructure/AI/History/IAiEvaluationVersionContext.cs`
- `src/InternHub.Api/Infrastructure/AI/History/AiEvaluationVersionContext.cs`
- `src/InternHub.Api/Infrastructure/AI/History/AiEvaluationVersionMetadata.cs`
- `src/InternHub.Api/Infrastructure/AI/History/IAiEvaluationVersionResolver.cs`
- `src/InternHub.Api/Infrastructure/AI/History/AiEvaluationVersionResolver.cs`
- `src/InternHub.Api/Infrastructure/AI/History/AiEvaluationHistoryCleanupOptions.cs`
- `src/InternHub.Api/Infrastructure/AI/History/AiEvaluationHistoryCleanupServiceCollectionExtensions.cs`
- `src/InternHub.Api/Infrastructure/AI/History/AiEvaluationHistoryExpirationCleanupWorker.cs`

### P3 tests and current documentation

- `tests/InternHub.Tests/Unit/AIHistory/AiEvaluationHistoryTests.cs`
- `tests/InternHub.Tests/Unit/AIHistory/SaveEvaluationHandlerTests.cs`
- `tests/InternHub.Tests/Unit/AIHistory/GetMyHistoryHandlerTests.cs`
- `tests/InternHub.Tests/Unit/AIHistory/DeleteMyHistoryHandlerTests.cs`
- `tests/InternHub.Tests/Unit/AIHistory/HmacSha256CvFingerprintServiceTests.cs`
- `tests/InternHub.Tests/Unit/AIHistory/AiEvaluationHistorySaveAdapterTests.cs`
- `tests/InternHub.Tests/Unit/AIHistory/AiEvaluationHistoryExpirationCleanupWorkerTests.cs`
- `tests/InternHub.Tests/Unit/AIHistory/AiEvaluationHistoryHandlerTestSupport.cs`
- `tests/InternHub.Tests/Integration/AIHistory/AiHistorySqliteDbContext.cs`
- `tests/InternHub.Tests/Integration/AIHistory/EfCoreAiEvaluationHistoryRepositoryTests.cs`
- `docs/sprint6-p3-ai-history-configuration.md`
- `docs/sprint6-p3-cv-feedback-history-integration.md`
- `PROMPTS.md` — implementation history; the automatic cleanup entry records the 95-test result.

The standalone SQLite integration fixture applies `AiEvaluationHistoryConfiguration` to a separate `AiHistorySqliteDbContext`. It does **not** exercise the production `InternHubDbContext`, `PersistenceExtensions`, production DI, or existing-database startup behavior.

## 2. Verified test status and production DI blocker

On 2026-12-01, the focused AIHistory test command passed **95/95 tests**:

```powershell
dotnet test tests/InternHub.Tests/InternHub.Tests.csproj --no-restore --filter FullyQualifiedName~AIHistory
```

These tests cover the domain invariants, HMAC/key-version handling, retention and privacy-related shapes, Student identity/isolation at handler level, adapter opt-in/failure/version checks, repository SQLite persistence and expiration, and deterministic cleanup-worker behavior. They are not production-host HTTP integration tests.

The shared Student HTTP integration tests expose a current production DI blocker. A targeted run of `FullyQualifiedName~Integration.Students` produced **15 failures and 13 passes out of 28**. The failing WebApplicationFactory hosts stop while validating the service provider at `Program.cs` build time: `IAiEvaluationHistoryRepository` cannot be resolved when constructing `SaveEvaluationHandler`, `GetMyHistoryHandler`, and `DeleteMyHistoryHandler`. This prevents unrelated Student HTTP tests from starting; it is a host composition failure, not evidence that the Student handlers themselves failed.

There are two linked persistence registration defects:

1. `src/InternHub.Api/Infrastructure/Persistence/PersistenceExtensions.cs` registers neither `IAiEvaluationHistoryRepository` nor `EfCoreAiEvaluationHistoryRepository`.
2. `src/InternHub.Api/Infrastructure/AI/History/EfCoreAiEvaluationHistoryRepository.cs` currently takes the base `Microsoft.EntityFrameworkCore.DbContext`, while `AddPersistence` registers the concrete `InternHubDbContext` via `AddDbContext<InternHubDbContext>`. Registering the repository interface alone will not satisfy that constructor. Prefer changing the repository constructor dependency to `InternHubDbContext`; do not add a redundant or ambiguous base-`DbContext` registration.

## 3. Required production DI and model integration

The shared persistence change belongs in `src/InternHub.Api/Infrastructure/Persistence/PersistenceExtensions.cs`, alongside the existing scoped repositories:

```csharp
services.AddScoped<IAiEvaluationHistoryRepository, EfCoreAiEvaluationHistoryRepository>();
```

Add the corresponding imports for `InternHub.Api.Domain.AIHistory` and `InternHub.Api.Infrastructure.AI.History`. The registration should remain scoped because the repository uses the scoped EF context. Update `EfCoreAiEvaluationHistoryRepository` to accept `InternHubDbContext` and retain its existing `TimeProvider` dependency.

The production model change belongs in `src/InternHub.Api/Infrastructure/Persistence/InternHubDbContext.cs`. In `OnModelCreating`, after `base.OnModelCreating(modelBuilder)`, apply the existing configuration:

```csharp
modelBuilder.ApplyConfiguration(new AiEvaluationHistoryConfiguration());
```

Import `InternHub.Api.Infrastructure.AI.History`. Keep handler/feature registrations in `AIHistoryModule`; keep persistence registrations in `PersistenceExtensions`. `Program.cs` already discovers feature modules, calls `AddPersistence`, and maps module endpoints. Do not duplicate AIHistory mapping or repository registration in `Program.cs`.

The cleanup extension is `AddAiEvaluationHistoryExpirationCleanup(IConfiguration)`, in `src/InternHub.Api/Infrastructure/AI/History/AiEvaluationHistoryCleanupServiceCollectionExtensions.cs`. It is **not called** by the current host. Do not call it or enable its hosted worker until repository DI, production model mapping, and schema integration have passed host-level tests.

## 4. SQLite schema integration for existing databases

`Program.cs` calls `Database.EnsureCreated()` and `EnsureExistingSqliteSchema()`. `EnsureCreated()` creates the current model for a new database; it does not add the AIHistory table or indexes to an existing database. `EnsureExistingSqliteSchema()` currently handles an Offers column and notification outbox objects, not AIHistory. No AIHistory migration is present.

The existing mapping in `src/InternHub.Api/Infrastructure/AI/History/AiEvaluationHistoryConfiguration.cs` defines table `AiEvaluationHistories` with these required columns:

| Property | Persisted representation |
|---|---|
| `Id`, `StudentId`, `OfferId` | Required text values; GUIDs use string conversion |
| `Provider`, `PromptVersion`, `CvFingerprint`, `ConsentVersion` | Required text; provider/prompt/consent max length 100, fingerprint max length 64 |
| `KeyVersion` | Required integer |
| `MatchedSkillsNormalized`, `MissingSkillsNormalized` | Required JSON-serialized text |
| `EvaluatedAtUtc`, `ExpiresAtUtc` | Required timestamps |

The configuration also defines indexes on `(StudentId, EvaluatedAtUtc)` and `ExpiresAtUtc`. The entity has no configured Student/Offer foreign-key relationships. Generate or approve the production schema update from this mapping; do not treat the standalone test context as the production schema.

For existing SQLite files, follow the non-destructive approach documented in `docs/DatabaseSchemaUpdates.md`: back up the database, inspect the current table/index state, apply an additive migration/script that matches the integrated EF model, and verify the resulting table and both indexes. `IF NOT EXISTS` alone does not repair an existing incompatible or partial definition. Never delete/recreate an existing database to install AIHistory. Test the schema update against a copy of an existing pre-AIHistory database and verify pre-existing rows and tables remain intact.

## 5. CV Feedback opt-in, authorization, and adapter wiring

Current CV Feedback remains anonymous and has only `CvText` in `CvFeedbackRequest` and `CvFeedbackCommand`. `CvFeedbackHandler` runs the evaluator without a Student access check and does not call the P3 adapter. The history adapter's authorization occurs **after** it receives the completed evaluation, so it cannot satisfy the required pre-evaluation authorization by itself.

Shared CV Feedback integration work:

1. Add an explicit opt-in field defaulting to `false` to `src/InternHub.Api/Features/Offers/CvFeedback/CvFeedbackRequest.cs` and carry it, together with the server-supplied `HttpContext.User`, in `CvFeedbackCommand.cs`. Do not accept Student ID, fingerprint, key version, expiry, provider version, consent version, or a principal from the request body.
2. Preserve anonymous CV feedback when opt-in is false and do not call the save adapter in that branch.
3. When opt-in is true, use `IStudentAccessGuard.ResolveAuthenticatedStudentAsync` in `CvFeedbackHandler` **before** calling `IRecruiterEvaluationService`. Return 401 for unauthenticated callers and 403 for authenticated non-Students/invalid Student identity. This must prevent the provider from receiving the CV when authorization fails. Do not make the entire endpoint globally Student-only if the no-opt-in anonymous path remains supported.
4. For authorized opt-in requests, begin a fresh version context before evaluation, run the evaluator, and then call `IAiEvaluationHistorySaveAdapter.SaveAsync` with the authenticated principal, opt-in, offer ID, in-memory CV, and completed result. Keep the existing CV Feedback response contract unchanged. Treat `Unavailable` as non-fatal to the feedback result; preserve adapter Unauthorized/Forbidden outcomes and propagate cancellation.
5. Add HTTP/SQLite tests for anonymous opt-out, authorized opted-in Student, unauthenticated opt-in, recruiter opt-in, cross-student isolation, unavailable persistence, cancellation, and proof the AI evaluator is not called before authorization succeeds.

The P3 adapter itself already returns `NotRequested` without work on opt-out, resolves Student identity, returns Unauthorized/Forbidden, fails closed to `Unavailable` when provenance/consent metadata is unavailable, and forwards only the history fields needed by `SaveEvaluationHandler`. `SaveEvaluationHandler` computes the HMAC while CV text is in memory; the raw CV is not part of `AiEvaluationHistory`.

## 6. Provider and prompt-version provenance

The P3 version context/resolver is implemented, but the provider integrations do not populate it:

- `src/InternHub.Api/Infrastructure/AI/Ollama/OllamaRecruiterEvaluationService.cs` contains prompt version `internhub-student-cv-feedback-v2` in its prompt constant/content, but does not call `IAiEvaluationVersionContext.Record`. Record this version only after Ollama has produced and validated the returned evaluation.
- `src/InternHub.Api/Infrastructure/AI/Baseline/KeywordRecruiterEvaluationService.cs` has no established evaluation-version identifier and does not record metadata. The team must define and own a stable baseline version before history can truthfully record baseline evaluations; do not invent or infer a version from the provider name.
- `src/InternHub.Api/Infrastructure/AI/Fallback/OllamaFallbackDecorator.cs` updates `AiExecutionTrace` to identify the final provider and whether fallback occurred, but does not manage version-context metadata. Clear metadata at the start of each evaluation. Ensure a failed Ollama attempt cannot leave stale Ollama metadata attached to a successful Baseline fallback; record the Baseline version only when Baseline returns successfully.
- `src/InternHub.Api/Infrastructure/AI/Fallback/ProviderTraceDecorator.cs`, `src/InternHub.Api/Infrastructure/AI/Fallback/AiExecutionTrace.cs`, and `src/InternHub.Api/Infrastructure/AI/RecruiterEvaluationServiceCollectionExtensions.cs` implement provider selection/tracing and should be covered by the integration tests.

`AiEvaluationVersionResolver` currently accepts only Baseline or Ollama metadata matching the final trace provider, and when fallback is marked it requires Baseline as the final provider. Missing or mismatched metadata returns unavailable rather than persisting a misleading version. Until the provider-side recording is connected, opted-in saves for evaluations lacking metadata must remain unavailable.

## 7. Consent and approved consent-text dependency

`AIHistory:Evaluation:ConsentVersion` is required configuration for a save, but a configured string is not proof of consent. The team must approve and publish the exact consent text, assign it an immutable version, and make the opt-in UI/API acceptance refer to that version. Only record a consent version when the Student explicitly accepted the approved text for that evaluation. Do not trust a client-supplied arbitrary consent-version string or silently substitute a placeholder. Until that mechanism and approved text exist, history saving must remain unavailable/not requested.

## 8. Configuration and secret management

Configured keys currently supported by P3:

| Key | Requirement |
|---|---|
| `AIHistory:Fingerprint:Keys:<version>` | Base64 key ring; each version is a positive integer and each decoded key is at least 32 bytes (256 bits) |
| `AIHistory:Fingerprint:CurrentKeyVersion` | Positive integer naming a configured key; used for new fingerprints |
| `AIHistory:Retention:Days` | Positive integer; expiry is evaluation time plus these days |
| `AIHistory:Evaluation:ConsentVersion` | Non-empty version for the approved, actually accepted consent text |
| `AIHistory:Cleanup:Enabled` | Defaults to `false`; only consulted by the P3 cleanup registration |
| `AIHistory:Cleanup:IntervalSeconds` | Defaults to `86400`; validated from 1 through 4294967 seconds |

The production host does not currently call the cleanup registration, so cleanup configuration alone does not activate the worker. Ollama also uses `Ai:Ollama:Endpoint` and `Ai:Ollama:Model`; these are provider settings, not AIHistory settings.

Use the approved deployment secret manager or environment variables (`__` maps to `:` in .NET configuration). User Secrets are suitable for local development only after the team adds a `UserSecretsId`; `src/InternHub.Api/InternHub.Api.csproj` currently has none. Never put real HMAC keys in Git, appsettings, this document, SQLite, logs, test fixtures, shell output, or deployment diagnostics. Use synthetic CV data and synthetic keys locally. For key rotation, deploy a new version while retaining old versions until policy permits retirement; the record stores `KeyVersion`, but the application does not re-key existing rows or provide a key-retirement workflow. See `docs/sprint6-p3-ai-history-configuration.md` for the verified local setup and rotation procedure.

## 9. Required production-host and privacy tests

After persistence integration, add `WebApplicationFactory<Program>` tests using a fresh, isolated SQLite database per test and the production `InternHubDbContext` model. Use test authentication for Student, Recruiter, and anonymous callers; use a stub evaluator with no Ollama/network dependency. Assert exact HTTP status and response shape plus persisted SQLite state through a fresh scope/context.

At minimum verify:

- Production DI can resolve `IAiEvaluationHistoryRepository`, all three AIHistory handlers, the save adapter, and the cleanup registration when deliberately enabled.
- Production `InternHubDbContext` contains the `AiEvaluationHistories` mapping and indexes.
- `GET` and `DELETE /api/v1/ai-history` return the correct Student-only behavior, isolate records between Students, and deletion is idempotent.
- CV opt-out does not call history persistence; opt-in is authorized before AI evaluation; provider/storage failure behavior follows the adapter contract.
- Stored rows contain only the mapped fields. Raw CV, prompt text, suggestions, summary, evidence, full/unfiltered AI results, and HMAC secrets are absent from persistence and captured logs.
- An existing-schema upgrade preserves existing Student, Offer, candidacy, and Identity data while adding the AIHistory schema.
- The cleanup worker is not active by default and is enabled only after repository DI and schema are ready; test actual host shutdown/cancellation and cleanup against the production repository mapping.

Use the existing `tests/InternHub.Tests/Integration/Infrastructure/InternHubSqliteFactory.cs` only after verifying its configuration remains appropriate. It currently uses real SQLite and allows test-service overrides, but its test authentication defaults to a Recruiter and its database assertions do not cover AIHistory production mapping.

## 10. Ownership boundary and integration checklist

**P3-owned history work:** `src/InternHub.Api/Domain/AIHistory/`, `src/InternHub.Api/Features/AIHistory/`, `src/InternHub.Api/Infrastructure/AI/History/`, `tests/InternHub.Tests/Unit/AIHistory/`, `tests/InternHub.Tests/Integration/AIHistory/`, and the two existing P3 documents under `docs/`.

**Shared integration work requiring coordination:** `src/InternHub.Api/Infrastructure/Persistence/PersistenceExtensions.cs`, `src/InternHub.Api/Infrastructure/Persistence/InternHubDbContext.cs`, the approved existing-database schema update, `src/InternHub.Api/Features/Offers/CvFeedback/`, the provider/fallback provenance surfaces listed above, `src/InternHub.Api/Program.cs` only if a team-approved host registration is required, and production-host tests/fixture changes under `tests/InternHub.Tests/Integration/`.

Keep the cleanup worker disabled until shared persistence registration, production model mapping, and existing-database schema handling are implemented and verified. **No production integration is claimed complete by this handoff.**
