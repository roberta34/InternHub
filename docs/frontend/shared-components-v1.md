# InternHub Frontend Component Manifest

**Manifest version:** 1.0  
**Frontend baseline:** FE.1–FE.5, Blazor WebAssembly on .NET 11  
**Status:** Foundation API inventory; feature owners should verify against source before integration.

All component paths below are repository-relative. Unless stated otherwise, optional callbacks are invoked only when supplied, and components do not issue API requests.

## Shared component API

### Shell and presentation

| Component and source | Public parameters and defaults | Fragments and callbacks | Usage constraints |
|---|---|---|---|
| `AppButton` — `src/InternHub.Web/Shared/Components/AppButton.razor` | `Variant: ButtonVariant = Primary`; `Size: ButtonSize = Medium`; `Type: string = "button"`; `Disabled: bool = false`; `IsLoading: bool = false`; `LoadingText: string = "Working..."`; `AdditionalAttributes: IReadOnlyDictionary<string, object>? = null` | `ChildContent: RenderFragment?`; `OnClick: EventCallback<MouseEventArgs>` | Variants are Primary, Secondary, Ghost, Danger. Disabled/loading buttons do not invoke the callback. |
| `AppAlert` — `src/InternHub.Web/Shared/Components/AppAlert.razor` | `Title: string? = null`; `Variant: AlertVariant = Info`; `Dismissible: bool = false`; `DismissLabel: string = "Dismiss message"`; `Role: string? = null`; `AdditionalAttributes: IReadOnlyDictionary<string, object>? = null` | `ChildContent: RenderFragment?`; `OnDismiss: EventCallback` | Error defaults to assertive alert; other variants announce as polite status. Variants: Info, Success, Warning, Error. |
| `PageHeader` — `src/InternHub.Web/Shared/Components/PageHeader.razor` | `Title: string = ""` (EditorRequired); `Eyebrow: string? = null`; `Description: string? = null`; `AdditionalAttributes: IReadOnlyDictionary<string, object>? = null` | `Actions: RenderFragment?` | Provides the page's primary `h1`. |
| `StatusBadge` — `src/InternHub.Web/Shared/Components/StatusBadge.razor` | `Text: string? = null`; `Variant: StatusBadgeVariant = Neutral`; `AdditionalAttributes: IReadOnlyDictionary<string, object>? = null` | `ChildContent: RenderFragment?` | Includes readable status text; never communicate state by color alone. Variants: Neutral, Success, Warning, Error, Info, Support. |
| `EmptyState` — `src/InternHub.Web/Shared/Components/EmptyState.razor` | `Title: string = ""` (EditorRequired); `Description: string? = null`; `Id: string? = null`; `AdditionalAttributes: IReadOnlyDictionary<string, object>? = null` | `Icon: RenderFragment?`; `Actions: RenderFragment?` | Use only for a real empty result, not an API failure. |
| `LoadingIndicator` — `src/InternHub.Web/Shared/Components/LoadingIndicator.razor` | `Label: string = "Loading..."`; `IsInline: bool = false`; `VisuallyHiddenLabel: bool = false`; `AdditionalAttributes: IReadOnlyDictionary<string, object>? = null` | — | Accessible status indicator. |
| `LoadingSkeleton` — `src/InternHub.Web/Shared/Components/LoadingSkeleton.razor` | `Lines: int = 3` (clamped 1–12); `ShowHeading: bool = false`; `Label: string = "Loading content..."`; `AdditionalAttributes: IReadOnlyDictionary<string, object>? = null` | — | Skeleton placeholders respect reduced motion. |
| `AppCard` — `src/InternHub.Web/Shared/Components/AppCard.razor` | `Title: string? = null`; `Subtitle: string? = null`; `IsCompact: bool = false`; `AdditionalAttributes: IReadOnlyDictionary<string, object>? = null` | `HeaderContent: RenderFragment?`; `ChildContent: RenderFragment?`; `FooterContent: RenderFragment?` | Optional. Avoid card-wrapping every page section. |
| `TextLink` — `src/InternHub.Web/Shared/Components/TextLink.razor` | `Href: string = ""` (EditorRequired); `AccessibleLabel: string? = null`; `Disabled: bool = false`; `Target: string? = null`; `Rel: string? = null`; `AdditionalAttributes: IReadOnlyDictionary<string, object>? = null` | `ChildContent: RenderFragment?` | Disabled links render without a navigable `href`. |
| `FormField` — `src/InternHub.Web/Shared/Components/FormField.razor` | `Label: string = "Field"`; `Id: string? = null`; `Required: bool = false`; `HelpText: string? = null`; `Error: string? = null`; `AdditionalAttributes: IReadOnlyDictionary<string, object>? = null` | `Input: RenderFragment<FormFieldInputContext>?` | The input template uses `FormFieldInputContext` (`InputId`, `DescribedBy`, `IsRequired`, `IsInvalid`) to associate label/help/error accessibly. |
| `SkillChip` — `src/InternHub.Web/Shared/Components/SkillChip.razor` | `Label: string = "Skill"`; `AdditionalAttributes: IReadOnlyDictionary<string, object>? = null` | — | Neutral skill label; caller supplies the real skill. |
| `CompanyMark` — `src/InternHub.Web/Shared/Components/CompanyMark.razor` | `CompanyName: string = ""` (EditorRequired); `AdditionalAttributes: IReadOnlyDictionary<string, object>? = null` | — | Derives initials from a real company name; does not display an invented logo. |

