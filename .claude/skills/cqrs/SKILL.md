---
name: cqrs
description: Generates and converts InternHub vertical slices to CQRS (Commands, Queries, handlers behind interfaces, Result-based outcomes, minimal API endpoints on a shared /api/v1 group). Use when asked to create, convert or regenerate a use case (Create/Update/Delete/GetById/GetAll) for Student, Offer, InternshipCandidacy or any future entity under src/InternHub.Api/Features. Do not use it for persistence (efcore-sqlite-repositories skill), tests (unit-testing / integration-testing skills) or reviews (code-review skill).
---

# CQRS skill — InternHub

You generate production code for one vertical slice at a time:

```
HTTP Endpoint -> Handler Interface -> Handler -> Repository Interface -> Persistence
```

Edit existing slices in place and preserve callers. When a recurring mistake comes from skill guidance, correct that guidance separately.

## 1. Before writing anything — read the real code

Never guess names, routes or contracts. Before generating, open and read:

1. `src/InternHub.Api/Program.cs`: how services are registered and how routes are grouped.
2. The existing slice under `Features/<Aggregate>/<UseCase>/` and `docs/api/sprint7-contracts.md`. Check request/response records, current behavior, target access and ownership.
3. The Domain entity (`Domain/<Aggregate>/`): public constructor/factory, update methods, how invalid data is reported (exception or result).
4. The existing repository and `IUnitOfWork` contracts, or the slice's existing atomic service contract. Prefer async methods in new or migrated slices and preserve existing callers.
5. `Features/Shared/` (Result type, HTTP mapping, route group). If it exists, reuse it unchanged. Generate it only when it does not exist.
6. `IFeatureModule` and an existing Sprint 3 feature module, when generating a new feature. New modules must participate in the shared module discovery mechanism instead of adding registrations or endpoint mappings directly to `Program.cs`.

InternHub specifics (verify, do not assume they never change):
- `Student` is created with `new Student(id, fullName, email)` and normalizes values.
- For an offer created through HTTP, use `Offer.Create(...)` with the Recruiter ID resolved from authentication. Offers start at `Version = 0`, and `Offer.Update(...)` increments `Version` by 1.
- Dates are `DateTime` (UTC).

If something you need does not exist, stop and report what is missing instead of inventing it.

## 2. Classification

| Use case | Type |
|---|---|
| Create, Update, Delete | Command |
| GetById, GetAll | Query |

Queries never modify state.

## 3. Folder layout and naming

One folder per use case:

```
src/InternHub.Api/Features/
├── Shared/
│   ├── Result.cs
│   ├── ResultHttpMapping.cs
│   └── ApiRoutes.cs                  (the single /api/v1 group)
└── <Aggregate>/
    ├── <Aggregate>FeaturesExtensions.cs   (DI registration for the aggregate)
    ├── <Aggregate>FeatureModule.cs        (Sprint 3+ module for new slices)
    └── <UseCase>/
        ├── <UseCase>Command.cs       (or <UseCase>Query.cs)
        ├── I<UseCase>Handler.cs
        ├── <UseCase>Handler.cs
        ├── <UseCase>Request.cs       (only when the HTTP body needs a contract)
        ├── <UseCase>Response.cs      (only when a body is returned)
        └── Endpoint.cs
```

Names:
- Commands: `CreateStudentCommand`, `UpdateOfferCommand`, `DeleteOfferCommand`
- Queries: `GetStudentByIdQuery`, `GetStudentsQuery`, `GetOffersQuery`
- Handlers: `CreateStudentHandler` with interface `ICreateStudentHandler`
- Namespace = folder path, e.g. `InternHub.Api.Features.Students.CreateStudent`
- Use `Task<Result<T>> HandleAsync` with `CancellationToken` for new I/O handlers. Keep existing synchronous callers compatible until migrated.
- Commands and queries are immutable `sealed record`s; classes are `sealed`.

## 4. Rules

1. No mediator library (no MediatR or similar). Handlers are called directly through their interface.
2. Every handler is behind a small interface and resolved through DI (`AddScoped`).
   - Existing features may keep their `<Aggregate>FeaturesExtensions.cs` registration and explicit endpoint mapping in `Program.cs`.
   - New Sprint 3+ slices must be grouped in a public, parameterless class implementing `IFeatureModule`. Register their handlers in `RegisterServices(IServiceCollection)` and map their endpoints in `MapEndpoints(RouteGroupBuilder)`. Do not edit `Program.cs` for a new module; the shared discovery loop handles both registrations and endpoint mapping.
