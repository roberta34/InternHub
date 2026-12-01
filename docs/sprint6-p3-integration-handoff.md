# Sprint 6 P3 — AI History Integration Handoff

**Status:** P3 AI History persistence, CV Feedback opt-in/provenance, and cleanup
registration are integrated. Cleanup is registered in the production host but
disabled by default. Deployment HMAC secret provisioning and approval of the
actual consent text/version remain release dependencies.

## 1. Implemented components

### Domain and CQRS

- `src/InternHub.Api/Domain/AIHistory/AiEvaluationHistory.cs` — validated
  history record containing Student/Offer IDs, provider/version, HMAC
  fingerprint/key version, normalized matched/missing skills, timestamps and
  consent version. It does not contain raw CV, prompt, suggestions, summary,
  evidence, or the unfiltered AI result.
- `src/InternHub.Api/Domain/AIHistory/IAiEvaluationHistoryRepository.cs` —
  async add, per-student read/delete, and expiration-delete contract.
- `src/InternHub.Api/Features/AIHistory/AIHistoryModule.cs` — registers
  handlers/services and maps authenticated history endpoints.
- `src/InternHub.Api/Features/AIHistory/SaveEvaluation/` — opt-in save slice.
- `src/InternHub.Api/Features/AIHistory/GetMyHistory/` — authenticated
  `GET /api/v1/ai-history`; only the authenticated Student's unexpired
  history is returned.
- `src/InternHub.Api/Features/AIHistory/DeleteMyHistory/` — authenticated,
  idempotent `DELETE /api/v1/ai-history`; Student ID is derived only from the
  authenticated principal.

### Infrastructure and production integration

- `src/InternHub.Api/Infrastructure/AI/History/HmacSha256CvFingerprintService.cs`
  — Base64 key ring, minimum 32 decoded bytes, versioned HMAC-SHA256.
- `src/InternHub.Api/Infrastructure/AI/History/ConfiguredAiEvaluationHistoryRetentionPolicy.cs`
  — configured expiration calculation.
- `src/InternHub.Api/Infrastructure/AI/History/AiEvaluationHistoryConfiguration.cs`
  — EF mapping and indexes.
- `src/InternHub.Api/Infrastructure/AI/History/EfCoreAiEvaluationHistoryRepository.cs`
  — SQLite persistence, expiry filtering, student deletion and cleanup.
- `src/InternHub.Api/Infrastructure/AI/History/AiEvaluationHistorySaveAdapter.cs`
  — consent/provenance checks and privacy-aware save mapping.
- `src/InternHub.Api/Infrastructure/AI/History/AiEvaluationHistoryExpirationCleanupWorker.cs`
  — periodic scoped cleanup, sequential execution, cancellation and safe
  SQLite-only failure logging.
- `src/InternHub.Api/Infrastructure/Persistence/PersistenceExtensions.cs` —
  scoped repository registration and additive `IF NOT EXISTS` table/index
  creation for existing SQLite databases.
- `src/InternHub.Api/Infrastructure/Persistence/InternHubDbContext.cs` —
  production entity mapping.
- `src/InternHub.Api/Program.cs` — production cleanup registration.
- `src/InternHub.Api/appsettings.json` — cleanup defaults (`Enabled=false`,
  `IntervalSeconds=86400`).

### CV Feedback and provenance integration

- `src/InternHub.Api/Features/Offers/CvFeedback/CvFeedbackRequest.cs` and
  `CvFeedbackCommand.cs` — optional `SaveToHistory=false`.
- `src/InternHub.Api/Features/Offers/CvFeedback/Endpoint.cs` passes the server
  principal to `CvFeedbackHandler`.
- `src/InternHub.Api/Features/Offers/CvFeedback/CvFeedbackHandler.cs`
  authorizes Student identity before evaluation when opted in, then invokes
  history saving only after evaluation success. The CV Feedback response shape
  remains unchanged; persistence failure does not invalidate successful
  feedback.
- `src/InternHub.Api/Infrastructure/AI/Fallback/ProviderTraceDecorator.cs`,
  `OllamaFallbackDecorator.cs`, and `AiExecutionTrace.cs` clear stale metadata
  and record successful provider/version provenance.
- Ollama provenance uses
  `internhub-student-cv-feedback-v2`;
  baseline/fallback provenance uses
  `keyword-baseline-v1`. Missing or mismatched provenance fails closed.

## 2. Verification

The current verified full-suite result is **1,335 passed, 0 failed, 2 skipped**
(`dotnet test --no-restore`); `dotnet build --no-restore` succeeded with zero
warnings and errors. The two skipped tests are opt-in manual provider
evaluations.

Relevant test coverage includes:

