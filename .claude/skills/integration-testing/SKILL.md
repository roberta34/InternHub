---
name: integration-testing
description: "Generates and regenerates InternHub integration tests: HTTP endpoints via xUnit and the existing InternHubSqliteFactory, or direct EF Core repositories via xUnit and isolated migrated SQLite databases. Also generates concurrency tests for atomic persistence services against a temporary file-based SQLite database (Section 4b). Use after the relevant production contracts and persistence exist. Do not use for production CQRS/persistence changes, unit tests, or code review."
---

# Integration-testing skill — InternHub

You generate **integration-test code**, not production behavior. Follow the project architecture and actual implemented contracts. There are **two explicit test modes**:
- **HTTP endpoint integration tests**: use real HTTP requests with `WebApplicationFactory<Program>` and assert the resulting SQLite state.
- **Repository integration tests**: invoke the actual EF Core repository directly against real SQLite and assert persisted state in a fresh `DbContext`. These tests need no HTTP endpoint or `WebApplicationFactory`.
  Choose the mode requested; do not conflate them.

If generation is incorrect, **improve this `SKILL.md`, then regenerate**. Do not manually patch generated production or test code. Do not claim a test passed unless it was executed successfully.

## 1. Before generating — inspect the repository

Read the real files; never invent an endpoint, DTO, field, service registration, or Result shape:

1. `src/InternHub.Api/Program.cs` — startup, `/api/v1` route group, `partial class Program`, `MigrateAndBaseline()` startup behavior, and DI registration.
2. `src/InternHub.Api/Infrastructure/Persistence/` — `InternHubDbContext`, database-registration extension, EF model configurations, and repository implementations.
3. For **HTTP mode**: the requested `Features/<Aggregate>/<UseCase>/` folders — HTTP method, route, request/response, handler, and expected result mapping.
   For **repository mode**: the repository interface, concrete implementation, entity mappings, `DbContext`, entity constructors, and available domain transitions.
4. Relevant Domain models and repository contracts, especially `Offer.Version` and concurrency behavior.
5. `tests/InternHub.Tests/InternHub.Tests.csproj`, existing `Integration/` tests and fixtures, plus `.claude/skills/unit-testing/SKILL.md` for naming/assertion conventions.
6. The current shared `Result` and HTTP mapping, if relevant to failure assertions.

Reuse existing test packages and infrastructure when correct. Do not duplicate fixtures or add dependencies without a demonstrated need. If a required contract or dependency is missing, report it instead of guessing.

## 2. Scope and generation rules

- Generate only the integration fixture and test slices explicitly requested.
- Keep existing vertical slices and production endpoints unchanged. If a production defect is discovered, report the file and problem; fix production code only through its owning skill in the required order.
- Do not refactor unit tests, other members' slices, CI, README, or Postman as a side effect.
- Use **xUnit**, **EF Core + real SQLite**, and **FluentAssertions 7.*** when available in the project.
- For **HTTP mode**, additionally use `WebApplicationFactory<Program>` and `HttpClient`; for **repository mode**, call the real EF Core repository directly without HTTP.
- Tests must run with `dotnet test` and require no running API, Ollama instance, network service, or other external dependency.
- No `UseInMemoryDatabase()` or mocked repository for HTTP integration tests. These would bypass real relational behavior.
- No mocking library. Do not use sleeps, retries, real-time assumptions, or test-order dependence to make tests pass.

## 3. Folder layout and naming

Mirror production use cases as closely as practical:

```text
tests/InternHub.Tests/
└── Integration/
    ├── Infrastructure/
    │   └── InternHubSqliteFactory.cs
    └── Offers/
        ├── UpdateOffer/
        │   └── UpdateOfferEndpointTests.cs
        └── DeleteOffer/
            └── DeleteOfferEndpointTests.cs
```

For other aggregates, replace `Offers` with their actual feature folder. In **repository mode**, put tests under `tests/InternHub.Tests/Integration/Persistence/<RepositoryName>Tests.cs` (or the existing repository-test convention). Preserve a compatible existing project convention where already established.

- Test class: `<UseCase>EndpointTests` for HTTP mode, `<RepositoryName>Tests` for repository mode (or the consistent existing project convention).
- Test method: `Given_<state>_When_<action>_Then_<expected>`.
- Every test visibly separates **Arrange**, **Act**, and **Assert**, with blank lines between sections.
- One meaningful behavior per test. Use `[Theory]` for variations of the *same* behavior.
- Do not write `if`, `for`, `while`, or `switch` into test bodies to compute expected outcomes.
- Use `Guid.NewGuid()` for unique identifiers; never `new Guid()` or magic shared IDs.
- If production behavior is time-dependent, use an explicitly controllable clock; do not rely on current system time to determine the outcome.