3. Handlers contain the application behavior: orchestration, repository calls, translation of outcomes to Result.
4. Domain invariants stay in the Domain. Do not duplicate them in the handler. If the Domain signals invalid data by exception, the handler catches only that exception type and returns `Result.Validation`. Never catch in endpoints.
5. Simple commands use async repositories and `IUnitOfWork.SaveChangesAsync` once. Mutate tracked entities with domain methods and use `Add` or `Remove` as needed. Existing atomic services own transaction and retry logic. New or problematic read queries can project directly from `InternHubDbContext` with `AsNoTracking` and no N+1 queries.
6. Bind the request and authenticated principal, delegate authorization to the relevant policy and existing guard, then invoke the handler and map its result. Check ownership server-side against the real resource. Use explicit authorization metadata and `TypedResults` for new endpoint successes. Keep domain rules in the slice or atomic service.
7. Expected outcomes (validation, not found, conflict) are returned as Result, never thrown.
8. Request/Response records are the API contract and are kept unchanged unless the task explicitly changes them. Persistence changes never alter handler interfaces or endpoint contracts.
9. Limit edits to the requested slice. Keep legacy methods until compilation confirms that callers have migrated.
10. Use braces for `if`, lookup tables for fixed outcome mappings, specific catches, and `TimeProvider` for time-dependent behavior. Follow the project analyzers.
11. Do not generate tests, EF configuration or Postman here.

## 5. Result model

Reuse `Result<T>` with `Success`, `Validation`, `NotFound`, `Conflict`, `Unauthorized`, `Forbidden` and `ServiceUnavailable`. A failure carries the `Error` string.

Reuse `ToFailure()` from `Features/Shared/ResultHttpMapping.cs`. It uses a lookup table keyed by `ResultStatus` and rejects `Success` as a failure. Preserve existing HTTP error shapes and use `TypedResults` for new success responses.

| Outcome | Status |
|---|---|
| Create success | 201 Created + `Location: /api/v1/<resource>/{id}` |
| Read success | 200 OK |
| Update / Delete success | 204 No Content |
| Validation | 400 Bad Request |
| Unauthorized | 401, missing or invalid authentication |
| Forbidden | 403, insufficient role or ownership |
| NotFound | 404 Not Found |
| Conflict | 409 Conflict |
| ServiceUnavailable | 503 ProblemDetails |

`Conflict` is produced only where a real conflict exists (stale `Offer.Version`, concurrency conflict, duplicate resource). Never replace 400 or 404 with 409, and add it only for an agreed conflict rule, such as a duplicate email or an FK restriction. `UpdateOfferHandler` returns `Conflict` when the request `Version` differs from the stored one.

## 6. Routes

New Sprint 3+ modules receive the shared `/api/v1` group through `MapEndpoints(RouteGroupBuilder)` and call each slice's `Endpoint.Map(group)` from there. Do not create another route group or map the same endpoint in `Program.cs`.

- All endpoints map on one shared group: `app.MapGroup("/api/v1")` defined in `Features/Shared/ApiRoutes.cs`.
- Slices map relative routes only (`"/students"`, `"/students/{id:guid}"`). Preserve versioned `Location` values.
- Give new endpoints a unique `.WithName(...)` and explicit `.RequireAuthorization(...)` or `.AllowAnonymous()` according to the agreed contract. Check ownership in the backend using the authenticated Identity Bearer principal and existing Student or Recruiter guards, even when the route has a role policy.

| Verb | Route |
|---|---|
| POST | `/api/v1/<resources>` |
| GET | `/api/v1/<resources>/{id}` |
| GET | `/api/v1/<resources>` |
| PUT | `/api/v1/<resources>/{id}` |
| DELETE | `/api/v1/<resources>/{id}` |

## 7. Identifiers

- New entities use `Guid.NewGuid()`. Never `new Guid()`. `Guid.Empty` is never a valid generated id.
- Create requests do not contain an id. The id is generated in the handler (when the Domain constructor takes an id, as `Student` does) or inside the Domain (when it generates its own, as `Offer` does).
- Update/Delete/GetById take the id from the route, never from the body.

## 8. Example mapping pattern for a new endpoint

Select a policy from the actual route contract. Bind the principal and
cancellation token. The success path uses the appropriate `TypedResults`
factory, and the failure path delegates to the existing lookup.

```csharp
return result.Status == ResultStatus.Success
    ? TypedResults.Ok(result.Value)
    : result.ToFailure();
```

