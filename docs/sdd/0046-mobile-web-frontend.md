# Mobile web frontend — SDD 0046

- Feature: `mobile-web-frontend`
- Status: Approved. The user approved the WEB-41 feed time revision with [SDD 0044](0044-followed-user-activity-feed.md) and [SDD 0029](0029-instance-time-zone.md).
- Previous approval: The user approved Git blob `3858ec181474749611a36ed3e797fd765c31f4b5` for WEB-51.
- Previous approval: The user approved Git blob `7f1c29f16729bf1faa61d6909a70254535178be2` for WEB-20, WEB-38 and WEB-44–50.
- PRD: [Mobile web frontend](../prd/0035-mobile-web-frontend.md).
- PRD source revision: `af2e7d6c761cf25a86672d2beec59eef435d8911` (Git blob).
- Codebase inspected at: `493947952260bc355dc915367a345fbafe9b11ff`.
- Related SDDs: [Account access](0002-account-access.md), [API infrastructure](0010-api-infrastructure.md), [HTTP response caching](0023-http-response-caching.md), [Deployment](0026-nixos-deployment.md), and [Numeric identifiers](0038-numeric-entity-identifiers.md).

## Context and constraints

The approved round7 handoff supplies the screen inventory, visual tokens, fonts, assets, and journeys. Current API routes and authorization policies govern production behavior. The prototype transport and its demo identity tools are outside the production bundle.

## Decisions and alternatives

| Decision | Rationale and trade-offs | Source |
|---|---|---|
| Vue 3, TypeScript, Vite, Vue Router history mode | Feature views use typed composables, with deep links and basic browser navigation. | Task request and approved implementation plan. |
| Same-origin deployment | ASP.NET Core serves static files and API responses from one origin. | Task 317. |
| Network-only private content | The service worker only caches the static fallback page. | Approved implementation plan. |
| Browser-session cookie with memory-only bearer credentials | Restore access before routing. Do not put access or refresh tokens in browser storage. | The user selected restore after reload and in new tabs. |

## Components and data

`src/Unrolld.Web` contains Vue views, routing, interaction helpers, and an API client. The client preserves JSON integer identifiers and the distinction between calendar dates and instants. API reads are scoped to the current identity. Protected files use authorized fetches and scoped object URLs. Displayed images use the standard browser HTTP cache under the stored-file private response policy and `Vary: Authorization`. JSON, authentication, PDF requests and the service worker stay unchanged. A replacement invalidates the previous bytes even when the file ID is unchanged. An explicit image version change uses `cache: 'reload'` to update the browser cache. Keep the image component and current file reference during the replacement refresh. Later navigation uses the normal cache mode. Do not add a manual file store or offline private pages.

## Contracts and access control

Relative `/api` requests do not require CORS. The server determines permissions. The client uses issued roles to present actions and uses server errors for final results. Account-wide logout is a bodyless authorized request. Credential rotation has one in-flight operation per identity. Transport errors on writes require reconciliation before retry.

### Browser session restore

Reuse the ASP.NET Core Identity application cookie for web sign-in and opt-in web registration. Use a non-persistent `HttpOnly` cookie with `SameSite=Lax` and `Secure` outside Development. Do not extend the cookie lifetime on restore. Limit the ticket lifetime to the configured refresh lifetime.

On startup, send `POST /api/auth/session` before the router opens a page. Require `X-Unrolld-Web: 1`, the same `Origin`, and an authenticated Identity application cookie. Check the current security stamp, deletion state, and bans before issuing credentials. Use the existing `AuthResponse` without caching it. Each successful restore issues a separate refresh credential. Tabs do not share or rotate the same refresh token. Other API routes continue to use bearer credentials.

If restore fails, open the sign-in screen and retain the requested path. A non-secret browser flag enables restore after successful web sign-in or registration. Remove the flag when the user starts sign-out. This prevents restore if the sign-out request fails. Sign-out clears the Identity cookie after the server revokes access.

## Navigation, invitations, and language

Use the feed as the signed-in landing route and logo target. Keep the return path for saved links.
Use one staff navigation entry and shared tabs. Keep the existing staff route guards.
Load the user's profile image through `ProtectedImage`. Link it to `/users/:id` for the signed-in user.
On desktop, show the name with the avatar. On phones, show only the avatar beside the hamburger button.
The button opens the navigation links and language selector. Escape closes them and returns focus to the button.
After the sign-in guard, redirect old `/account` links to the signed-in user's profile.