## 4. A real, fresh SQLite database for each test

Reuse `InternHubSqliteFactory` for HTTP tests. Its open SQLite connection
normally lives for one test. For independent concurrent connections, use
`useSeparateConnections: true` or the supported temporary-file connection string.
The factory replaces SQLite options before startup. The application's
`MigrateAndBaseline()` creates the migrated schema on that test database.

- `Simulated` is the default and preserves the existing Recruiter default.
  Choose `SimulatedIdentity.Anonymous`, `Student`, `Recruiter`, or `Admin`
  for explicit business-logic cases. Pass a separate AccountId when testing the
  distinction from StudentId or RecruiterId.
- For sensitive access and ownership checks, use `AuthenticationMode.RealBearer`.
  Provision accounts with `CreateAccountAsync` and obtain the token through
  `LoginAsync`, which calls the real HTTP login endpoint. Cover successful
  access, 401 and 403 where relevant. Skip simulated claims for verification of
  Identity token issuance, account deletion and security-stamp invalidation.
- Use the shared `FixedTimeProvider` for deterministic UTC. For the arrange
  phase, use `SeedAsync` or a seed scope. For persisted assertions, use
  `VerifyAsync` or a new DbContext scope with `AsNoTracking()`.
- Dispose all clients, scopes and connections after each test. Isolate test data
  from other tests and from development or production databases.

Use `EnsureCreated()` only to construct a disposable legacy schema explicitly
without migration history, as in the migration baseline tests. Existing
fixtures outside the requested scope are left to their owners.

## 4a. Direct EF Core repository integration tests (repository mode only)

Use this mode only when the task explicitly requests testing an EF Core repository rather than an HTTP endpoint.

1. Read the actual repository interface and implementation, `InternHubDbContext`, entity configurations, and domain constructors before generating tests. Assert only implemented behavior; report missing capabilities instead of inventing new setters or transitions.
2. For **each test**, create and open a new `SqliteConnection("Data Source=:memory:")`; configure `DbContextOptions<InternHubDbContext>` with `UseSqlite(connection)`. Apply `Database.MigrateAsync()` on this isolated test database before seeding. Keep the connection open throughout the test and dispose all contexts and the connection at the end.
3. Seed any required `Student` and `Offer` rows through the real context, respecting existing foreign keys and valid entity constructors, before inserting an `InternshipCandidacy`. Respect Sprint 3's business invariant of at most one active candidacy per `(StudentId, OfferId)` pair: use distinct offers for multiple active candidacies of one student and distinct students for multiple active candidacies of one offer. Do not skip relational constraints or use `UseInMemoryDatabase()`.
4. Instantiate the **real** `EfCoreInternshipCandidacyRepository` (or the actual requested EF repository) with a fresh `InternHubDbContext`. Call the repository method under test, not a mocked interface.
5. Verify persisted data using a **different, newly created `InternHubDbContext`**, preferably with `AsNoTracking()`. Verify both return values and SQLite state. Check unchanged state for false/not-found outcomes when relevant.
6. Cover the requested repository behavior against the actual interface. For new callers, use `GetByIdAsync`, the async query methods and the non-saving `Add` or `Remove` methods where exposed. Use `IUnitOfWork.SaveChangesAsync` for the persisted assertion and distinguish tracked state from saved state. Legacy `*AndSave` tests may verify the legacy contract when affected. Use the agreed active-status set: `Submitted`, `Shortlisted`, `Accepted`, `Waitlisted`; `Rejected` and `Withdrawn` are not active. **Do not invent a status setter**: if status transitions required by `Update` are not yet available from Person 4, report that dependency and test only supported update behavior.
7. Do not create HTTP endpoints, call `WebApplicationFactory`, alter production files, or create a duplicate general SQLite fixture merely to satisfy HTTP-specific rules. Keep Arrange / Act / Assert and Given_When_Then conventions.
8. Run the repository-specific tests and then the full test suite. Report exact pass/fail counts, any blocked cases, and whether SQLite isolation was actually verified.

## 4b. Concurrency tests for atomic persistence services (concurrency mode)