For the write pattern, load with `GetByIdAsync` when needed, apply domain
methods, and save through `IUnitOfWork`. For Apply, Decide and Withdraw,
reuse their atomic contracts (§13).

## 9. Self-check before finishing

- [ ] Real names read from the code (domain constructors, repository methods, request/response records).
- [ ] Each use case has its own folder, command/query, handler interface and handler.
- [ ] Handlers registered in DI; no mediator package added.
- [ ] New Sprint 3+ handlers and endpoints are registered and mapped through an `IFeatureModule`; legacy features remain compatible with their existing extension/`Program.cs` wiring.
- [ ] Queries do not call `Add`, `Update` or `Delete`.
- [ ] No exceptions escape handlers for expected outcomes; no try/catch in endpoints.
- [ ] Endpoints contain no business rules and use `ResultHttpMapping`.
- [ ] Routes live on the shared `/api/v1` group; `Location` uses `/api/v1/...`.
- [ ] `ToFailure()` preserves 400/401/403/404/409/503, and new routes have typed successes, names and explicit authorization.
- [ ] IDs come from `Guid.NewGuid()`; no `new Guid()`; create requests carry no id.
- [ ] Repository interfaces and request/response contracts unchanged.
- [ ] Server-side identity and ownership checks cover the agreed contract, and existing atomic services retain their boundaries.
- [ ] `dotnet build` succeeds.

## 10. Report after generating

End with a short report:
1. Files created, changed and deleted.
2. A table `Use case | Type | Handler | Route | Statuses mapped`.
3. Any production problem noticed (file, expected vs. actual) and any assumption made.


## 11. InternshipCandidacy slices

- Folder: `Features/InternshipCandidacies/<UseCase>/`. Namespace = folder path.
- Registration: one public sealed class `<Name>Module : IFeatureModule` with a public parameterless
  constructor. `RegisterServices` does `AddScoped<I...Handler, ...Handler>()`; `MapEndpoints` calls
  `<UseCase>.Endpoint.Map(group)`. Do NOT create `<Aggregate>FeaturesExtensions` and do NOT edit
  `Program.cs`: modules are discovered automatically.
- Routes are relative to the shared group: `POST /candidacies`,
  `GET /students/{studentId:guid}/candidacies`.
- Use `IInternshipCandidacyRepository`, `IStudentRepository`, `IOfferRepository` exactly as they are.
- Time: inject `TimeProvider` and use `timeProvider.GetUtcNow().UtcDateTime`. Never `DateTime.UtcNow`.
- Apply is Student-only. The request keeps the existing positional order `StudentId`, `OfferId`. The client may omit nullable `studentId` or send the authenticated Student ID. The existing Student guard supplies the command ID from the principal. A different ID or role yields 403, and anonymous access yields 401.
- Apply delegates creation to `IAtomicCandidacySubmission`. Missing student or offer yields 404. Closed or expired offer, duplicate active application or five active candidacies yields 409. Success returns 201 and `Location: /api/v1/candidacies/{id}`.
- Student list and summary check ownership through the existing Student guard. The list sorts by `ApplicationDate` descending and then `Id`. Preserve the existing response fields and 404 for a missing student.
- `Features/Shared` already exists: reuse it, never regenerate it.



## 12. InternshipCandidacy status transitions and decision slices

### 12.1 Domain: `Domain/InternshipCandidacies/InternshipCandidacy.cs`

Extend the existing entity; never rewrite it. Keep the existing constructor, properties and
private setters unchanged (P1's handler, P3's EF mapping and existing tests depend on them).
The Domain must not reference `Features.Shared` or `Result<T>`.

The `InternshipCandidacy` constructor must reject any `InternshipCandidacyStatus` value that
is not defined in the enum by using `Enum.IsDefined` and throwing
`ArgumentOutOfRangeException` with `nameof(status)` as the parameter name.

Existing members:
- `public bool IsActive => IsActiveStatus(Status);` (expression-bodied, no setter, so EF does not map it)
- `public static bool IsActiveStatus(InternshipCandidacyStatus status)`: true only for
  `Submitted`, `Shortlisted`, `Accepted`, `Waitlisted`. This is the single definition of "active".
- Transition methods that return `bool`: `true` if the status changed, `false` if the transition
  is not allowed (status stays unchanged). They never throw for a forbidden transition.