- `tests/InternHub.Tests/Unit/AIHistory/` — entity, HMAC, retention, handler,
  adapter, and cleanup-worker unit tests.
- `tests/InternHub.Tests/Integration/AIHistory/` —
  `AiHistoryHttpPrivacyIntegrationTests.cs` covers student opt-in/read,
  anonymous/recruiter authorization, isolation, deletion, persistence across
  host recreation, privacy and baseline/fallback history provenance;
  `AiEvaluationHistoryCleanupIntegrationTests.cs` exercises enabled cleanup
  against SQLite and disabled/invalid configuration.
- `tests/InternHub.Tests/Integration/Persistence/AiEvaluationHistorySchemaIntegrationTests.cs`
  exercises production startup for fresh and existing SQLite databases,
  existing-data preservation, repeated initialization and repository
  resolution.
- `tests/InternHub.Tests/Integration/Offers/CvFeedback/CvFeedbackEndpointTests.cs`
  covers the anonymous opt-out behavior and recruiter rejection.

The integration tests use synthetic CVs, synthetic HMAC key material and fake
evaluators; they do not call Ollama or external services.

## 3. SQLite schema behavior and limit

Production `Program.cs` creates a new database from the EF model and invokes
`EnsureExistingSqliteSchema`. The latter additively creates
`AiEvaluationHistories` and indexes on `(StudentId, EvaluatedAtUtc)` and
`ExpiresAtUtc` using `IF NOT EXISTS`; existing tables and rows are preserved,
and repeated startup is safe. The table follows
`AiEvaluationHistoryConfiguration`. This is not an EF migration. The additive
initializer does not repair an existing but incompatible or partially created
history table; back up and inspect deployed databases before upgrades, following
`docs/DatabaseSchemaUpdates.md`.

## 4. Configuration, consent and release requirements

Supported settings:

| Key | Requirement |
|---|---|
| `AIHistory:Fingerprint:Keys:<version>` | Base64 key; positive integer version; at least 32 decoded bytes |
| `AIHistory:Fingerprint:CurrentKeyVersion` | Positive version present in the key ring |
| `AIHistory:Retention:Days` | Positive integer |
| `AIHistory:Evaluation:ConsentVersion` | Non-empty immutable version of approved consent text |
| `AIHistory:Cleanup:Enabled` | Defaults to `false`; explicitly enable cleanup |
| `AIHistory:Cleanup:IntervalSeconds` | Defaults to `86400`; when enabled, validated from 1 to 4,294,967 |

Supply real keys only through an approved deployment secret provider or
environment variables (`__` maps to `:`). The API project currently has no
`UserSecretsId`; see
`docs/sprint6-p3-ai-history-configuration.md` for verified local synthetic
setup, secret handling and key rotation. Do not put keys in Git, appsettings,
SQLite, logs, test fixtures or documentation.

`SaveToHistory=true` is the implemented opt-in flag and its history record
contains the configured consent version. Release must wait until the team
approves the exact consent text/version and the user-facing opt-in is tied to
that approved text. A configured placeholder alone is not consent proof.
Provision production keys and consent configuration before enabling real-user
history saves.

## 5. Cleanup behavior

`AddAiEvaluationHistoryExpirationCleanup` is registered by the production
host. The worker is present only when
`AIHistory:Cleanup:Enabled=true`; checked-in configuration sets it to `false`.
It waits for periodic timer ticks, scopes repository resolution per iteration,
and performs cleanup sequentially. Do not enable it in an environment until
the production repository and schema are verified there.

## 6. Ownership and shared files

**P3-owned:** `src/InternHub.Api/Domain/AIHistory/`,
`src/InternHub.Api/Features/AIHistory/`,
`src/InternHub.Api/Infrastructure/AI/History/`,
`tests/InternHub.Tests/Unit/AIHistory/`,
`tests/InternHub.Tests/Integration/AIHistory/`, and the P3 documents under
`docs/`.

**Shared integration surfaces coordinated with P1/feature owners:**
`src/InternHub.Api/Infrastructure/Persistence/PersistenceExtensions.cs`,
`src/InternHub.Api/Infrastructure/Persistence/InternHubDbContext.cs`,
`src/InternHub.Api/Program.cs`, `src/InternHub.Api/appsettings.json`,
`src/InternHub.Api/Features/Offers/CvFeedback/`,
`src/InternHub.Api/Infrastructure/AI/Baseline/`,
`src/InternHub.Api/Infrastructure/AI/Ollama/`,
`src/InternHub.Api/Infrastructure/AI/Fallback/`,
`src/InternHub.Api/Infrastructure/AI/RecruiterEvaluationServiceCollectionExtensions.cs`,
and shared integration tests/fixtures under
`tests/InternHub.Tests/Integration/`.