Use this mode when the task asks to prove that an atomic persistence service
(`EfCoreAtomicCandidacySubmission`, `EfCoreAtomicCandidacyDecision`, or a future
`EfCoreAtomic*`) keeps a business invariant under concurrent requests. It overrides the
in-memory rule of §4/§4a for these tests only: one shared in-memory connection cannot
represent two independent requests.

The reference implementation is
`tests/InternHub.Tests/Integration/Persistence/AtomicSubmission/EfCoreAtomicCandidacySubmissionConcurrencyTests.cs`.
Read it first and follow the same helpers and structure. Do not modify it.



### Database

1. One temporary **file-based** SQLite database per test:
   `Path.Combine(Path.GetTempPath(), $"internhub-<area>-{Guid.NewGuid():N}.db")`.
2. Connection string: `Data Source={path};Default Timeout=1;Pooling=False`
   (`Default Timeout=1` makes SQLite contention surface quickly, so production retries are exercised).
3. A keep-alive connection is opened for the database lifetime; on dispose, close it and delete
   the `.db`, `-wal` and `-shm` files.
4. Apply real migrations through one context, then seed through a separate context.
5. Every concurrent operation gets its **own `InternHubDbContext` and connection**, and constructs
   the real service directly (`new EfCoreAtomicCandidacyDecision(context)`).
6. Assert final state through a **new** context with `AsNoTracking()`.

### Deterministic overlap (no timing luck)

1. Acquire an external write lock: open a connection, begin a transaction, execute a no-op write
   (e.g. `UPDATE Students SET Email = Email;`).
2. Start all operations without awaiting them. Each context has a `DbTransactionInterceptor`
   that completes a `TaskCompletionSource` in `TransactionStarting(Async)`.
3. Await all signals with `WaitAsync(TimeSpan.FromSeconds(5))`, then release the write lock.
4. `await Task.WhenAll(...)` and assert.
5. Start each concurrent operation with `Task.Run`. Microsoft.Data.Sqlite's async APIs block
   synchronously, so without `Task.Run` the operations start one after another while the
   write lock is held and may exhaust their busy retries before it is released.

Waiting on these signals is the only allowed wait. No `Thread.Sleep`, `Task.Delay` or retry loops
in test code (retries belong to production code).

### Proving the `Offer.Version` path deterministically

In SQLite the service's transaction already serialises writers, so concurrent calls alone may never
reach the `DbUpdateConcurrencyException` branch. Prove that branch separately with a
`SaveChangesInterceptor` on the deciding context that, in `SavingChangesAsync`, bumps the stored
version of the offer inside the same transaction:

```csharp
await eventData.Context!.Set<Offer>()
    .Where(o => o.Id == offerId)
    .ExecuteUpdateAsync(s => s.SetProperty(o => o.Version, o => o.Version + 1), cancellationToken);
```

EF then emits `UPDATE Offers ... WHERE Version = @original`, matches 0 rows and throws
`DbUpdateConcurrencyException`, which the service must handle. Use a one-shot interceptor to prove
"retry, then succeed" and an always-on interceptor to prove "retries exhausted → `ConcurrencyConflict`".
Verify that the interceptor compiles and runs against the project's EF Core version; if EF rejects it,
report the limitation instead of weakening the assertions.

Do not claim that a sequential test proves the concurrency branch.

## 5. What every HTTP integration test asserts

Every test must assert all applicable parts of the complete behavior:

1. **HTTP status**: exact code, not only `IsSuccessStatusCode`.
2. **Response contract**: parse/assert relevant fields for `200`/`201`; assert `Location` for a created resource; assert meaningful error response for `400`/`404`/`409`; assert no response body for `204` where appropriate.
3. **SQLite state**: query through a fresh scope and verify inserted/changed/deleted/unchanged data, including `Version` where relevant.
4. Do not assert collection ordering unless the endpoint or query explicitly guarantees an order; use order-independent equivalence for unordered results.

At least **one happy-path and one failure-path test per use case**. Add a separate `409 Conflict` scenario only where an actual conflict rule exists. A passing status-only test is incomplete.

For a configured SQLite unique index such as `Students.Email`, test duplicate
creation through real HTTP and require the documented `409 Conflict` response,
a meaningful conflict body, and unchanged SQLite state. If the request instead
propagates `DbUpdateException` or returns `500`, record that as a production
defect; do not rewrite the test to expect the defect. The persistence
implementation must translate only the known unique-index violation, not swallow
unrelated database exceptions.