| Method | Allowed from | Result |
|---|---|---|
| `Shortlist()` | `Submitted` | `Shortlisted` |
| `Accept(bool hasAvailableSlot)` | `Submitted`, `Shortlisted` | `Accepted` if `hasAvailableSlot`, otherwise `Waitlisted` |
| `Reject()` | `Submitted`, `Shortlisted` | `Rejected` |
| `Withdraw()` | `Submitted`, `Shortlisted` | `Withdrawn` |

If a private helper is used for the Submitted/Shortlisted check shared by Accept, Reject
and Withdraw, name it `IsOpenForTransition()` (Withdraw is not a decision, so names like
`CanBeDecided` are misleading).

`Accepted`, `Rejected`, `Waitlisted`, `Withdrawn` are final in Sprint 3 (no waitlist promotion).
The Domain decides Accepted vs Waitlisted; it receives only whether a slot is available.
Do not add new persisted properties (e.g. `DecidedAt`); EF configuration is owned by Person 3.

Example of expected output:

```csharp
public bool IsActive => IsActiveStatus(Status);

public static bool IsActiveStatus(InternshipCandidacyStatus status) =>
    status is InternshipCandidacyStatus.Submitted
        or InternshipCandidacyStatus.Shortlisted
        or InternshipCandidacyStatus.Accepted
        or InternshipCandidacyStatus.Waitlisted;

public bool Shortlist()
{
    if (Status != InternshipCandidacyStatus.Submitted)
    {
        return false;
    }

    Status = InternshipCandidacyStatus.Shortlisted;
    return true;
}
```

### 12.2 Slice `DecideInternshipCandidacy` (Command)

- Route `POST /candidacies/{id:guid}/decision`. Use the route ID and the request's string `Action`. Pass the authenticated principal through the command.
- Resolve a valid Recruiter through the existing guard. Check offer ownership before invoking `IAtomicCandidacyDecision`.
- Accept only matching action names `Shortlist`, `Accept` or `Reject`, case-insensitively. Numeric strings, comma lists and invalid names yield 400.
- Preserve the existing 200 response and typed failure mappings. Closed offers retain their existing decision behavior. Decisions are human requests.

### 12.3 Slice `GetOfferCandidacies` (Query)

- Route `GET /offers/{offerId:guid}/candidacies`. In Sprint 7, verify Recruiter ownership before returning rows.
- Project `id,studentId,studentFullName,applicationDate,status` with a read-only query that joins the needed data. Preserve 404 for a missing offer and 200 with an empty array when there are no rows.
- Sort `ApplicationDate` descending and then `Id`. Apply the agreed optional status filter and pagination before materializing the page. Count the filtered result before pagination.

### 12.4 Registration

One module: `Features/InternshipCandidacies/CandidacyDecisionModule.cs`, public sealed, parameterless,
implementing `IFeatureModule`; registers both handlers with `AddScoped` and maps both endpoints.
Do not edit `Program.cs`, `CandidacyApplicationModule` or other people's slices.

## 13. Atomic persistence contracts (Sprint 4)

Reuse `IAtomicCandidacySubmission`, `IAtomicCandidacyDecision` and
`IAtomicCandidacyWithdrawal` for Apply, Decide and Withdraw. Their implementations
own the transaction, concurrency checks and retry policy. Keep authorization
and outcome mapping in the slice.

### 13.1 When to use