Use the existing notification and invitation routes. A received notification includes an optional pending invitation for the same recipient and campaign.
Use the existing invitation projection and its sender visibility rules. Do not include a card after a response or removal.
Show pending invitations without a message on the current page in a separate paged block on the same screen.
Send the invitation response directly. Refresh pending invitations and remove the answered card without losing the displayed notification list. Redirect the old UI route to Notifications.

Read `/api/notifications/unseen-count` when the app establishes a signed-in session. Refresh the count every 60 seconds in a visible tab and when the tab becomes visible. Also refresh after the user marks notifications as read. Show a positive count in the Notifications menu. Keep the last count after a temporary request failure. Clear it when the signed-in identity changes.

Use Vue I18n with a separate message module for each language. Keep dates and app text in the selected language.
For the language preference, save only the language code in browser storage. Use Ukrainian for an absent or unsupported preference.
Do not translate user data or change the service error contract.
For a protected GET with a 401 response, reuse the single refresh and retry path. Handle responses with or without a Bearer challenge.
On failed renewal or a second 401, clear only the current session locally. Do not revoke other sessions or retry writes.
Use the existing return path filter and role check. Show the localized sign-in prompt instead of a `LoadState` error.
Keep invalid credentials, password changes and intentional sign-out separate from session expiry.
For other load errors, center a Vellum card below the heading and filters. Use localized explanations, not raw response text.
Use a brown retry button for temporary errors and a navigation action for denied or missing records. Keep form errors inline.
On registration, show the unmet password requirements below the field as the user types. Announce changes and completion to assistive technology. Keep server-side password validation unchanged.

## Detail pages and actions

Keep Vellum typography. Use space and heading levels instead of stacked rules. Keep the main focus target without a route-change outline. Keep visible keyboard focus on controls. Use accessible names for the language and staff icons.

Use one campaign overview with sessions beside campaign details on wide screens. Stack them on phones. Keep old section links and session links usable. Show all active characters for each participant. Use separate pages for past and upcoming sessions and a disclosure above upcoming sessions. Reuse session commands on cards, including participant selection for absences.

Use `CommandDialog` for the format choice, file preview, and a radio group of five stars. Send collection changes directly. Block repeated submissions during a write. Refresh after an uncertain result before retry. Use `ProtectedImage` for inline logos and uncropped covers. Use artwork for the large image on each catalog card.

Open the campaign creation dialog from My Campaigns. Use the same dialog from a game with that game already set. Reuse the user dropdown for paged game search through `GET /api/games?name=…`. Use `GET /api/users?search=…` for the invitee dropdown. Exclude the creator and users already selected. Let the creator remove a selection before submission.

Send the existing `POST /api/campaigns` request first. After creation succeeds, send the selected image and each invitation to the saved campaign. Send the invitation requests in sequence through `POST /api/campaigns/{id}/invitations` to avoid concurrent campaign version updates. Keep the saved campaign when a later operation fails. Show which invitations were not confirmed. Do not repeat creation or retry the invitation writes automatically.

If the dialog closes during navigation, complete the selected operations after confirmed creation for the same signed-in account. Keep the current page. Clear account-specific notices on identity changes. For an uncertain creation, refresh My Campaigns for the selected game. If that list is already open, refresh it in place. Ask the user to check the list before retrying. A list read does not identify which request created a campaign.

## Web review API additions

