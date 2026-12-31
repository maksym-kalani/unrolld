# Campaign session records and reads — SDD 0037

- Feature: `campaign-sessions`
- Status: Approved
- Approved response revision: Draft Git blob `f5d64ffbdef701770debd4ab6f6bd81fe0701dba`, approved by the user.
- Approved baseline design: Draft Git blob `327ec036a0fe668ca8b829ed4c15aa577850b576`, approved by the user.
- User-directed revisions: Keep session queries in `CampaignService` without a separate query class. Use `oneshotSessionDate` for the optional creation date.
- Task: [Unrolld #87](https://todo.laufin.xyz/tasks/316)
- PRD: [Campaign sessions](../prd/0027-campaign-sessions.md).
- PRD source revision: Git blob `9a24901d0f605fc2849a65eb38bf95472bd02107`. It records approval of draft blob `628c0a4106a3e84a29bbd23450ead1128be1a565`.
- Codebase inspected at: `ed641c99d2790a7a7667475443532ea5497b7faa` and the #87 working tree based on it.
- Related SDDs: [Project standards](0001-project-standards.md), [shared lists](0009-shared-list-queries.md), [notifications](0027-notifications.md), [instance time zone](0029-instance-time-zone.md), [campaign history](0032-campaign-history.md), [participation](0033-campaign-participation-and-master-transfer.md), [campaign status](0035-campaign-status.md), and [campaign characters](0036-campaign-characters.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

`CampaignService.CreateAsync` is the creation precedent. Keep its transaction and add the oneshot session to the same save as the campaign and its initial facts.

`CampaignService.UpdateStatusAsync` is the closest write. Reuse active membership, manager authority, account coordination, the campaign version check, and notifications in the existing transaction. Change the session date, not campaign status or history.

`CampaignService.QuerySessionsAsync` already uses the campaign scope, read access, and fixed ordering from `QueryCharactersAsync`. Keep these rules. Return the standard page and filter it on the projected session status.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Return a standard page of sessions with an optional status filter. | The matching total replaces the separate held count. Directory responses and writes that return `CampaignResponse` do not change. | The user's revised response contract. |
| Use `PUT` on the session's date. | The URI identifies the stable session. #52 can extend the operation without a different session identity. | The user selected the session date route. |
| Return `200` for an authorized repeat of the same date. | A retry after a successful write needs no mutation or duplicate notification. A different date remains a conflict. | The user selected `200` for the same date. |
| Use the existing campaign transaction and version check. | Status, authority, membership, and another date write cannot change without participating in the existing coordination. Add no lock or retry mechanism. | [SDD 0033](0033-campaign-participation-and-master-transfer.md#group-writes-and-coordination) and [SDD 0035](0035-campaign-status.md#components-and-data). |
| Compute session status and attribution from retained facts. | Current campaign status and current master cannot describe earlier dates. Use one status expression for filters and response items. | Task #87 and [SDD 0032](0032-campaign-history.md#authoritative-storage). |
| Classify past lifecycle exclusions as `Cancelled`. | The same status includes explicit and derived cancellations. Only explicit cancellation uses the stored marker. | The user confirmed this mapping. |

## Components and data

### Session records and creation

Add `CampaignSession` with an database-generated `bigint` identity key `Id`, required `CampaignId`, nullable `Date` of type `DateOnly`, and required `IsNotHeld` of type `bool`. The initial `IsNotHeld` value is false. Map the entity in its own EF configuration. Use a required campaign foreign key and index `(CampaignId, Date)`. Do not make the date unique. Do not store the campaign mode, actor, or master on the session record. The same record must survive a later conversion.

Add optional `OneshotSessionDate` to `CreateCampaignRequest` as `oneshotSessionDate` in JSON. Use `DateOnly?` and the standard JSON date format. Run request validation through `RequestValidationHelper`. Reject a date for a recurring create request. Capture one creation instant before each creation attempt. Use `InstanceCalendarHelper` to get its calendar date. Reject an earlier supplied date before any tracked mutation. Use that same instant and date for the existing creation facts and the new session.

For a oneshot, stage one session whether its date is known or unknown. Keep creation and the session in the existing transaction. Creation does not send a session date notification. A recurring creation does not stage a session.

Add the internal `ICampaignService.RecordSessionAsync` operation for #52. It takes the campaign ID, occurrence date, current database transaction, and cancellation token. It returns the new session ID. Require the current transaction, as for `JoinAsync`. Require a recurring campaign and a date on or after its recorded creation date. Check the campaign version before staging the session. Reuse the same staging operation as oneshot creation. Save without committing; the caller owns the transaction. Do not generate occurrences, apply a duplicate-date policy, or expose a manual creation route.

### First date assignment

1. Validate the request with DataAnnotations and `RequestValidationHelper`. Start the transaction and load the active actor and campaign through `LoadGroupAsync`. Apply `RequireCampaignManager`; staff have no override.
2. Find the session by both campaign and session ID. Reject a missing session or a campaign that is not a oneshot. If the date already matches, return the session without writes. Return conflict for a different assigned date. The Ongoing requirement applies to first assignment, not to a same-date readback.
3. For first assignment, require Ongoing and read the creation date from the campaign's `Created` lifecycle fact. Reject an earlier date before mutation. A later change to the instance time zone does not change the stored creation date.
4. Use `CoordinateGroupWriteAsync` to coordinate the actor, other active participants, and campaign version. Set the date on the existing session. Save the date and notify each other active participant with `SessionDateChanged` in the same transaction.
5. Use the existing notification overload and context: `actorUserId`, `campaignId`, and `sessionId`. Commit only after the date and notifications are saved. Use the established conflict response for EF concurrency or PostgreSQL deadlock. Do not retry automatically.

### Reads, session status, and master attribution

Build the queries in `CampaignService`. Scope them to the specified campaign. Use EF Core no-tracking projections and `CampaignMapper` for response mapping. Use the shared `ToPagedResponseAsync`. Without a period, keep dated sessions first, newest date first, then `Id` ascending. For period filters, use the [web revision](0046-mobile-web-frontend.md#web-review-api-additions).

Capture one instant from `TimeProvider` for status evaluation in each list or date response. Convert it with `InstanceCalendarHelper`. Pass that date to the session projection. Do not read the clock inside a projection or mapper.

Add a business-layer `CampaignSessionStatus` enum and project it on `CampaignSessionRow` in the database. Use this order: `IsNotHeld` gives `Cancelled`. Otherwise, a null date or a date on or after today gives `Planned`. For earlier dates, eligibility gives `Held`; an exclusion gives `Cancelled`.

Keep one status expression in the session projection. When a filter is present, apply it to the projected status before the shared page helper counts and selects rows. Map the same status to its string name in both list items and date responses. Do not materialize unfiltered rows or apply a second status rule in the mapper.

Use `CampaignLifecycleChanges` and `CampaignCompletions` directly. Treat any date on or after creation as eligible if play was Ongoing at the start of that date or returned to Ongoing on that date. Derive Ongoing at the start from facts strictly before the session date. Start with a balance of one for campaign creation. Add one per resume or reactivation. Subtract one per pause or completion from Ongoing. Completion from Paused does not subtract again. A positive balance means Ongoing. A resume or reactivation on the session date also makes that date eligible.

This rule includes the pause-start and completion dates when play was Ongoing. It excludes a completion date inside an existing pause unless play resumed on that date. It keeps dates inside completed pauses or Ended periods excluded after reactivation. It does not use the current status, session times, or the ordering of same-day history items.

For each returned dated session, select the assignment whose `StartedOn` is on or before its date and whose `EndedOn` is absent or on or after its date. Exclude an assignment if its linked successor started on or before the session date. This makes the last master win even when several transfers share one date or timestamp. Return its retained `UserId`. Return no master if the date is unknown or no assignment covers it. Use the same projection for the date write response. Do not read current user profile or membership to decide attribution.

Master attribution is independent of session status. A response can show a dated session with no master and any applicable status.

The count and page use separate database reads, as in [SDD 0009](0009-shared-list-queries.md#time-and-consistency). Both use the same status filter and captured instance calendar date. A concurrent write can still change results between reads. Do not introduce a stored counter or a snapshot transaction for the list.

Keep `IsNotHeld` as the explicit cancellation marker. Do not change it when a lifecycle exclusion gives `Cancelled`. Do not store the computed status or add a daily job. A change in computed status alone does not send a session notification. Keep the first-date notification and transaction unchanged.

## Contracts and access control

Use the existing campaign controller, `RequireUser`, and `no-store`. In this table, `C` is `/api/campaigns` and `S` is `C/{id:long}/sessions`.

| Request | Success response |
|---|---|
| `POST C` | Existing `201` response and `Location`. Accept optional `oneshotSessionDate` for a oneshot. |
| `GET S?page=1&pageSize=20&status=Held` | `200` with `PagedResponse<CampaignSessionResponse>`. Omit `status` to include all states. |
| `PUT S/{sessionId:long}/date` with `{ "date": "2027-01-15" }` | `200` with the session and its computed status for a first assignment or a same-date repeat. |

A session response contains `id`, `date`, `masterUserId`, and the read-only `status`. Use `yyyy-MM-dd` for a known date. `date` and `masterUserId` can be null. `status` is one of `Held`, `Planned`, and `Cancelled`. Do not add a cancellation write field, actor override, account profile, item read route, or public create route.

Use the existing paging defaults and limits. Add an optional typed `status` field to `CampaignSessionQueryRequest`. Use the enum binding and DataAnnotations validation pattern from `CampaignQueryRequest`. The `TotalCount` in the standard response counts all matches before paging, including when the requested page is empty. An existing campaign with no matches returns `200`. Remove `CampaignSessionPageResponse` and `heldCount`. Use `status=Held` and the standard total to request the held count.

Use shared Problem Details. Return `400` for invalid input or a date before creation. Return `401` without valid authentication and `403` without write authority. Return `404` for a missing campaign or session, including a session in another campaign. Return `409` if first assignment is blocked by mode, status, or an existing different date. Concurrent write conflicts keep the existing `409` behavior.

## Migration and rollout

The baseline adds the session table, foreign key, and index in one EF Core migration. There are no existing oneshots to backfill. The response revision needs no additional migration or data change. Account deletion keeps the campaign, session records, and historical account references.

An old application version can still create oneshots without sessions. Do not leave that version serving campaign writes after the new version starts accepting writes. A schema rollback that drops the new table loses session data. Do not apply that rollback to retained data without a separate data plan.

## Requirements coverage and verification

Follow [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Reuse the campaign tests, fixed clock, save probe, and PostgreSQL fixture. Do not add test infrastructure for session generation or conversion.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0027-AC-01, US-0027-AC-03 | Session records and creation; first date assignment | Check dated and undated creation, date bounds in the instance time zone, recurring creation without sessions, and rollback when the session save fails. |
| US-0027-AC-02, US-0027-AC-04 | First date assignment; contracts | Check active creator and current master, unauthorized staff, Paused and Ended, stable identity, retries, and required recipients. Inject a notification failure and check rollback. |
| US-0027-AC-05, US-0027-AC-06 | Reads, session status, and master attribution | Check read access, campaign scope, undated sessions, past dates, today, future dates, and explicit cancellation precedence. Check the instance calendar boundary and the status in the first-date response. |
| US-0027-AC-07 | Reads, session status, and master attribution | Check past dates across pause, resume, completion from Paused, and reactivation. Check `Cancelled` for excluded days, including past gaps after reactivation. Check `Held` on eligible boundary dates. |
| US-0027-AC-08, US-0027-AC-09 | Reads, session status, and master attribution | Check same-day transfer ties, transfers after a session date, and retained attribution after account deletion. Check that a missing master does not change the session status. |
| US-0027-AC-10 | Session records and creation | Exercise the shared recording operation inside a caller transaction. Check its rollback and the use of the same session records and stable IDs. |
| US-0027-AC-11 | Contracts and access control | Check all three filters and the unfiltered list. Check matching totals with small pages, the last page, and later empty pages. Verify the old held-count field is absent. |
| US-0027-AC-12 | Reads, session status, and master attribution | Advance the clock or change the campaign status. Check the computed result and confirm that the date and marker do not change. Check that no session notification is added. |

Run repository checks in devenv. Verify the new routes on a separate local API with disposable data. These checks are planned, not executed.

## Open questions and risks

- A simultaneous date request can return `409` even if another request wrote the same date. A later authorized repeat reads back the committed session.
- The recording operation does not define recurring occurrence deduplication. #52 must define its generation rules before it calls this operation.

## Implementation sequence

1. Update the session DTOs and the list service and controller contracts. Remove the special page response.
2. Extend the existing session projection in `CampaignService`. Apply the status filter before the shared page helper counts or selects rows.
3. Revise the focused campaign tests. Run the applicable automated and standalone HTTP checks.