### Data and interaction

| Component and source | Public parameters and defaults | Fragments and callbacks | Usage constraints |
|---|---|---|---|
| `DataTable<TItem>` — `src/InternHub.Web/Shared/Components/DataTable.razor` | `Items: IReadOnlyList<TItem> = Array.Empty<TItem>()`; `ActionsLabel: string = "Actions"`; `Loading: bool = false`; `LoadingMessage: string = "Loading..."`; `EmptyMessage: string = "No results found."`; `TableLabel: string = "Results"` | `HeaderTemplate: RenderFragment?`; `RowTemplate: RenderFragment<TItem>?`; `ActionsTemplate: RenderFragment<TItem>?`; `EmptyTemplate: RenderFragment?`; `LoadingTemplate: RenderFragment?` | Caller owns fetching, rows, errors, and business logic. Responsive overflow preserves all table columns. |
| `FilterBar` — `src/InternHub.Web/Shared/Components/FilterBar.razor` | `AriaLabel: string = "Filters"`; `ClearLabel: string = "Clear filters"` | `ChildContent: RenderFragment?`; `OnClear: EventCallback` | Feature supplies controls and resets their state in `OnClear`. |
| `Tabs` — `src/InternHub.Web/Shared/Components/Tabs.razor` | `Items: IReadOnlyList<TabDefinition> = Array.Empty<TabDefinition>()` (EditorRequired); `SelectedValue: string = ""`; `AriaLabel: string = "Sections"` | `SelectedValueChanged: EventCallback<string>` | `TabDefinition` (`src/InternHub.Web/Shared/Components/TabDefinition.cs`) is `TabDefinition(string Label, string Value, int? Count = null)`. Supply real counts only. Arrow keys, Home, and End navigate and move focus. |
| `Pager` — `src/InternHub.Web/Shared/Components/Pager.razor` | `Page: int = 1`; `PageSize: int = 20`; `TotalCount: int = 0`; `AriaLabel: string = "Pagination"`; `PageSizeLabel: string = "Rows per page"`; `PageLabel: string = "Current page"` | `PageChanged: EventCallback<int>`; `PageSizeChanged: EventCallback<int>` | `Page >= 1`, `TotalCount >= 0`, and `PageSize` must be 5, 10, 20, or 50. Caller supplies actual `TotalCount`; changing size requests page 1. |
| `ConfirmDialog` — `src/InternHub.Web/Shared/Components/ConfirmDialog.razor` | `IsOpen: bool = false`; `Title: string = ""` (EditorRequired); `ConfirmLabel: string = "Confirm"`; `CancelLabel: string = "Cancel"`; `PendingLabel: string = "Working..."` | `ChildContent: RenderFragment?`; `OnConfirm: EventCallback`; `OnCancel: EventCallback`; `IsOpenChanged: EventCallback<bool>` | Confirmation runs asynchronously; pending disables both actions. Escape/overlay cancels. Focus trap and restoration use `wwwroot/js/confirm-dialog.js`. Caller owns destructive business behavior. |
| `Toast` — `src/InternHub.Web/Shared/Components/Toast.razor` | `Message: string = ""` (EditorRequired); `Variant: AlertVariant = Info`; `DismissLabel: string = "Dismiss notification"` | `OnDismiss: EventCallback` | Error uses assertive announcement; other variants are polite. |
| `ToastHost` — `src/InternHub.Web/Shared/Components/ToastHost.razor` | No public parameters | — | Mounted once by `Shell/Layout/AppShell.razor`; subscribes to scoped `ToastService`. |
| `AnalysisProgress` — `src/InternHub.Web/Shared/Components/AnalysisProgress.razor` | `Message: string = ""` (EditorRequired); `CancelLabel: string = "Cancel"` | `OnCancel: EventCallback` | Caller supplies actual status and cancellation; no fabricated percentage or server stage. |
| `SeatProgress` — `src/InternHub.Web/Shared/Components/SeatProgress.razor` | `Accepted: int = 0` (EditorRequired); `MaxSeats: int = 0` (EditorRequired); `Remaining: int = 0` (EditorRequired); `FewSeatsThreshold: int = 0` (EditorRequired) | — | Values and threshold must come from the recruiter feature. Renders only for an authenticated Recruiter, not Student or Admin. Counts must be non-negative and threshold positive. |
| `SupportSessionBanner` — `src/InternHub.Web/Shared/Components/SupportSessionBanner.razor` | `StudentName: string? = null`; `ExpiryText: string? = null`; `Status: SupportSessionStatus = Inactive`; `EndLabel: string = "End support session"` | `OnEnd: EventCallback` | Presentation only. `SupportSessionStatus` is Active/Reconnecting/Inactive. Daria owns actual identity, expiry, timer, API, and lifecycle. |