- Follow [character pictures](0036-campaign-characters.md#picture-operations) for `POST` and `DELETE /api/campaigns/{id}/picture`. Use schedule management permissions and campaign version checks instead of character ownership. Return `pictureId` in campaign responses. Authorize downloads through the current reference. Upload after creation. On failure, reopen the saved campaign for retry without repeating creation.
- Add optional `period=Past|Upcoming` to the sessions query. Filter before paging with the instance date. Order each period by date and ID ascending, with undated sessions last in Upcoming. Keep the original order without a period. Combine with the status filter.
- Accept optional `tags` on game creation. Split comma-separated web input and trim separator spaces. Validate each value with `GameTagRequest` in `RequestValidationHelper`. Reject exact duplicates. Save tags with links and the game in one write.
- Project optional `context.gameLogoId` with each feed game name. Do not fetch game details for each event.

## Shared lists and brand assets

Use common card styles for lists. Use one review component for profiles and games. Read the game and visible author from the review page. Use the directory avatar pattern in the staff list. If `pictureId` is present, use `ProtectedImage` for a thumbnail in the campaign link.

Show saved profile links in a separate Links section on each visible profile. Use approved variant B: put one owner button below the saved list or empty-state text, aligned left. Use Add link for an empty list and Edit links otherwise. Use subtle underlined text, the same inline pencil geometry as the avatar action and a minimum 44-pixel tap target. Keep the existing `linkFields` and `CommandDialog` editor. Keep accepted addresses that `safeExternal` cannot link visible as label and address text, without an `href`. Use a text input with `inputmode="url"` in the shared link editor so native URL parsing does not block values accepted by the API's `[Url]` rule. Keep API validation, link order, limits and permissions unchanged.

Use one small shared Vue component for profile and game link chips. Reuse `safeExternal`, underlines and visible keyboard focus. Keep `target="_blank"` and `rel="noopener noreferrer"` on anchors. Keep unsupported profile addresses as label and address text without an anchor. Omit unsafe game addresses.
Use a decorative chain SVG with `aria-hidden="true"` and `focusable="false"`. Use fill `#DCECF7`, border `#A6C4D8`, hover `#CDE4F3` and foreground `var(--link)`. Set radius to `1rem`, icon gap to `.42rem` and desktop minimum height to `2.2rem`. At `max-width:760px`, stack `.external-links` vertically and use a minimum chip height of 44 CSS pixels. Keep link order, the profile editor below the list and the existing game tag style.

Put account actions at the bottom of the owner's profile overview. Use one column with equal button widths and gaps.
At `max-width:760px`, reuse this grid pattern through `.actions.task-actions` for comparable rectangular task groups. Include staff account actions; campaign session detail, session cards, member, character, picture and status actions; game management, media, review and file actions; invitation responses; and link editor row controls. Buttons and `.button` anchors must fill the same column, including an odd last action. Let long translations wrap. Keep desktop layouts unchanged. Do not apply the modifier to collection icon toggles, catalog card actions, navigation, pagers, notification utilities, dialog footers or deliberate single actions.
Use `.primary` for the staff account detail Delete account trigger. Keep its existing role checks and `CommandDialog` confirmation. Do not recolor other delete triggers.
Put the account-wide sign-out button last. Use the danger color when the button is available.
The pencil on the owner's avatar opens the existing image dialog. Keep the existing avatar removal and refresh behavior.
Load the campaign list separately. Keep profile actions available during campaign loads and errors.

Always set `memberUserId` on My campaigns. Default the route status to `Ongoing` in `CampaignsPage`.
As for sessions, keep `All` in the route but omit the API status for this selection. Keep the API default unchanged.

Use one catalog link for the cover, name and action. Show pressed states on heart and bookmark buttons with accessible names. Give each link editor row its own labels and controls. Validate both optional images before creation. After creation, upload each selected file through its existing route. Open the saved game for retries if an upload fails.

Use the supplied logo in the shell and in `AuthPage`. Center the logo above the form in one column on all four authentication routes. Use one `h1` for the form title. Do not show a separate caption. Use the mark for launch icons and the supplied favicon for browsers. Embed the logo in the localized offline document at build time. Retain the single-document cache. Use the [recovery template](0002-account-access.md) for email.

## Invitations, actions and portraits

Add a username selector to `CommandDialog`. Use the ordinary paged `GET /api/users` directory, not the staff search.
Show initial options on focus. Send `search` on each input change. Cancel obsolete requests and ignore late results.
Exclude active participants. Allow more results and keyboard selection. Clear the selected ID when the text changes.
Send only the selected `userId` to the existing invitation route. Keep server eligibility and duplicate checks.

Use the direct collection action pattern for ordinary actions without fields. Include invitation responses, follow changes, attendance toggles and session cancellation or restoration.
Disable competing actions during a request. Report errors and check the current state after uncertain writes. Do not repeat a write automatically.
Keep forms for actions that require input. Keep confirmation for deletion, participant removal, departure, transfer of authority and campaign completion.
Use separate localized values for `title`, `description`, `submit` and the safe alternative in `CommandDialog`.
Name the target in the question. State the consequence and how to recover, if possible. Never imply that a reversible change is permanent.

Reuse the campaign picture workflow for optional character portraits. Validate the image before creation. Upload to the saved character only once.
If upload fails, refresh Characters and offer the existing portrait action. Keep character objects in the participant map instead of names alone.
Use `ProtectedImage` after each active name with a picture. Do not request a file for a missing picture.

## Notification display and profile tabs

Use [SDD 0027](0027-notifications.md#reads-and-seen-status) for seen writes, visible followers and local timestamps.
Keep Unread as the default. After display, mark only unseen IDs on that page. Refresh the count without replacing the displayed rows.
For more unread messages, request the first remaining page, not an offset into a shorter list. Keep ordinary paging for All.
Keep pending invitation paging independent. Hide the bulk action when the list is empty or no unread messages remain across all pages.
Use the existing unread count, not the number of displayed cards. Do not show a disabled action for zero.
Use the original `isSeen` on each loaded item for the warm background, accent strip and localized “Нове” label.
Keep the highlight through automatic reads, count updates and invitation paging. Recalculate it on the next notification list load.
Use one `HH:mm dd.MM.yyyy` formatter for timed feed items, notifications and invitations. Keep the UTC instant in `datetime`.
Use [recordedAtLocal](0044-followed-user-activity-feed.md#contracts-and-access-control) for timed feed items. Keep `playedOn` date-only.
Use the directory avatar and username link for each visible user. Omit the link and avatar for an unavailable account.

Use `/users/:id/favorites` and `/users/:id/wishlist` with the existing profile heading and tabs.
Share the active catalog controls, cards and pager with `CatalogPage`. Use [SDD 0043](0043-game-wishlists-and-selection-counts.md#contracts-and-access-control) for selection filters.
Request `AddedAt Desc` initially. Distinguish selection date from catalog creation date. Retain each tab's query when returning from a game.
These changes need no new database fields or migration.

## Event sentences and list controls

In `SocialPage` and `InvitationCard`, use localized sentences with named `i18n-t` slots. Keep the original text for unknown notification kinds.
Use the `ReviewCard` profile link pattern. Place `ProtectedImage` before the username, with the same initial fallback.
Keep the avatar and name in one link. Use separate links for resources. Do not link a complete sentence or insert HTML.
Use `GameName` inside links for games and campaigns. Open the campaign overview from its name. Keep session and review links.
For completions, describe participation in a completed campaign. Do not imply that the followed participant ended it.
Use a generic sentence when details are unavailable. Keep timestamps, invitation responses and access rules unchanged.

Use optional `gameLogoId` from the [campaign list](0031-campaign-creation-and-discovery.md#directory-and-detail-queries), [feed](0044-followed-user-activity-feed.md#contracts-and-access-control), [invitations](0034-campaign-invitations.md#contracts-and-access-control) and [notifications](0027-notifications.md#contracts-and-access-control).
Show the logo immediately before either campaign mode's name. Include profile lists and campaign headings. Keep the campaign thumbnail separate.
Do not request a game or user record per event. Keep image access through `ProtectedImage`.

Where a list has interactive filters and sorting, put them in two independent native `details` sections. Start both sections closed. Keep their controls mounted and keep one `.primary` submit button outside the sections. Preserve draft values, query and paging behavior, and the catalog staff-state sort guard. For `UsersPage` and `CampaignsPage` only, reuse `CatalogPage`'s `.filter-bar.list-controls` with one initially closed native `details`. Use `t('filters')` for its summary and `.filter-fields` for the existing controls. Keep the primary Search or Apply submit button outside. Preserve native form submission, relationship tab placement, campaign creation, queries, default filters and fixed API sorts. Other filter-only lists, campaign session filters, notifications and existing dual disclosures stay unchanged.

Apply `.primary` to all `.filter-bar` submit buttons, including search and staff controls. Reuse the campaign invite button colors.
In `CommandDialog`, retain the labeled checkbox inputs and their current Vue models. Give each boolean control the `switch` role.
For weekday groups, make each rectangular label clickable. Use the theme accent, contrasting text and a distinct border for selection.
Show no checkbox glyph or check mark. Keep native Space activation, visible focus, touch targets and wrapping on narrow screens.

In `CampaignPage`, default to `Planned` when the route omits the session status. Keep the API default unchanged.
Use an explicit “All” route value and omit the API status for that choice. Preserve it in session return links and paging.
Apply the selected status before pagination for both periods. Hide the entire past disclosure when no past sessions match.

## Profile moderation

At the end of the `/users/:id` overview, show the Moderation group only for sessions with the Admin or Moderator role. Use `Profile.roles` and the session roles. Do not load a staff record for this group. Link to `/staff/bans?userId=…` for restriction history.

Reuse the Administration commands, role options, link fields, payloads and confirmations in both views. Apply the existing role checks. Do not show staff writes against the signed-in user's own account. Keep the owner's link editor. Use one equal-width column for the actions and `.primary` for the profile delete button.

After a successful grant or link edit, reload the profile. After a successful restriction or deletion, open `/users`. Check the target, identity and current view before refreshing or navigating.

If the result of a restriction or deletion is unknown, read the same normal profile. If that read returns 404, leave the hidden profile. If it returns the visible profile, refresh it before a manual retry. Keep the write gate locked on network or access errors. Do not repeat a write automatically.

## Migration and rollout

The API build uses the same Vite output for `dotnet run` and `dotnet publish`. It copies the static files to `wwwroot` in the API output. Docker and Nix supply prebuilt static files. API and development Swagger paths stay outside SPA fallback. Keep protected storage outside the web root. The Cloudflare Tunnel forwards to internal HTTP and terminates public HTTPS. Configure only the immediate trusted proxy. Preserve `UseTrustedForwardedHeaders()` and its one-hop limit. The campaign picture needs one nullable indexed foreign key to `StoredFiles`. Existing campaigns start without a picture. No data backfill is necessary.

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
| WEB-09–11 | Navigation, invitations, and language | Check the default route, logo, mobile menu, profile link, legacy redirect, user list, and staff tabs. |
| WEB-12 | Navigation, invitations, and language | Check inline and pending cards, responses, ownership, and an expired notification. |
| WEB-13 | Navigation, invitations, and language | Check the default, switch, reload, message keys, and date format. |
| WEB-14 | Browser session restore | Check reload, a new tab, a protected link, and rejection after expiry or revocation. |
| WEB-15 | Navigation, invitations, and language | Check the count at start, after 60 seconds, and after an update to seen status. Check that zero hides the count. |
| WEB-16–17 | Detail pages and actions | Check all four authentication forms, keyboard focus, language and each role at both widths. |
| WEB-18–21, WEB-26–27 | Web review API additions | Test both formats, picture lifecycle, denial and retry. Check paging across today, cancellation, active characters and session actions. |
| WEB-22–25 | Detail pages and actions; Web review API additions; Shared lists and brand assets | Check direct writes, star selection, tag validation and atomic creation. Check feed logos, cover proportions and card links. Check shared link chips, decorative chains, safe anchors, text fallbacks, vertical phone links and equal mobile task widths and gaps, including long labels, anchors and an odd last action. |
| WEB-28–30 | Shared lists and brand assets | Check cards at phone and desktop widths, participation filtering, catalog targets and icon states. Check the default status and explicit filters after paging and return. |
| WEB-31–33 | Shared lists and brand assets | Check independent previews, avatar editing, profile link action placement after the list or empty text, text-only address fallbacks, equal mobile task widths and gaps, staff delete color and confirmation, sign-out placement, and visible and unavailable authors. |
| WEB-34 | Shared lists and brand assets | Check disconnected reload, language and retry. Inspect HTML encoding, inline image and plain-text fallback. |
| WEB-35–36, WEB-43 | Invitations, actions and portraits | Test typing, late search results, keyboard selection, duplicate clicks, errors and both choices in localized confirmations. |
| WEB-37–38, WEB-41 | Notification display and profile tabs | Check automatic reads, batch failure and retry, counts, hidden followers and invitation responses. Compare feed and notification times across midnight and seasonal offsets. |
| WEB-39–40 | Invitations, actions and portraits | Check optional portraits, invalid files, failed upload, retry and multiple active characters. |
| WEB-42 | Notification display and profile tabs | Check both lists for self, other and hidden profiles. Check filters, date ties, direction, paging and navigation. |
| WEB-38, WEB-44 | Notification display and profile tabs | Check mixed lists, automatic reads, zero counts, remaining pages and pending invitations. |
| WEB-45–47 | Event sentences and list controls | Check every filter form, creation, schedule editing, conversion and character forms. Check one closed disclosure and the outside submit button on Users and My campaigns. Use pointer and keyboard input at both widths. |
| WEB-48–49 | Event sentences and list controls | Check both languages, link targets, avatars, hidden users, both campaign modes, missing logos and independent thumbnails. |
| WEB-20, WEB-50 | Event sentences and list controls | Check the implicit default, hidden archive header, explicit All, other filters, paging and session return links. |
| WEB-51 | Navigation, invitations, and language | Check successful and failed refresh, a second 401, return filters, wrong passwords, sign-out and other load errors. |
| WEB-52 | Profile moderation | Check role visibility, self exclusions, shared requests, confirmation, uncertain results and stale navigation. Check keyboard access and equal-width actions on phones. |

## Open questions and risks

A local installation check cannot establish behavior on every mobile platform. Production Cloudflare configuration and access require separate verification.

## Implementation sequence

1. Build the browser shell and API client.
2. Connect account, ordinary-user and staff journeys.
3. Add the deployment build and installable offline fallback.
4. Apply the pinned finishing reference and verify the published app.
5. Extend the API and tests before connecting the revised forms, views and navigation.
6. Verify event links, read state, form controls and session filters in Chromium against the isolated API.
