# Sprint 6 P3: Secure AI Evaluation History Configuration

This document describes only configuration and behavior present in the current
AIHistory implementation. It does not imply that AIHistory is fully wired into
production: see [Integration status](#integration-status-and-blockers).

## Required configuration

AIHistory has no configured defaults for these values:

| Configuration key | Required value | Use |
|---|---|---|
| `AIHistory:Fingerprint:Keys:<version>` | One or more Base64-encoded HMAC keys, where `<version>` is a positive integer | Key ring used to calculate CV fingerprints |
| `AIHistory:Fingerprint:CurrentKeyVersion` | Positive integer matching one configured key version | Key used for new fingerprints |
| `AIHistory:Retention:Days` | Positive integer | Number of days added to the UTC evaluation time to calculate expiration |
| `AIHistory:Evaluation:ConsentVersion` | Non-empty version string | Version recorded for the consent text associated with an opted-in save |

The keys are read from .NET configuration. Fingerprint-key and retention-policy
loading is lazy: invalid or missing values surface when an opted-in save first
uses the corresponding service. Invalid fingerprint configuration makes
fingerprinting unavailable; invalid retention configuration makes retention
unavailable. The adapter returns `Unavailable` without saving if the consent
version is missing or whitespace.

There is no `AIHistory:Enabled` or retention cutoff setting. The optional
cleanup registration supports `AIHistory:Cleanup:Enabled` (defaults to
`false`) and `AIHistory:Cleanup:IntervalSeconds` (defaults to `86400` and must
be between `1` and `4294967`, the maximum timer interval in seconds). The
production host registers the worker, but it does not run unless explicitly
enabled. Interval validation is applied only when enabled.

## Secure configuration sources

Use .NET User Secrets for local development or environment variables injected by
the deployment environment. Do not put key values in `appsettings*.json`,
source control, this document, command history shared with others, logs, or the
SQLite database.

### .NET User Secrets (local development)

The API uses `WebApplication.CreateBuilder`, which loads User Secrets in the
Development environment when the API project has a `UserSecretsId`. The current
`src/InternHub.Api/InternHub.Api.csproj` does not declare one. If the team
approves enabling User Secrets for this project, initialize it with:

```powershell
dotnet user-secrets init --project src/InternHub.Api/InternHub.Api.csproj
```

This command adds a `UserSecretsId` to the project file; it is an identifier,
not a secret. Do not make this project-file change as part of this documentation
task. Once the project is configured for User Secrets, set values using the
project path:

```powershell
dotnet user-secrets set "AIHistory:Fingerprint:Keys:1" "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=" --project src/InternHub.Api/InternHub.Api.csproj
dotnet user-secrets set "AIHistory:Fingerprint:CurrentKeyVersion" "1" --project src/InternHub.Api/InternHub.Api.csproj
dotnet user-secrets set "AIHistory:Retention:Days" "30" --project src/InternHub.Api/InternHub.Api.csproj
dotnet user-secrets set "AIHistory:Evaluation:ConsentVersion" "synthetic-consent-v1" --project src/InternHub.Api/InternHub.Api.csproj
```

The 32-zero-byte Base64 key and consent identifier above are synthetic examples
for local setup only. They are public, predictable values and must never protect
real CV data. Use synthetic CVs and offers locally. The consent identifier is a
placeholder, not evidence that a corresponding consent text or UI currently
exists.

User Secrets are a development convenience, not a production secret store. Keep
the application in the Development environment to load them; other
configuration providers or deployment tooling must supply production values.

### Environment variables

The .NET environment-variable provider maps double underscores (`__`) to
configuration path separators (`:`). For example, for a local process in
PowerShell:

```powershell
$env:AIHistory__Fingerprint__Keys__1 = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA="
$env:AIHistory__Fingerprint__CurrentKeyVersion = "1"
$env:AIHistory__Retention__Days = "30"
$env:AIHistory__Evaluation__ConsentVersion = "synthetic-consent-v1"
```

These are synthetic local-only values. Start the API from the same process
environment that received them. In deployed environments, inject the keys from
the approved secret manager and non-secret settings from the deployment
configuration; never echo secret values during deployment diagnostics.

## HMAC key requirements and rotation

`HmacSha256CvFingerprintService` decodes every configured key from Base64 and
requires at least 32 decoded bytes (256 bits). Each key version must parse as a
positive integer. `CurrentKeyVersion` must also be a positive integer and must
refer to an entry in `AIHistory:Fingerprint:Keys`. Missing, malformed, too-short,
or unavailable key configuration does not fall back to a plain hash.

The fingerprint is HMAC-SHA256 over the UTF-8 CV content and is stored as
lowercase 64-character hexadecimal together with the key version. The service
zeros its temporary UTF-8 and hash buffers and clears its in-memory decoded key
buffers when disposed. Configuration-provider strings are not stored in the
history table; do not assume the runtime configuration string is erased by
disposing the service.

Rotation procedure:

1. Generate a new cryptographically random key of at least 32 bytes and encode
   it as Base64 in the approved secret store. Never use the synthetic example
   key for real data.
2. Add it under a new, unused positive version while keeping the prior version
   configured, then set `AIHistory:Fingerprint:CurrentKeyVersion` to the new
   version. New saves will use the selected current version.
3. Restart/redeploy the application so the singleton service's lazily loaded
   key ring uses the new configuration.
4. Retain the old key while operational policy requires it. Existing history
   rows retain their `KeyVersion`; the current read, delete, and expiry paths do
   not re-hash or verify their fingerprints and do not need the old key.
5. Remove an old version only after the team has decided it is no longer needed.
   The application does not re-key existing rows or provide a key-retirement
   workflow. Any code explicitly asking `CreateFingerprint` for a retired
   version will fail because that key is no longer configured.

Key rotation changes fingerprints for the same CV under the newly selected key.
It does not rewrite, decrypt, or otherwise transform existing history.

## Retention, expiration, and deletion

`AIHistory:Retention:Days` must parse as an integer greater than zero. For an
evaluation time supplied by `TimeProvider` in UTC, expiration is calculated as
that time plus the configured number of days. Non-UTC input and date-range
overflow are rejected; there is no configured maximum retention period.

`EfCoreAiEvaluationHistoryRepository.GetByStudentAsync` returns only records
whose `ExpiresAtUtc` is strictly later than the current UTC time. Expired records
are therefore hidden from history reads. `DeleteExpiredAsync` physically deletes
rows whose expiry is at or before the current UTC time.

The authenticated `DELETE /api/v1/ai-history` slice resolves the Student ID
through `IStudentAccessGuard` and calls `DeleteByStudentAsync`. It deletes all
history for that student, including expired rows, and returns success when no
rows exist. It does not accept a student ID from the caller.

The P3-owned `AiEvaluationHistoryExpirationCleanupWorker` periodically invokes
`DeleteExpiredAsync` when explicitly registered with
`AddAiEvaluationHistoryExpirationCleanup` and enabled by configuration. It
creates a DI scope per cleanup, propagates shutdown cancellation, and reports
SQLite failures without logging exception details or history data. The
production host registers the worker, and `AIHistory:Cleanup:Enabled` is
`false` in the checked-in configuration, so scheduled cleanup is disabled by
default. Expired rows remain in SQLite until cleanup is enabled or an
authorized per-student deletion removes them.

## Consent and opt-in

The save handler defaults `HasOptedIn` to `false` and does not save when it is
false. CV Feedback exposes `SaveToHistory`, defaulting to `false`; when true,
the handler authorizes the authenticated Student before evaluation and invokes
the history adapter after a successful evaluation. The adapter requires the
configured non-empty `AIHistory:Evaluation:ConsentVersion` and forwards it
with the save request.

The configured consent version must identify the exact consent text/version
approved by the team and accepted by the user. The application currently
records the configured version when `SaveToHistory` is true; it does not itself
provide an approved consent-text registry or a separate consent acceptance
record. Approval and deployment of the real consent text/version and its
connection to the opt-in UX are release dependencies. A placeholder consent
version is not evidence of valid consent.

## Data stored and privacy precautions

The mapped `AiEvaluationHistories` entity stores:

- student and offer IDs;
- provider and prompt/evaluation version;
- HMAC fingerprint and key version;
- matched and missing skill lists;
- evaluation and expiry timestamps;
- consent version.

Raw CV text, prompts, suggestions, summaries, evidence, and the complete AI
result are not entity properties and are not forwarded to the persistence
repository. HMAC keys are configuration inputs, not persisted history fields.
Treat the fingerprint and associated student/offer metadata as sensitive
pseudonymous data: restrict database access, backups, exports, and diagnostic
access. Do not log CVs, prompts, key values, or full evaluation payloads.

For local development use synthetic CVs and offers only. Do not copy real CV
content or production secrets into test fixtures, SQLite, logs, Git, screenshots,
or documentation.

## Integration status and release dependencies

Production integration is present:

- `PersistenceExtensions.AddPersistence` registers the history repository as
  scoped, using the production `InternHubDbContext` and `TimeProvider`.
- `InternHubDbContext` applies `AiEvaluationHistoryConfiguration`.
- `EnsureExistingSqliteSchema` adds the history table and indexes with
  `CREATE ... IF NOT EXISTS`, preserving existing database tables and rows.
- CV Feedback supports explicit `SaveToHistory` opt-in, pre-evaluation Student
  authorization, and post-success history saving. Successful-provider
  provenance is recorded for Ollama and baseline/fallback, and missing or
  mismatched provenance fails closed.
- The production host registers cleanup; it remains disabled by default through
  `AIHistory:Cleanup:Enabled=false`.
- Production-host SQLite integration tests cover fresh and existing databases,
  preservation of existing data, repeated startup, repository resolution,
  HTTP opt-in/read/delete, student isolation, privacy, and cleanup behavior.

Release dependencies remain: supply real HMAC keys through an approved external
secret provider, approve the actual consent text and immutable version, and
connect that approved consent to the user-facing opt-in before enabling saves
for real users. The repository contains no real HMAC keys.
`EnsureExistingSqliteSchema` is additive and idempotent for the supported prior
schema; it does not repair an already-existing but incompatible or partially
created history table.