### Toast service

`src/InternHub.Web/Shared/Components/ToastService.cs` is registered scoped by `ShellFrontendFeature`. Its methods `long Success(string message)`, `long Info(string message)`, `long Warning(string message)`, and `long Error(string message)` publish caller-supplied messages and return IDs. `void Dismiss(long id)` removes a message. `Messages` is an `IReadOnlyList<ToastMessage>` and `Changed` notifies the host. There are no automatic or fake notifications.

## Markup examples

Render a typed table and real API pagination metadata supplied by the owning feature:

```razor
<DataTable TItem="OfferRow"
           Items="@_offers"
           TableLabel="My internship offers"
           HeaderTemplate="OfferHeaders"
           RowTemplate="OfferCells" />

<Pager Page="@_pagination.Page"
       PageSize="@_pagination.PageSize"
       TotalCount="@_pagination.TotalCount"
       PageChanged="LoadPageAsync"
       PageSizeChanged="ChangePageSizeAsync" />
```

Use feature-owned filters and a real asynchronous confirmation callback:

```razor
<FilterBar AriaLabel="Offer filters" OnClear="ClearFilters">
    <label>
        Company
        <input @bind="_companyFilter" />
    </label>
</FilterBar>

<ConfirmDialog IsOpen="@_confirmClose"
               Title="Close this offer?"
               OnConfirm="CloseOfferAsync"
               OnCancel="CancelClose"
               IsOpenChanged="SetConfirmClose">
    Applicants will no longer be able to apply.
</ConfirmDialog>
```

## bUnit example

Use component behavior, callbacks, and accessible output in tests:

```csharp
using Bunit;
using FluentAssertions;
using InternHub.Web.Shared.Components;

using var context = new BunitContext();
var requestedPages = new List<int>();

var component = context.Render<Pager>(parameters => parameters
    .Add(parameter => parameter.Page, 1)
    .Add(parameter => parameter.PageSize, 5)
    .Add(parameter => parameter.TotalCount, 12)
    .Add(parameter => parameter.PageChanged, page => requestedPages.Add(page)));

component.Find(".pager__summary").TextContent.Should().Be("Showing 1–5 of 12");
component.Find("[aria-label='Previous page']").HasAttribute("disabled").Should().BeTrue();
component.Find("[aria-label='Next page']").Click();
requestedPages.Should().ContainSingle().Which.Should().Be(2);
```

## Routes and role navigation

Route constants live in `src/InternHub.Web/Shell/Navigation/AppRoutes.cs`; role-owned navigation is centralized in `NavigationDefinitions.cs`. `/` is public home; `/sign-in` and `/register` are public authentication pages. After login the role landing is Student `/offers`, Recruiter `/recruiter/postings`, Admin `/insights`.

| Role | Navigation routes |
|---|---|
| Student | `/internships`, `/applications`, `/cv-feedback`, `/evaluation-history`, `/profile` |
| Recruiter | `/recruiter/internships`, `/recruiter/applications`, `/recruiter/skill-gap-insights`, `/recruiter/notifications` |
| Admin | `/admin/skill-gap-insights`, `/admin/support-sessions`, `/admin/students` |
| Admin during restricted support | `/admin/support/profile`, `/admin/support/applications` |

The landing routes above are in `AppRoutes`/`NavigationDefinitions` too. Do not repeat their string values in new route guards; use the constants.

## Authentication and API services

