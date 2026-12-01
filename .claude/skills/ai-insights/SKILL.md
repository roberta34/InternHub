---
name: ai-insights
description: Generate and maintain InternHub's AI Skill-Gap Insights module - a pure, deterministic statistical aggregation of missing skills from minimized AI evaluation history, a read-only CQRS endpoint protected by an authorization policy and a cohort threshold, a real aggregate-only adapter over AI History, and an offline evaluation on synthetic data. Use when creating, extending or regenerating anything under Features/AIInsights, Infrastructure/AI/Insights or tests/**/AIInsights; not for AI History, AI providers, persistence schema, Program.cs or other features.
---

# AI Insights Skill - InternHub

The module answers one question: **which skills are most often reported as missing by AI evaluations, for a period, compared with the previous period** - as aggregate counts only, never per person.

- It describes AI model output. It is **not ground truth** and never a hiring, ranking or performance score.
- Nothing personal leaves the source adapter: no student or offer identifier, CV text, fingerprint, prompt, evidence or free-text suggestion.

**Generation rule:** do not hand-patch generated code. If output is wrong, fix this `SKILL.md` first, then regenerate the affected files and re-run verification.

## 1. Inspect before generating

Open and verify (read-only) before writing anything:

1. `Features/Shared/IFeatureModule.cs`, `Result.cs`, `ResultHttpMapping.cs`, `ApiRoutes.cs` - exact members. `Program.cs` discovers every `IFeatureModule` by reflection and maps it on `/api/v1`; the module is wired through that, never by editing `Program.cs`.
2. `Features/InternshipCandidacies/RecruiterAccess/` - `IRecruiterAccessGuard`, `RecruiterAccessResult.ToFailure<T>()`.
3. The AI History entity and EF mapping (read-only): property names, how skill lists and dates are stored, what "expired" means.
4. An existing module (for example the AI History module) and its unit/integration tests for naming, folders and fakes.
5. `.editorconfig` and the test project's packages (xUnit 2.x, FluentAssertions 7.x, no mocking library).

**Stop and report** if a symbol differs from what this skill assumes. Never invent members.

## 2. File scope (strict)

- **May create or change only:** `src/**/Features/AIInsights/**`, `src/**/Infrastructure/AI/Insights/**`, `tests/**/AIInsights/**`, `.claude/skills/ai-insights/**`, `docs/AIInsights*.md`, `docs/prompts/parts/p4.md`.
- **Never change:** `Program.cs`, the application `DbContext`, migrations, persistence extensions, any `.csproj`, `global.json`, CI, `.editorconfig`, `README.md`, `PROMPTS.md`, `appsettings*.json`, Postman files, AI History code (`Features/AIHistory`, `Infrastructure/AI/History`, `Domain/AIHistory`) or other features. If a change seems to need one of them, stop and ask.
- No new packages. Test data lives in C# classes, not in files that would need copying to the output directory.
- Keep CRLF line endings. Use Edit for existing files.

## 3. Frozen contract (do not rename)

```csharp
public sealed record AiSkillAggregateRow(string Skill, int MissingCount, int DistinctContributors);
public sealed record AiAggregateSnapshot(int EligibleEvaluations, int DistinctContributors, IReadOnlyList<AiSkillAggregateRow> Skills);
public interface IAiInsightsSource
{
    Task<AiAggregateSnapshot> LoadAggregatesAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);
}
```

The source returns counts only. Distinct contributors are computed inside the source from identifiers that never leave it.

## 4. Layout

```text
src/InternHub.Api/Features/AIInsights/
  AIInsightsModule.cs            IFeatureModule: options, policy, handlers, source
  AiInsightsOptions.cs           section "AIInsights", defaults in code, validated on start
  AiInsightsAuthorization.cs     named policy
  Sources/                       frozen contract
  Calculation/                   pure statistics, no I/O, no clock
  GetSkillGapInsights/           Query, IHandler, Handler, Response, Endpoint, period resolver
src/InternHub.Api/Infrastructure/AI/Insights/
  EF source (projection only), pure observation aggregator, skill name normalizer
tests/InternHub.Tests/Unit/AIInsights/          mirrors the folders above + Fakes/ + Evaluation/
tests/InternHub.Tests/Integration/AIInsights/   minimal test host, endpoint tests, SQLite source tests
```

Namespace = folder path (`InternHub.Api.Features.AIInsights.Calculation`, `InternHub.Tests.Unit.AIInsights.Fakes`, ...).

**The module is live as soon as it compiles:** the production host discovers it, and some existing integration tests run that host in `Development`, where the DI container is validated on build. Every service the module registers must therefore be resolvable at every commit. Until the real adapter exists, register an empty, fail-closed source (`EmptyAiInsightsSource`, zero counts, which yields `InsufficientData`) instead of leaving `IAiInsightsSource` unregistered; the real adapter replaces that registration, it is never added beside it.

## 5. Statistics (single source of truth for formulas)

Period `[from, to)` in whole UTC days; previous period `[from - L, from)` with `L = to - from`.

Source eligibility: evaluated inside the period, not expired at "now" (`ExpiresAtUtc > now`), one evaluation per (student, offer) - the latest one (ties broken by id). Skill names are trimmed, inner whitespace collapsed, lower-cased invariantly; empty, longer than 64 characters or containing characters outside `[a-z0-9 +#./_-]` are ignored; a skill counts once per evaluation.

With `E` eligible evaluations, `N` distinct contributors, and per skill `m` (missing count) and `c` (distinct contributors), threshold `k`, smoothing `alpha`, tolerance `tau`:

- frequency `f = m / E`
- smoothed rate (additive / Laplace, two outcomes) `r = (m + alpha) / (E + 2 * alpha)`
- `N < k` -> `InsufficientData`: no skills, no counts, previous period not loaded
- `c < k` -> skill hidden, counted in `SuppressedSkillCount`
- previous `N' < k` -> every trend `NotComparable`; previous `c' < k` (or absent) -> `NotComparable`, previous rate not exposed
- otherwise `delta = r - r'`: `Rising` if `delta >= tau`, `Falling` if `delta <= -tau`, else `Stable`
- invalid source rows (blank skill, `m <= 0`, `c <= 0`, `c > m`, `c > N`) are ignored
- order: `r` desc, `m` desc, skill ordinal asc; at most `MaximumSkills`; ratios rounded to 4 decimals (`MidpointRounding.AwayFromZero`)

Defaults: `MinimumCohortSize = 10` (5..1000), `SmoothingAlpha = 1.0` (0..10), `DefaultPeriodDays = 30`, `MaximumPeriodDays = 366`, `TrendTolerance = 0.05` (0..1), `MaximumSkills = 50` (1..200).

## 6. HTTP contract

`GET /api/v1/ai/insights/skill-gaps?fromDate=yyyy-MM-dd&toDate=yyyy-MM-dd` (both optional).

- Default `toDate` = today (UTC, from `TimeProvider`), so only complete days; default `fromDate = toDate - DefaultPeriodDays`.
- 400 for unparsable dates, `from >= to`, `to` after today, or a period longer than `MaximumPeriodDays`.
- Policy `AiInsightsReader`: authenticated, role `Recruiter` (claim `role` or `ClaimTypes.Role`, case-insensitive), no `Student` role. The handler also calls `IRecruiterAccessGuard` (fail closed). Order: 401/403 before 400.
- `InsufficientData` is a normal 200 response with `Status = "InsufficientData"`.
- Enums are exposed as strings (`.ToString()`), never as numbers.

## 7. Code style (mandatory)

- Vertical slice: `Query` + `I<UseCase>Handler` + `<UseCase>Handler` + `Response` + `Endpoint` (static `Map(RouteGroupBuilder)`).
- `Result<T>` for every expected outcome; HTTP mapping only through `ResultHttpMapping.ToFailure()`.
- **No `switch`** (statement or expression). Use lookup tables, ordered rule lists or polymorphism.
- Every `if` has braces.
- Time only from an injected `TimeProvider`; never `DateTime.Now` / `DateTime.UtcNow` / `DateTimeOffset.UtcNow`.
- Full, clear names; no abbreviations (`evaluation`, not `eval`; `cancellationToken`, not `ct`).
- No logging of skills, identifiers or snapshots.
- Source files stay pure ASCII. Non-ASCII test data is written as C# escapes (`"ă"`); after writing, check the bytes (`grep` for bytes `0x80-0xFF`), because editors and tools may silently turn escapes into the real characters.
- Comments in Romanian **without diacritics**, short, casual and natural. Only where the code is not obvious.

Example:

```csharp
public static class AdditiveSmoothing
{
    public static double Rate(int missingCount, int totalCount, double alpha)
    {
        // netezire Laplace pe doua clase: lipseste / nu lipseste
        var denominator = totalCount + (2 * alpha);

        if (denominator <= 0)
        {
            return 0;
        }

        return (missingCount + alpha) / denominator;
    }
}
```

## 8. Tests (mandatory)

- Names `Given_<state>_When_<action>_Then_<result>`; `// Arrange`, `// Act`, `// Assert` separated.
- No `if`, `for`, `foreach`, `while` or `switch` inside test methods; use `[Theory]` + `[InlineData]` / `[MemberData]`. Data builders in support classes may use LINQ.
- Fixed UTC dates (`DateTimeKind.Utc`), hand-written `FixedTimeProvider`.
- Hand-written fakes with counters (`LoadCalls`, `CallCount`, `Last...`); no Moq or other mocking library.
- SQLite: a real in-memory connection opened per test (`Data Source=:memory:`), never `UseInMemoryDatabase`; integration tests use `[Collection("Integration")]`.
- Endpoint tests use a **minimal host** that registers only authentication for tests, authorization, `TimeProvider`, the `DbContext` on the test connection and this module (`RegisterServices` + `MapEndpoints` on `/api/v1`). One smoke test may use the existing production-host factory, unchanged, to prove the module is discovered.
- Privacy assertions check the raw JSON body for identifiers and seeded values.
- Synthetic identifiers and skills only. Never real CV text or secrets.
- Offline evaluation datasets: any skill whose estimate is measured needs at least `MinimumCohortSize` distinct contributors, otherwise it is (correctly) suppressed and there is nothing to measure. Expected values are hand-computed, written as literals and explained in `docs/AIInsightsOfflineEvaluation.md`.
- To reverse an array write `Enumerable.Reverse(items)`: on C# 14 `items.Reverse()` binds to the in-place `MemoryExtensions.Reverse(Span<T>)`, which returns `void`.

## 9. Verification after every stage

1. `dotnet build` - 0 errors, 0 warnings.
2. `dotnet test` - all green; report the real passed/skipped numbers.
3. `git status` shows only paths from section 2; files are CRLF.
4. Grep the new files for `switch`, `DateTime.Now`, `DateTime.UtcNow`, `Moq`, and for `if`/`for`/`foreach`/`while` inside test files.
5. One Conventional Commit per stage, no push.