Use real calls such as `client.PutAsJsonAsync`, `client.DeleteAsync`, `client.GetAsync`, `client.PostAsJsonAsync` with the actual contract and `/api/v1` route. Use JSON helpers only for response shapes that the API really returns.

## 6. InternHub Offer Update / Delete scenarios

When asked to generate Person 4's tests, cover at least:

| Slice | Scenario | HTTP | Required SQLite assertion |
|---|---|---|---|
| UpdateOffer | Existing Offer, valid version and valid data | `204` | New values persist; `Version` increments exactly once |
| UpdateOffer | Missing Offer | `404` | No Offer inserted or changed |
| UpdateOffer | Invalid data | `400` | Existing Offer fields and `Version` unchanged |
| UpdateOffer | Stale `Offer.Version` | `409` | Latest fields and `Version` remain unchanged |
| DeleteOffer | Owner's existing Offer without candidacies | `204` | Offer no longer exists |
| DeleteOffer | Missing Offer | `404` | Database state unchanged |

For the stale-version case, use a **deterministic real-HTTP sequence**: create/read an Offer, perform one successful update with the current version, then send a second update with the *old* version. Assert `409`, its error body, and final persisted state via a fresh DbContext.

Also test a true persistence-level conflict if the code supports a deterministic interleaving using distinct DbContexts. Do not infer that a sequential stale-version test by itself proves the `DbUpdateConcurrencyException` catch path. Avoid timing-based concurrency tests.

The handler should map a stale version or a caught Offer concurrency failure to a Conflict Result; the endpoint maps it to `409`. Test the observable contract, not internal implementation calls.

## 6a. Decide / Get Offer Candidacies

Seed Students, Offers and InternshipCandidacies directly through `InternHubDbContext` (never by
calling Apply or other new endpoints). Use the real constructors; a candidacy in any status is
created with `new InternshipCandidacy(id, studentId, offerId, applicationDate, status)`.
Put the tests in `Integration/InternshipCandidacies/<UseCase>/<UseCase>EndpointTests.cs`,
mark the classes `[Collection("Integration")]`, and read bodies with the real response records
(`DecideInternshipCandidacyResponse`, `GetOfferCandidaciesResponse`).

| Slice | Scenario | HTTP | Required SQLite assertion |
|---|---|---|---|
| Decide | Submitted + `Shortlist` | `200`, body status `Shortlisted` | status `Shortlisted` |
| Decide | Submitted + `Accept`, free slot | `200`, `Accepted` | status `Accepted` |
| Decide | `Accept` when accepted count = `MaximumAvailableSlots` | `200`, `Waitlisted` | status `Waitlisted`; accepted count unchanged |
| Decide | Closed offer + `Accept` (BR-11) | `200`, `Accepted` | status `Accepted` |
| Decide | Invalid action (e.g. `"1"`) | `400` + error text | status unchanged |
| Decide | Missing candidacy | `404` + error text | no candidacy created |
| Decide | Final status (e.g. `Rejected`) + `Accept` | `409` + "cannot be accepted" | status unchanged |
| GetOfferCandidacies | Offer with candidacies (2 students, different dates, plus one candidacy of another offer) | `200`, only that offer's items, newest first, student names | candidacy count unchanged |
| GetOfferCandidacies | Offer without candidacies | `200`, empty list | — |
| GetOfferCandidacies | Missing offer | `404` + error text | no rows created |

## 6b. AtomicDecision

Files:
- `tests/InternHub.Tests/Integration/Persistence/AtomicDecision/EfCoreAtomicCandidacyDecisionTests.cs` (sequential, file-based or in-memory per §4a)
- `tests/InternHub.Tests/Integration/Persistence/AtomicDecision/EfCoreAtomicCandidacyDecisionConcurrencyTests.cs` (§4b)

Seed with real constructors: `new Offer(title, company, requirements, deadline, maximumAvailableSlots)`,
`new Student(...)`, `new InternshipCandidacy(id, studentId, offerId, applicationDate, status)`.
Use a fixed date for `ApplicationDate` and deadlines. Use distinct students for several candidacies
of one offer (partial unique index).