| Contract/service | Source | Responsibility |
|---|---|---|
| `IAuthApi`, `AuthApi`, `FakeAuthApi` | `Shell/Authentication/IAuthApi.cs`, `AuthApi.cs`, `FakeAuthApi.cs` | Login, student registration, and current-user HTTP contract. Fake is only selected by Development/test mock configuration. |
| `IAuthSessionService`, `AuthSessionService` | `Shell/Authentication/IAuthSessionService.cs`, `AuthSessionService.cs` | Login, registration, logout, token/session handling, restore via `/auth/me`. |
| `ICurrentUserContext`, `AuthenticatedCurrentUserContext` | `Shell/Authentication/ICurrentUserContext.cs`, `CurrentUserState.cs` | Single current-user context and role state. |
| `CurrentUserAuthenticationStateProvider` | `Shell/Authentication/CurrentUserAuthenticationStateProvider.cs` | Sole Blazor auth-state provider, notified from the current-user context. |
| `ITokenStore`, `SessionStorageTokenStore` | `Shell/Authentication/ITokenStore.cs`, `SessionStorageTokenStore.cs` | Stores only opaque access-token metadata in session storage. |
| `AuthorizationMessageHandler` | `Shell/Authentication/AuthorizationMessageHandler.cs` | Attaches Bearer to same-origin requests beneath the configured API base path except login, student registration, and paths ending in configured static-asset extensions; strips an existing Bearer header from other requests. Clears the matching token and current user on protected 401; preserves the session on 403. |
| `ApiClientOptions`, `ApiClientConfiguration` | `Shell/Api/ApiClientOptions.cs`, `ApiClientConfiguration.cs` | Same-origin base URL and Development/test-only mock guard. |
| `HttpResponseReader`, `ApiResult<T>` | `Shell/Api/HttpResponseReader.cs`, `ApiResult.cs` | Typed HTTP results, safe error parsing, cancellation, and list/pagination parsing. Paged lists require actual `X-Total-Count`. |

## Feature registration pattern

`IFrontendFeature` (`Features/IFrontendFeature.cs`) owns `RegisterServices(IServiceCollection)`. `FrontendFeatureRegistry.Create(includeDevelopmentRoutes, apiClientOptions)` composes `ShellFrontendFeature`, `ApiFrontendFeature`, and `AuthFrontendFeature`; `FrontendFeatureRegistrationExtensions` applies them to DI. Add feature registration explicitly through this registry and avoid registering a second current-user store or authentication provider. A new feature API contract, real client, optional fake, and registration belong to the owning feature. The current real/fake example is `IAuthApi` + `AuthApi` + `FakeAuthApi`; there is no generic `IFeatureApi` implementation in the current frontend.

`Api:UseMocks=true` is rejected unless `Program.cs` passes Development as `allowMocks`; Production configuration cannot turn on fake Auth. The default `Api:BaseUrl` is same-origin `/api/v1/`.

## Shell extension points and Daria

`Shell/Extensions/IShellExtensionSlots.cs` exposes `RecruiterNotifications` and `SupportSessionBanner` as `RenderFragment?`. The header owns the recruiter notification slot. `AppShell` renders the support banner slot only for an authenticated Admin when `ISupportNavigationState` is restricted and a slot contribution exists. Keep these existing shell contracts; Daria owns actual support-session state, timers, API, identity, expiration, and lifecycle. `SupportSessionBanner` only renders values and sends `OnEnd` to its owner. `ToastService` is a scoped notification extension point; features publish real messages and the single `ToastHost` displays/dismisses them.

## Development-only catalog and placeholders

`/_design` is implemented by `Pages/DesignCatalog.razor`, uses local synthetic presentation values, and is only enabled when the Development-only `IDevelopmentRouteCatalog` service is registered. Production has no such registration and receives a 404 presentation instead of the catalog. Use this catalog for component appearance/interaction only; do not add live API calls, user data, passwords, CVs, or fake production identities.

In Sprint 0, the role routes in `AppRoutes` and `NavigationDefinitions` without their own feature page resolve to the single development placeholder (`Shell/Navigation/DevelopmentRoutePlaceholder.razor`) only in Development; Production returns 404. Planned Sprint 7 ownership is:

- Student routes: Student-facing offer discovery/detail, applications, profile, CV feedback, and evaluation history. The integration contract assigns offer work to Roberta, student profile to Carina, candidacy/history to Daria, and shared auth/AI contract coordination to Ariana.
- Recruiter routes: posting/offer management belongs to Roberta; application review/decisions and recruiter AI review follow the Sprint 7 contract ownership (Ariana for decision/AI-review contracts, with feature-owner coordination); notifications/history coordination belongs to Daria; insights are owned by Ariana.
- Admin routes: student administration belongs to Carina; support session/profile/application routes belong to Daria; cross-role skill-gap insights belong to Ariana.

Confirm ownership with the team before implementation; this list assigns feature responsibility, not permission to change backend contracts or claim a page is already implemented.

## Ownership and shared changes

Feature owners own their route, local state, API calls, validation, and feature-specific markup. Shared UI owns only reusable presentation and interaction contracts. Do not add one-off business behavior to `Shared/Components` or alter auth/session state from a component. Request a shared change by naming the caller/use case, intended API/accessibility behavior, and tests that demonstrate reuse; coordinate API/route changes with the owning feature before changing a shared contract.
