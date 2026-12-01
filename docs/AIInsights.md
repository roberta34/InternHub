# AI Skill-Gap Insights

Read-only, aggregate statistics about the skills that AI CV evaluations most often report as **missing**,
for a period of whole UTC days, compared with the previous period of the same length.

> **Interpretation warning.** Every number here describes the *output of an AI model* (the Ollama provider or the
> keyword baseline) over the evaluations that students explicitly chose to save. It is an estimate, not ground
> truth about students or the market. It is **not** a probability of being hired, a performance score, or a basis
> for any decision about an individual. No individual result can be read from it by design.

## 1. Endpoint

```
GET /api/v1/ai/insights/skill-gaps?fromDate=yyyy-MM-dd&toDate=yyyy-MM-dd
```

| Parameter | Optional | Meaning |
|---|---|---|
| `fromDate` | yes | First day included (UTC). Default: `toDate - DefaultPeriodDays`. |
| `toDate` | yes | First day **not** included (UTC). Default: today (UTC), so only complete days are reported. |

The period is the half-open interval `[fromDate 00:00Z, toDate 00:00Z)`. The previous period is
`[fromDate - L, fromDate)` where `L = toDate - fromDate`.

| Status | When |
|---|---|
| 200 | Success, including `Status = "InsufficientData"` |
| 400 | Date not in `yyyy-MM-dd`, `fromDate >= toDate`, `toDate` after today, period longer than `MaximumPeriodDays`, or a previous period before `0001-01-01` |
| 401 | Not authenticated |
| 403 | Authenticated but not a recruiter (students are always rejected) |

Authorization is checked before the period is validated, so an anonymous caller never learns why a query would
be invalid.

### Access policy

Policy `AiInsightsReader` (`AiInsightsAuthorization.ReaderPolicyName`): authenticated user with role
`Recruiter` (claim `role` or `ClaimTypes.Role`, case-insensitive) and **no** `Student` role. The handler
additionally calls `IRecruiterAccessGuard`, which fails closed on ambiguous identities. The statistics are global
(all offers); they are not limited to the caller's offers.

### Response

```json
{
  "status": "Available",
  "fromUtc": "2026-11-01T00:00:00Z",
  "toUtc": "2026-12-01T00:00:00Z",
  "previousFromUtc": "2026-10-02T00:00:00Z",
  "previousToUtc": "2026-11-01T00:00:00Z",
  "minimumCohortSize": 10,
  "eligibleEvaluations": 25,
  "distinctContributors": 20,
  "previousPeriodStatus": "Available",
  "suppressedSkillCount": 1,
  "skills": [
    {
      "skill": "sql",
      "missingCount": 15,
      "distinctContributors": 15,
      "frequency": 0.6,
      "smoothedRate": 0.5926,
      "previousSmoothedRate": 0.7727,
      "rateChange": -0.1801,
      "trend": "Falling"
    }
  ]
}
```

With too little data:

```json
{
  "status": "InsufficientData",
  "fromUtc": "2026-11-01T00:00:00Z",
  "toUtc": "2026-12-01T00:00:00Z",
  "previousFromUtc": "2026-10-02T00:00:00Z",
  "previousToUtc": "2026-11-01T00:00:00Z",
  "minimumCohortSize": 10,
  "eligibleEvaluations": null,
  "distinctContributors": null,
  "previousPeriodStatus": null,
  "suppressedSkillCount": 0,
  "skills": []
}
```

`previousPeriodStatus` is `null` when the previous period was not read (the current one was insufficient).

The response never contains student, offer or recruiter identifiers, CV text, fingerprints, key or consent
versions, providers, prompt versions, evidence or free-text suggestions.

## 2. Data source and eligibility

`EfCoreAiInsightsSource` (`Infrastructure/AI/Insights`) reads `AiEvaluationHistories` with `AsNoTracking` and
projects only `Id`, `StudentId`, `OfferId`, `EvaluatedAtUtc`, `ExpiresAtUtc` and `MissingSkillsNormalized`.
The fingerprint, consent version, provider and prompt version are never read. `AiInsightsObservationAggregator`
then applies, in order:

1. **Period:** `fromUtc <= EvaluatedAtUtc < toUtc`.
2. **Expiry:** `ExpiresAtUtc > now` (same rule as the history module; expired rows are invisible even before cleanup).
3. **Duplicates:** one evaluation per (student, offer) - the most recent in the period (ties: higher evaluation id).
   A student who re-runs feedback after improving the CV is counted with the current state only.
4. **Skill names:** trimmed, inner whitespace collapsed, lower-cased invariantly. Empty names, names longer than
   64 characters and names with characters outside `[a-z0-9 +#./_-]` are treated as unknown and ignored. A skill
   counts once per evaluation.
5. **Counting:** `EligibleEvaluations`, `DistinctContributors` (distinct students) and, per skill, `MissingCount`
   and `DistinctContributors`.

Only these counts leave the source (`AiAggregateSnapshot`). Student identifiers exist only in memory inside the
adapter, to count distinct contributors.