| Scenario | Expected result | Required SQLite assertion |
|---|---|---|
| Submitted + Accept, free slot | `Decided`, status `Accepted` | candidacy `Accepted`; offer `Version` = before + 1 |
| Submitted + Accept, no free slot | `Decided`, status `Waitlisted` | candidacy `Waitlisted`; offer `Version` unchanged |
| Submitted + Shortlist | `Decided`, `Shortlisted` | offer `Version` unchanged |
| Submitted + Reject | `Decided`, `Rejected` | offer `Version` unchanged |
| Final status (e.g. `Rejected`) + Accept | `InvalidTransition` | candidacy and offer unchanged |
| Missing candidacy | `CandidacyNotFound` | no rows changed |
| Closed offer + Accept with free slot (BR-11) | `Decided`, `Accepted` | candidacy `Accepted` |
| Two concurrent accepts, one slot left (§4b overlap) | one `Accepted` and one `Waitlisted` (both `Decided`) | exactly one `Accepted` for the offer |
| Five concurrent accepts, one slot left | at most one result has status `Accepted` | accepted count = `MaximumAvailableSlots`; never more |
| One injected `Version` conflict, then Accept | `Decided`, `Accepted` | candidacy `Accepted`; offer `Version` = before + 1 |
| Injected `Version` conflict on every attempt | `ConcurrencyConflict` | candidacy still `Submitted`; offer `Version` unchanged |

Assert the invariant (`Accepted` count ≤ `MaximumAvailableSlots`) rather than a specific winner;
which request wins is not deterministic and must not be asserted.

The existing HTTP tests in `Integration/InternshipCandidacies/DecideInternshipCandidacy/` must keep
passing unchanged in behaviour (status codes and persisted state). Update only assertions on error
texts that §13 of the cqrs skill changed (`... from its current status.`), and report each change.

## 7. Example using the existing factory

Use the real fixture in `tests/InternHub.Tests/Integration/Infrastructure/InternHubSqliteFactory.cs`.
The actual HTTP Bearer examples are in `CurrentUserAuthenticationEndpointTests`.
For a Recruiter example, create a matching domain identifier and account and
then let the factory log in:

```csharp
using var factory = new InternHubSqliteFactory(
    authenticationMode: InternHubSqliteFactory.AuthenticationMode.RealBearer);
var account = await factory.CreateAccountAsync("Recruiter", recruiterId: Guid.NewGuid());
using var client = await factory.LoginAsync(account.Email, account.Password);
using var response = await client.GetAsync("/api/v1/auth/me");
```

Seed resource ownership explicitly for protected writes. Verify HTTP status and
the real response shape, then read the persisted data from a separate no-tracking
scope. Read a string, JSON document or ProblemDetails as specified by the endpoint.

## 8. Self-check before finishing

- [ ] Production startup, repository implementation, and EF registrations inspected before editing.
- [ ] The requested mode (HTTP or repository) is followed, with no invented contracts.
- [ ] For **HTTP mode**, tests use actual request/response records and `/api/v1` routes.
- [ ] For **HTTP mode**, the existing factory sends real HTTP requests. Sensitive authorization checks use Identity login in `RealBearer` mode.
- [ ] For **repository mode**, the real EF repository is invoked directly, with valid relational seed data and a fresh verification context.
- [ ] The test database is isolated and migrated, or explicitly models a legacy database without history. Deliberate concurrency gets independent connections.
- [ ] No test connects to on-disk development/production SQLite.
- [ ] Real relational constraints and concurrency are exercised (not EF InMemory provider).
- [ ] For HTTP mode, status and response body are asserted; for both modes, fresh-context SQLite state is asserted.
- [ ] Happy path and failure/empty path exist for each requested behavior where applicable.
- [ ] For HTTP Offer Update tests, a stale version asserts `409` and preserves current data.
- [ ] Every method follows `Given_When_Then`; AAA sections are visible.
- [ ] Use deterministic time and coordination. Keep service doubles limited to the requested integration boundary, such as a fake Ollama HTTP transport.
- [ ] `dotnet build` and `dotnet test` pass, or exact failures are reported.

## 9. Report after generation

Return a concise report containing:

1. Files added, changed, and deleted.
2. For **HTTP mode**, a table `Test | Endpoint | Expected HTTP | Database assertion`; for **repository mode**, `Test | Repository method | Expected result | SQLite assertion`.
3. `dotnet build` and `dotnet test` outcomes, including passed/failed counts.
4. Actual defects, missing contracts, assumptions, or untested concurrency paths.
5. Any skill improvement (problem observed, change in `SKILL.md`, and improvement after regeneration) that should be logged in `PROMPTS.md`. Do **not** fabricate prompt history or outcomes.

Do not commit unless explicitly requested.
