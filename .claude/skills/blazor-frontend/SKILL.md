---
name: blazor-frontend
description: Builds and maintains InternHub's Blazor WebAssembly frontend using its feature registry, API/authentication services, shared components, Academic design tokens, and bUnit conventions.
---

# InternHub Blazor Frontend

Use this guide for frontend implementation and review. Inspect the existing feature, API contract, shared component APIs, and tests before adding abstractions. Keep changes in the Web and Web.Tests projects unless the task explicitly authorizes another boundary.

## Architecture and vertical slices

- Put a use case under `src/InternHub.Web/Features/<area>/<use-case>/`.
- Keep markup, behavior, and isolated styles together where useful: `.razor`, `.razor.cs`, and `.razor.css`. Prefer small components and feature-owned view models; do not move business rules into shared presentation components.
- A feature owns its route component and its API interface. The route component composes shared shell/components and delegates request, validation, and navigation behavior to the feature.
- Register a feature through `IFrontendFeature.RegisterServices(IServiceCollection)` and the explicit `FrontendFeatureRegistry`. `Program.cs` resolves runtime configuration and passes it to the registry; do not duplicate service registration or add competing authentication providers.
- Register real and fake implementations in the same feature registration branch. Keep the fake reachable only in Development/test configuration.

## API clients and results

- Define a feature API contract (`I<Area>Api`) and real client beside the feature. The existing auth equivalent is `IAuthApi` + `AuthApi` + `FakeAuthApi`; the repository does not currently have one universal `IFeatureApi`. Use `HttpResponseReader` rather than duplicating JSON, error, cancellation, and response-status parsing.
- Add a fake implementation only for local presentation/testing, with clearly synthetic data. Never make fake business data available in Production.
- Return `ApiResult<T>` for typed success/failure. Preserve `ApiErrorType` and safe server messages; handle cancellation as cancellation instead of reporting it as a successful response.
- Use `HttpResponseReader.SendPagedListAsync<T>(request, page, pageSize, cancellationToken)` for paginated JSON arrays. It requires a valid `X-Total-Count` response header and returns `PagedList<T>` with `PaginationMetadata`. Do not invent totals or fetch data inside `Pager`.
- Use `SendUnpaginatedListAsync<T>` for unpaged arrays. Create endpoints and DTOs only when the backend contract exists; never invent API routes.
- The client defaults to same-origin `/api/v1/`. `Api:BaseUrl` must remain a same-origin relative path. `Api:UseMocks=true` is accepted only when the host explicitly allows mocks (Development or tests).

## Authentication and authorization

- `AuthFrontendFeature` registers `IAuthApi`, `AuthApi`/`FakeAuthApi`, `IAuthSessionService`, and the authenticated `ICurrentUserContext`; the shell registers the sole `CurrentUserAuthenticationStateProvider`.
- Use `IAuthSessionService` for login, registration, logout, and restore. Registration does not authenticate. Startup restore revalidates the saved session with `/auth/me`.
- Identity access tokens are opaque strings. Send them as Bearer tokens through the existing authorization handler; never parse them as JWTs. Persist only access-token/session metadata in session storage. Never persist passwords, refresh tokens, or CV content.
- Use the current role and `AuthorizeRouteView`/route guards for access. Do not add a role selector, fake production identity, second user store, or another authentication provider.
- Map expected HTTP outcomes explicitly: 400 validation, 401 authentication required/invalid, 403 authenticated but forbidden (preserve the session), 404 missing resource, 409 conflict, and 503 service unavailable. Unexpected status, network, invalid response, and contract errors are not success states.

## UI state, forms, and async work