## 3. Metrics

Notation for the current period: `E` eligible evaluations, `N` distinct contributors; for a skill `s`:
`m` missing count, `c` distinct contributors. `k` = `MinimumCohortSize`, `alpha` = `SmoothingAlpha`,
`tau` = `TrendTolerance`.

| Metric | Formula | Interpretation |
|---|---|---|
| `missingCount` | `m` | Evaluations (after de-duplication) in which the model reported `s` as missing. |
| `distinctContributors` | `c` | Different students behind those evaluations; drives the privacy threshold. |
| `frequency` | `m / E` | Raw share of evaluations reporting `s` as missing. |
| `smoothedRate` | `(m + alpha) / (E + 2 * alpha)` | Additive (Laplace) smoothing with two outcomes, missing / not missing. Pulls small samples towards 0.5, so a few evaluations cannot produce an extreme value. Bias versus `frequency` is `alpha * (1 - 2f) / (E + 2 * alpha)`, which shrinks as `E` grows. `alpha = 0` disables smoothing. |
| `previousSmoothedRate` | same formula on the previous period | Only when the skill passes the threshold in the previous period too. |
| `rateChange` | `smoothedRate - previousSmoothedRate` | Change in percentage points (0.05 = 5 points). |
| `trend` | `Rising` if `rateChange >= tau` (and > 0), `Falling` if `rateChange <= -tau` (and < 0), else `Stable`; `NotComparable` when no previous rate is exposed | Descriptive only. With 30-day periods it reflects which offers and students happened to be evaluated, not a forecast. |

All ratios are rounded to 4 decimals (`MidpointRounding.AwayFromZero`); the trend uses the rounded values so it
does not depend on floating-point noise. Skills are ordered by `smoothedRate` desc, `missingCount` desc, then
name (ordinal), and at most `MaximumSkills` are returned.

## 4. Cohort thresholds and privacy

- **Global:** if `N < k`, the response is `InsufficientData`: no skills, no counts, and the previous period is not
  read. Real data that is too small yields this answer; nothing is invented.
- **Per skill:** a skill with `c < k` is hidden and only counted in `suppressedSkillCount`. A unique or rare string
  produced by the model (which could carry personal data) therefore never appears.
- **Previous period:** if `N' < k`, `previousPeriodStatus = "InsufficientData"` and every trend is
  `NotComparable`. If the skill has `c' < k` in the previous period, its previous rate is not exposed.
- **Day granularity:** periods are whole UTC days, which limits differencing between overlapping queries.
- Source rows that are internally inconsistent (blank skill, `m <= 0`, `c <= 0`, `c > m`, `m > E`, `c > N`,
  or the same skill twice) are ignored by the calculator.

**Known limitation:** a recruiter who queries many overlapping day ranges can still subtract results and narrow
down small changes. Thresholds and day granularity reduce this risk but do not remove it; a formal guarantee
(for example differential privacy) is out of scope for this sprint. The data is pseudonymous at the source
(see the AI History documentation), and this module only exposes aggregates of it.

## 5. Configuration

Section `AIInsights`. Defaults live in `AiInsightsOptions`; `appsettings.json` does not need an entry. Values are
validated on start and an invalid value stops the application.

| Key | Default | Allowed |
|---|---|---|
| `AIInsights:MinimumCohortSize` | 10 | 5 - 1000 |
| `AIInsights:SmoothingAlpha` | 1.0 | 0 - 10 |
| `AIInsights:DefaultPeriodDays` | 30 | 1 - `MaximumPeriodDays` |
| `AIInsights:MaximumPeriodDays` | 366 | 1 - 366 |
| `AIInsights:TrendTolerance` | 0.05 | 0 - 1 |
| `AIInsights:MaximumSkills` | 50 | 1 - 200 |

Environment variables use `__` instead of `:` (for example `AIInsights__MinimumCohortSize=20`).

## 6. Code map

| Path | Content |
|---|---|
| `Features/AIInsights/AIInsightsModule.cs` | `IFeatureModule`: options, policy, handler, calculator, source. Discovered by the host automatically. |
| `Features/AIInsights/Sources/` | Frozen contract: `IAiInsightsSource`, `AiAggregateSnapshot`, `AiSkillAggregateRow`. |
| `Features/AIInsights/Calculation/` | Pure statistics: calculator, smoothing, trend rules, period. |
| `Features/AIInsights/GetSkillGapInsights/` | Query, handler, response, period resolver, endpoint. |
| `Infrastructure/AI/Insights/` | EF source, observation aggregator, skill name normalizer. |
| `tests/InternHub.Tests/Unit/AIInsights/` | Unit tests, fakes, offline evaluation. |
| `tests/InternHub.Tests/Integration/AIInsights/` | Minimal test host, endpoint and SQLite tests, production-host smoke test. |

The offline evaluation is described in [AIInsightsOfflineEvaluation.md](AIInsightsOfflineEvaluation.md).