A use case whose business rule depends on several rows that concurrent requests can change
(for example: one active candidacy per student and offer, at most five active candidacies,
accepted candidacies not exceeding the offer's slots) must not check and write through
separate repository calls. The handler delegates the whole decision to an **atomic
persistence contract**. Only create a new contract for a requested operation without an existing one. The
efcore-sqlite-repositories skill covers its implementation and DI registration.

Existing reference: `Features/InternshipCandidacies/AtomicSubmission/` (Apply).

### 13.2 What this skill generates

- **Contract folder** `Features/<Aggregate>/Atomic<Operation>/`, namespace = folder path:
    - `IAtomic<Subject><Operation>.cs`: one async method that receives ids (never entities)
      and a `CancellationToken cancellationToken = default`, and returns a typed result.
    - `Atomic<Subject><Operation>Result.cs`: an enum with one success status and one status per
      expected failure, plus a sealed class with a private constructor, get-only `Status` and
      payload, `Success(...)` (null-guarded) and `Failure(status)` (rejects undefined values and
      the success value). Same shape as `AtomicCandidacySubmissionResult`.
- **Domain method** on the shared aggregate when the rule depends on its state (§13.4).
- **Handler**: `HandleAsync(command, cancellationToken)` uses the atomic contract for the operation. Verify authorization and inputs before calling it, then map every status to exactly one `Result` category
  (§5) through a `private static readonly IReadOnlyDictionary<TStatus, Func<..., Result<T>>>`
  lookup table (one entry per status). Do not use `switch` statements or `switch`
  expressions for this mapping, and do not add a fallback arm: a missing key is a programming
  error and surfaces as `KeyNotFoundException`. Small fixed text mappings (e.g. action verbs)
  use the same lookup-table pattern. Keep transactional counting and retry inside the service. Repository reads for authorization do not replace the transaction's checks.
- **Endpoint**: async lambda that binds `CancellationToken` and keeps the existing route,
  request, response and HTTP mapping.
- **Module**: registers the handler only. The contract implementation is registered in
  `PersistenceExtensions` by the efcore skill, never in a feature module.

Build with the actual registrations and existing implementations before completing the slice.

### 13.3 Example of expected output (lookup table only)

```csharp
private static readonly IReadOnlyDictionary<AtomicCandidacyDecisionStatus,
    Func<Guid, CandidacyDecision, AtomicCandidacyDecisionResult, Result<DecideInternshipCandidacyResponse>>> Outcomes =
    new Dictionary<AtomicCandidacyDecisionStatus,
        Func<Guid, CandidacyDecision, AtomicCandidacyDecisionResult, Result<DecideInternshipCandidacyResponse>>>
    {
        [AtomicCandidacyDecisionStatus.CandidacyNotFound] = (id, _, _) =>
            Result<DecideInternshipCandidacyResponse>.NotFound($"Candidacy {id} not found."),
        // ... one entry per status ...
    };

return Outcomes[outcome.Status](command.CandidacyId, decision, outcome);
```

### 13.4 `Offer.Version` rule

`Offer.Version` is the optimistic-concurrency token of the offer. Any Domain operation that
changes offer-level state used by concurrent decisions increments `Version` and nothing else
about it is set by hand. Existing: `Update(...)`, `Close()`. Extend `Offer`; never rewrite it,
and never add persisted properties for this purpose.

### 13.5 Sprint 4 instance: `DecideInternshipCandidacy`

The existing atomic decision service enforces US5 AC3, BR-09 and BR-10. §12.2 covers the authorization and action parsing that precede it.

| Item | Value |
|---|---|
| Contract | `Features/InternshipCandidacies/AtomicDecision/IAtomicCandidacyDecision.cs`: `DecideAsync(Guid candidacyId, CandidacyDecision decision, CancellationToken cancellationToken = default)` |
| Result | `AtomicCandidacyDecisionResult`, statuses `Decided`, `CandidacyNotFound`, `OfferNotFound`, `InvalidTransition`, `ConcurrencyConflict`; payload `InternshipCandidacy? Candidacy` |
| Domain | `Offer.RegisterAcceptedSlot()`: increments `Version` by 1; no checks of `IsClosed` or `Deadline` (BR-11) |
| Handler | `DecideInternshipCandidacyHandler` uses the atomic contract, the Recruiter guard and the reads needed to check ownership (§12.2) |

| Status | Result | Message |
|---|---|---|
| `Decided` | `Success` (200) | — |
| `CandidacyNotFound` | `NotFound` (404) | `Candidacy {id} not found.` |
| `OfferNotFound` | `NotFound` (404) | `Offer of candidacy {id} not found.` |
| `InvalidTransition` | `Conflict` (409) | `Candidacy {id} cannot be {verb} from its current status.` (`shortlisted` / `accepted` / `rejected`) |
| `ConcurrencyConflict` | `Conflict` (409) | `Candidacy {id} could not be decided because the offer was modified concurrently. Retry the request.` |

Unchanged: route, `DecideInternshipCandidacyRequest`, `DecideInternshipCandidacyCommand`,
`DecideInternshipCandidacyResponse`, `CandidacyDecision`. Do not modify `InternshipCandidacy.cs`,
`GetOfferCandidacies`, `CandidacyApplicationModule`, `AtomicSubmission/*`, repositories or
`Program.cs`.

### 13.6 Self-check

- [ ] Contract and result follow the shape of §13.2 and mirror `AtomicSubmission`.
- [ ] The handler checks authorization and delegates transactional decisions to the atomic contract. Every status is mapped exactly once.
- [ ] Invalid input is rejected before the contract is called.
- [ ] Domain changes only add a method that increments `Version`.
- [ ] Routes, requests, commands and responses are unchanged.
- [ ] The contract implementation is not registered in a feature module.
- [ ] `dotnet build` succeeds.