- Model loading, populated, empty, and error states independently. Preserve entered values on recoverable validation/conflict/network errors where the feature contract allows.
- Use `EditForm`/validation or the existing `FormField` associations. Provide visible labels, required/invalid state, and associated help/error text.
- Pass cancellation tokens to API calls when the owning component's lifetime or user action can cancel the request. Ignore stale responses by associating results with the request/filter/page that produced them; do not allow an older response to overwrite newer state.
- Do not display fabricated AI percentages/stages, seat counts, support-session identities/timers, or notification messages. Use `AnalysisProgress`, `SeatProgress`, `SupportSessionBanner`, and `ToastService` only with caller-owned data and actions.

## Design and accessibility

- Reuse `wwwroot/css/tokens.css`: `--color-*`, `--font-*`, `--space-*`, `--radius-*`, and `--focus-ring`. Do not introduce hardcoded palette values or external fonts/images.
- Keep isolated component styles in `.razor.css`; ensure light/dark use through tokens and responsive layouts at the established 1180/900/600px breakpoints when relevant.
- Use semantic headings, native controls, accessible labels, visible keyboard focus, correct ARIA state/roles, and keyboard behavior. Respect `prefers-reduced-motion`.
- Preserve information on narrow screens; use horizontal table scrolling instead of hiding columns.
- Prefer existing shared components. Request a shared-component change when behavior is genuinely cross-feature; do not create a feature-specific fork of a shared control.

## Tests and repository rules

- Add focused bUnit tests in `tests/InternHub.Web.Tests/` for component rendering, callbacks, accessible state, role behavior, loading/error/empty states, and route/DI integration.
- Use xUnit and FluentAssertions with `Given_When_Then` names; arrange, act, and assert clearly. Use synthetic values and hand-written test doubles. Do not weaken existing assertions to make a change pass.
- Do not suppress analyzers or warnings. Do not modify API code, `InternHub.slnx`, CI, CORS, or hosting as part of a frontend slice unless separately requested.
- Do not commit credentials, secrets, generated `bin/`/`obj/`, or IDE/session configuration.

## Run and test the Web frontend

From the repository root:

```powershell
dotnet run --project src\InternHub.Web\InternHub.Web.csproj
dotnet build src\InternHub.Web\InternHub.Web.csproj --configuration Release
dotnet build tests\InternHub.Web.Tests\InternHub.Web.Tests.csproj --configuration Release
dotnet test tests\InternHub.Web.Tests\InternHub.Web.Tests.csproj --configuration Release
dotnet format src\InternHub.Web\InternHub.Web.csproj --verify-no-changes
dotnet format tests\InternHub.Web.Tests\InternHub.Web.Tests.csproj --verify-no-changes
dotnet publish src\InternHub.Web\InternHub.Web.csproj --configuration Release
```

The launch profile sets `ASPNETCORE_ENVIRONMENT=Development`. To exercise the authentication fake locally in PowerShell, opt in only for that process:

```powershell
$env:Api__UseMocks = "true"
dotnet run --project src\InternHub.Web\InternHub.Web.csproj
Remove-Item Env:Api__UseMocks
```

The fake Auth API does not fake unrelated feature APIs. Never use this setting for a Production host.

## Adding a frontend feature

1. Confirm the role, route, HTTP contract, error behavior, and owning team with the feature owner. Reuse an existing `AppRoutes` constant and navigation definition where one exists; request coordinated changes rather than duplicating route strings.
2. Add the vertical slice under `Features/<area>/<use-case>/`; define a typed `I<Area>Api`, real client using `HttpResponseReader`, and tests before wiring a feature page.
3. Implement `IFrontendFeature` for the area's DI registrations. Register it explicitly through `FrontendFeatureRegistry`; do not register duplicate auth state providers. Development-only fake registrations must use the existing Development guard.
4. Build the route with shared components and explicit loading/data/empty/error states. Protect it using existing role authorization; keep API/domain decisions in the backend.
5. Add bUnit coverage and run the relevant Web build/tests, format verification, and Release publish.

Never persist CVs or passwords in the frontend, never invent a server endpoint or response count, and never rely on a frontend role check as backend authorization.
