# Mobile web frontend — SDD 0046

- Feature: `mobile-web-frontend`
- Status: Design decisions approved in the implementation plan.
- PRD: [Mobile web frontend](../prd/0035-mobile-web-frontend.md).
- PRD source revision: `58f01fbeaaad1f478dc0988578e2ebcfa3a11659`.
- Codebase inspected at: `31b9bc7beecceed80fe14afaac8ce8ebb5b6f8e8`.
- Related SDDs: [Account access](0002-account-access.md), [API infrastructure](0010-api-infrastructure.md), [HTTP response caching](0023-http-response-caching.md), [Deployment](0026-nixos-deployment.md), and [Numeric identifiers](0038-numeric-entity-identifiers.md).

## Context and constraints

The approved round7 handoff supplies the screen inventory, visual tokens, fonts, assets, and journeys. Current API routes and authorization policies govern production behavior. The prototype transport and its demo identity tools are outside the production bundle.

## Decisions and alternatives

| Decision | Rationale and trade-offs | Source |
|---|---|---|
| Vue 3, TypeScript, Vite, Vue Router history mode | Feature views use typed composables, with deep links and basic browser navigation. | Task request and approved implementation plan. |
| Same-origin deployment | ASP.NET Core serves static files and API responses from one origin. | Task 317. |
| Network-only private content | The service worker only caches the static fallback page. | Approved implementation plan. |
| Memory-only bearer credentials | Reload, reopen, and new tabs require sign-in. A shared persistent session is outside scope. | Approved implementation plan. |

## Components and data

`src/Unrolld.Web` contains Vue views, routing, interaction helpers, and an API client. The client preserves JSON integer identifiers and the distinction between calendar dates and instants. API reads are scoped to the current identity. Protected files use authorized fetches and scoped object URLs. A replacement invalidates the previous bytes even when the file ID is unchanged.

## Contracts and access control

Relative `/api` requests do not require CORS. The server determines permissions. The client uses issued roles to present actions and uses server errors for final results. Account-wide logout is a bodyless authorized request. Credential rotation has one in-flight operation per identity. Transport errors on writes require reconciliation before retry.

## Navigation, invitations, and language

Use the feed as the signed-in landing route and logo target. Keep the return path for saved links.
Use one staff navigation entry and shared tabs. Keep the existing staff route guards.
Load the user's profile image through the protected file component. The name and image link to the account.

Use the existing notification and invitation routes. A received notification includes an optional pending invitation for the same recipient and campaign.
Use the existing invitation projection and its sender visibility rules. Do not include a card after a response or removal.
Show pending invitations without a message on the current page in a separate paged block on the same screen.
Reuse the invitation response command. Reload both lists after a response. Redirect the old UI route to Notifications.

Use Vue I18n with a separate message module for each language. Keep dates and app text in the selected language.
Save only the language code in browser storage. Use Ukrainian for an absent or unsupported preference.
Do not translate user data or change the service error contract.

## Migration and rollout

The API build uses the same Vite output for `dotnet run` and `dotnet publish`. It copies the static files to `wwwroot` in the API output. Docker and Nix supply prebuilt static files. API and development Swagger paths stay outside SPA fallback. Keep protected storage outside the web root. The Cloudflare Tunnel forwards to internal HTTP and terminates public HTTPS. Configure only the immediate trusted proxy. Preserve `UseTrustedForwardedHeaders()` and its one-hop limit. This change requires no database migration.

## Requirements coverage and verification

| PRD criterion | Design section | Planned verification |
|---|---|---|
| WEB-01 | Components and data | Desktop and narrow browser journeys with keyboard and touch checks. |
| WEB-02 | Decisions and alternatives | Manifest, icons and installability checks in a supported browser. |
| WEB-03 | Decisions and alternatives | Offline navigation, retry, and Cache Storage inspection. |
| WEB-04 | Contracts and access control | Real login, token rotation, recovery, and logout requests. |
| WEB-05 | Contracts and access control | Real ordinary-user and staff journeys, denial and media lifecycle checks. |
| WEB-06 | Components and data | Deep-link, back, filter and protected-route tests. |
| WEB-07 | Migration and rollout | Published-process HTTP tests and scoped ingress checks. |
| WEB-08 | Migration and rollout | Start with `dotnet run` and check the site, static files, and API over HTTP. |
| WEB-09–11 | Navigation, invitations, and language | Check the default route, logo, account link, avatar, user list, and staff tabs. |
| WEB-12 | Navigation, invitations, and language | Check inline and pending cards, responses, ownership, and an expired notification. |
| WEB-13 | Navigation, invitations, and language | Check the default, switch, reload, message keys, and date format. |

## Open questions and risks

A local installation check cannot establish behavior on every mobile platform. Production Cloudflare configuration and access require separate verification.

## Implementation sequence

1. Build the browser shell and API client.
2. Connect account, ordinary-user and staff journeys.
3. Add the deployment build and installable offline fallback.
4. Apply the pinned finishing reference and verify the published app.
