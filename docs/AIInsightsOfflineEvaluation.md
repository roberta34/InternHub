# AI Skill-Gap Insights - Offline Evaluation

The offline evaluation checks that the insights pipeline produces the statistics we expect on data whose answer
is known in advance. It runs in the normal test suite, needs no database, no network and no AI provider.

- Dataset: `tests/InternHub.Tests/Unit/AIInsights/Evaluation/SyntheticSkillGapDataset.cs` (C#, fully synthetic).
- Pipeline: `OfflineSkillGapPipeline` - the same `AiInsightsObservationAggregator` used by the real adapter,
  followed by `SkillGapInsightsCalculator`, reading the previous period only when the current one is sufficient
  (exactly like the handler).
- Tests: `SkillGapOfflineEvaluationTests`.

**What it does not measure:** whether the AI model detects missing skills correctly. That is the job of the
provider evaluation in `docs/ai-evaluation/`. Here the model output is taken as given, and the module is
evaluated on how faithfully it aggregates it. The resulting numbers remain estimates produced by a model, not
ground truth, and must never be presented as hiring or performance probabilities.

## 1. Settings

`MinimumCohortSize = 10`, `SmoothingAlpha = 1`, `TrendTolerance = 0.05`, `MaximumSkills = 50`.
Current period `[2026-11-01, 2026-12-01)`, previous period `[2026-10-02, 2026-11-01)`, now `2026-12-01T09:00Z`.

## 2. Main scenario and hand-computed expectations

Rows in one list, as in the real table:

| Group | Rows | Expected effect |
|---|---|---|
| Students 1-20, offer 1, 2026-11-10 | docker missing for 1-14 (mixed `Docker` / ` docker `), sql for 1-10, kubernetes for 1-4, `<script>` for 16, an e-mail-like string for 17 | counted; casing merged; invalid names dropped |
| Students 11-15, offer 2, 2026-11-12 | `SQL` | counted (different offer = different evaluation) |
| Students 1-5, offer 1, 2026-11-05 | rust | dropped: older evaluation of the same (student, offer) |
| Students 21-30, offer 1, 2026-11-15, expired 2026-11-30 | docker | dropped: expired before now |
| Students 31-40, offer 1, 2026-12-01 08:00 | docker | dropped: after the end of the period |
| Students 1-20, offer 1, 2026-10-15 | docker for 1-10, sql for 1-16 | previous period only |

Current period: `E = 20 + 5 = 25`, `N = 20`.

| Skill | m | c | frequency `m/E` | smoothed `(m+1)/(E+2)` | previous `(m'+1)/(20+2)` | change | trend |
|---|---|---|---|---|---|---|---|
| sql | 15 | 15 | 15/25 = 0.6 | 16/27 = 0.5926 | 17/22 = 0.7727 | -0.1801 | Falling |
| docker | 14 | 14 | 14/25 = 0.56 | 15/27 = 0.5556 | 11/22 = 0.5 | +0.0556 | Rising |
| kubernetes | 4 | 4 | - | - | - | - | hidden (`c < 10`), `suppressedSkillCount = 1` |

Without de-duplication, expiry and period filtering, docker would have been reported for 34 students and rust
would have appeared; the tests prove neither happens.

## 3. Checks

| Check | Test | Result |
|---|---|---|
| Aggregates of the current period (duplicates, expired, out-of-period, unknown skills) | `..._IgnoresDuplicatesExpiredOutOfPeriodAndInvalidSkills` | exact match |
| Full report equals the table above | `..._MatchesHandComputedStatistics` | exact match (4 decimals) |
| Same input twice | `..._ResultsAreIdentical` | identical |
| Reversed input order | `..._ResultDoesNotDependOnOrder` | identical |
| Extra older duplicates of every evaluation | `..._ResultIsUnchanged` | identical |
| Only 9 students | `..._ReturnsInsufficientDataInsteadOfEstimates` | `InsufficientData`, no counts |
| Rare skill with 9 / 10 / 11 contributors | `..._ShowsItOnlyFromThreshold` | hidden / shown / shown |
| Known proportion `p` (6 cohorts, 20-100 students) | `..._SmoothedRateStaysWithinSmoothingBias` | `frequency = p`; `|smoothedRate - p| <= alpha * |1 - 2p| / (E + 2 * alpha)` (+ rounding); estimate lies between `p` and 0.5 |
| Same `p = 0.2`, cohorts of 50, 100, 1000 | `..._EstimationErrorShrinks` | error decreasing (0.0115, 0.0059, 0.0006), below 0.001 at 1000 |

The SQLite adapter and the HTTP endpoint repeat the key cases (period bounds, expiry at exactly "now",
duplicates, threshold at 9 vs 12 students, no identifiers in the JSON body) in
`tests/InternHub.Tests/Integration/AIInsights/`.

## 4. Limitations

- **Model estimates, not truth.** A skill reported as missing may be a model error (false negative on the CV) or
  an artefact of how the offer was written. The statistics inherit every bias of the provider and of the prompt
  version; mixing providers or prompt versions in one period mixes their biases.
- **Selection bias.** Only evaluations whose students opted in to history are counted, so the cohort is not a
  random sample of students or offers.
- **Small periods are noisy.** Smoothing limits extreme values but a trend over two 30-day windows is still
  descriptive, not a forecast; no calibrated model exists for prediction in this sprint.
- **Skill vocabulary.** Names are normalized syntactically only (`C#` and `csharp` remain different skills); there
  is no synonym table in this module.
- **Privacy.** Thresholds and day granularity reduce, but do not mathematically prevent, differencing attacks
  across many overlapping queries (see `AIInsights.md`, section 4).
