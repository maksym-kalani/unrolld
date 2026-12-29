# Automatic campaign session accounting and attendance exceptions — SDD 0039

- Feature: `automatic-campaign-session-accounting`
- Status: Approved
- Approved design: Draft Git blob `f7c0a685bb1ed1373d2bb1948b7a96b7d97593e8`, approved by the user.
- Task: [Unrolld #52](https://todo.laufin.xyz/tasks/278)
- PRD: [Automatic campaign session accounting](../prd/0028-automatic-campaign-session-accounting.md).
- PRD source revision: Git blob `9090dc5b472756a2bb945e11aab085548e9ba8ef`. It records approval of draft blob `cce0710ff1cefba21d2edec9a22741d17cad2c57`.
- Codebase inspected at: `d368a37c38576a297bfe21ab3227cdd6b16f904e`.
- Related SDDs: [Project standards](0001-project-standards.md), [notifications](0027-notifications.md), [scheduled jobs](0028-scheduled-jobs.md), [instance time zone](0029-instance-time-zone.md), [campaign history](0032-campaign-history.md), [participation](0033-campaign-participation-and-master-transfer.md), [campaign status](0035-campaign-status.md), [campaign sessions](0037-campaign-sessions.md), and [numeric entity identifiers](0038-numeric-entity-identifiers.md).

## Context and constraints

`CampaignService.AssignSessionDateAsync` is the date-write precedent. Reuse the session route, active membership check, current campaign transaction, and notification overload. Apply different permissions and date limits to first assignment and subsequent moves.

`CampaignService.RecordSessionAsync` owns recurring session recording. Reuse its caller-transaction boundary. Share its recording logic with campaign creation and generation. Keep session status and master attribution in `CampaignService`, as in [SDD 0037](0037-campaign-sessions.md#reads-session-status-and-master-attribution).

`NotificationCleanupJob` is the hosting precedent. Add one job to `Unrolld.Jobs`. Keep the existing process, dependency scopes, shutdown handling, and delay after each run. Do not add a scheduler package or a job table.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Return the schedule in `CampaignResponse` and attendance IDs in `CampaignSessionResponse`. | No separate read routes. The two existing reads return more data. | The user selected both response changes. |
| Keep dated weekday revisions in their own table. Store weekday names in a PostgreSQL `text[]`. | A revision preserves the days used for past catch-up without adding events to unified campaign history. | PRD 0028 and the user's weekday storage decision. |
| Store a scheduled date separately from the displayed date. Keep only an occurrence key after manual deletion. | Direct edits keep the original occurrence. A deleted record and its absence markers need not remain in the session table. | PRD 0028 and the user's deletion storage decision. |
| Derive missing occurrences from saved records. Do not store catch-up progress. | A repeat or restart uses committed state. Each run can read older dates again. | The user selected generation without a progress date. |
| Keep valid automatic dates during weekday edits. | Assign only the sessions that need to move. Use the earliest free dates on the new schedule. | The user's automatic move decision. |
| Use the campaign version check before changing child records. | A job run and an HTTP write cannot both commit changes based on the same stale campaign state. | [SDD 0033](0033-campaign-participation-and-master-transfer.md#group-writes-and-coordination). |

## Components and data

### Stored records

| Record | Fields and constraints |
|---|---|
| `Campaign` | Add nullable `TrackingStartDate`. Null means no schedule. Keep `Version` mapped to PostgreSQL `xmin`. |
| `CampaignScheduleRevision` | Add a database-generated PostgreSQL `bigint` identity key (`long Id`), campaign FK, effective instance date, revision number, and canonical weekday names as `text[]`. Enforce unique `(CampaignId, Revision)`. Use the next revision number in a coordinated write. |
| `CampaignSession` | Add nullable `ScheduledOn` and `IsDateCorrected` with default false. `ScheduledOn` is the occurrence date. `Date` remains the displayed date. Add a unique index on `(CampaignId, ScheduledOn)` for non-null dates. Keep the existing `(CampaignId, Date)` index. |
| `CampaignSessionAbsence` | Key by `(SessionId, ParticipantId)`. Reference the stable campaign participant, not a participation period. Check that both references belong to the same campaign. Delete markers with their session. |
| `CampaignSkippedOccurrence` | Key by `(CampaignId, ScheduledOn)`. Use a campaign FK. Keep no session ID, account ID, or attendance data. |

Use separate EF configurations and tracked writes. Use `UseIdentityAlwaysColumn` for `CampaignScheduleRevision.Id`. Use `long` for all entity foreign keys. Keep the specified composite keys for absences and skipped occurrences.

Keep `IsNotHeld` for explicit cancellation. Keep `ScheduledOn` null for oneshots and existing records without a known occurrence. Do not add a stored Held flag, a stored attendance count, or another lifecycle event.

### Schedule and occurrence generation

1. Set the first revision's effective date to the operation's instance date. Treat the first weekdays as applicable before that revision if the tracking start is earlier. For later dates, select the newest applicable effective date. If two revisions share it, use the higher revision number.
2. On an edit, keep the current revision if only the tracking start changes. If the weekdays change, add a revision effective today. Do not alter past dates, directly corrected dates, or explicitly cancelled dates.
3. Keep automatic sessions that already match a selected weekday. Order the other eligible sessions by their current date, then ID. For each, select the earliest free date on the new schedule on or after today and the tracking start. Exclude occupied dates, reserved occurrence dates, and skipped keys. Update its `ScheduledOn` and `Date` together. Do not replace its ID or absence rows.
4. On first setup of an Ongoing campaign, fill the reserve inside the setup transaction. For new recurring campaigns, link new dependents through tracked campaign navigation properties. Save the campaign and creation facts before recording the reserve in the same transaction. Use the generated campaign ID for any scalar foreign keys added after that save. If the initial reserve cannot fit in the supported calendar range, reject the setup and roll it back.
5. On a job run, scan selected weekdays from the tracking start through yesterday with the applicable revisions. Use lifecycle changes and completions directly. Apply the same date-boundary rules as the session status projection. A completion from Paused does not close a second eligible period.
6. Do not generate a date already represented by a session's `ScheduledOn` or `Date`, or by a skipped key. An uncancelled session dated today or later counts toward the reserve regardless of its scheduled date. Add the next available occurrences until the reserve has three. Do not remove a surplus.
7. Reuse the recording operation for a batch within the caller's transaction. Keep its existing single-date entry point. Check campaign version before staging children. Add each new session with the same initial `Date` and `ScheduledOn`. Save without committing. Return session IDs only after `SaveChangesAsync` assigns them. Do not advance the campaign version once per generated session.

Capture one operation instant with `TimeProvider`. Convert it with `InstanceCalendarHelper`. During a request or job run, use that instance date for limits, revision dates, and status. Do not recalculate today during a move or query. Stop date enumeration at the maximum supported date; do not overflow the calendar type.

### Scheduled job

Add `CampaignSessionGenerationJob` to the existing `AddJobs()` registration. Run after startup migrations. Use one scoped business operation per attempt. Start at startup, wait 24 hours after each attempt, and request cancellation after 30 seconds. Do not overlap attempts or retry failed attempts before the regular delay.

Select configured Ongoing recurring campaign IDs in bounded pages and deterministic ID order. Use one transaction per campaign. Reload the campaign and check its eligibility and version inside that transaction. Project only the schedule, relevant lifecycle facts, recorded dates, and skipped keys needed for the calculation. Clear tracked state between campaigns. Do not load participant profiles or the unified history feed.

Commit completed campaigns independently. A concurrent campaign change can cause the job to skip that campaign until the next run. Skip a campaign if its latest weekday revision takes effect after the captured instance date. A failed or cancelled transaction leaves no partial occurrences. An unexpected failure follows [SDD 0028](0028-scheduled-jobs.md#failure-and-data-safety). Pass the attempt token to queries, saves, and date enumeration. Start the next run from stored facts, not from a missed timer tick.

### Corrections, attendance, and deletion

- Keep `AssignSessionDateAsync` and its route. For an undated oneshot, require manager authority and Ongoing. Keep the creation-date lower bound and allow a date before today. A dated session uses the active participant rule. Reject actual moves in Ended, moves to an occupied date, and moves where either date is before today. An authorized same-date readback makes no change. Return `404` if the session is missing at readback. A direct move sets `IsDateCorrected` and keeps the same `ScheduledOn` and absence rows.
- Mark an absence only for a dated session and a participant whose period covers that date. Use inclusive start and end dates. For a clear, resolve the stable participant even if no period covers the corrected date. Only active actors in Ongoing or Paused can add or clear markers. Repeating a mark or clear does not add a write.
- Project attendance with the paged session query. Keep the existing shared status expression and apply its filter before paging. Only a `Held` row can have `attendedUserIds`. Select distinct IDs with a covered period and no absence row. Return explicit `absentUserIds` even when a session is not Held. Order both lists by account ID. Keep master attribution independent of the lists. Read both attendance lists for the page items or date readback in one SQL statement. The page count can use a separate statement.
- For manager deletion, require a past dated recurring session and an Ongoing or Paused campaign. Save a skipped key from `ScheduledOn`, or from `Date` for a legacy record without a scheduled date. Delete the session and its absence rows in the same transaction. Do not add an absence or deletion event to unified history.
- Reuse one private completion operation for `UpdateStatusAsync` and `EndParticipationForDeletedUserAsync`. For recurring campaigns, delete sessions whose displayed date is after completion. Keep the completion day. Save skipped keys for removed sessions whose scheduled dates are on or before completion. This prevents backfill from crediting those removed sessions on earlier nominal dates. Do not block reuse of later eligible dates after reactivation. Save removal with the existing completion facts and any notifications. Do not change oneshots.

### Validation, coordination, and notifications

Use DataAnnotations and `RequestValidationHelper.Validate` for a complete request before database access. Validate the nested schedule in creation and the same fields on an edit. Require one to seven weekday names. Use the case-sensitive .NET `DayOfWeek` names. Reject duplicates and numeric or unknown names. Normalize only weekday order. Validate campaign-dependent date limits after reading the campaign and before tracked mutation.

Use `LoadGroupAsync`, `RequireCampaignManager`, `RequireNotEndedCampaign`, and the existing account coordination where applicable. Coordinate the actor and any notification recipients before advancing the campaign version. Do not coordinate accounts that receive no notification unless existing write rules require it. Use the current transaction throughout. Keep the existing `409` handling for EF concurrency conflicts and PostgreSQL deadlocks. Do not add retries to the public edits.

Use `INotificationsService.CreateAsync` with the current transaction. On a weekday change, append `CampaignDaysChanged` to `NotificationKind` without renumbering existing values. Its context has only numeric `actorUserId` and `campaignId`. Send once to each other active participant. Initial setup and start-date-only edits do not send it. Direct date changes keep `SessionDateChanged` and its existing context. Automatic moves, absence writes, and deletion send no new notifications. Keep the existing completion notification rules.

## Contracts and access control

Use `RequireUser`, `no-store`, and shared Problem Details on the existing campaign controller. Bind campaign, session, and user route IDs as `long`. In this table, `C` is `/api/campaigns` and `S` is `C/{id:long}/sessions/{sessionId:long}`.

| Request | Success response |
|---|---|
| `POST C` | `201` with `CampaignResponse` and the existing `Location`. Require `schedule` for recurring creation. Reject it for oneshots. |
| `GET C` | Existing `200` paged response with `schedule` in each item. Keep filters and sort unchanged. |
| `PUT C/{id:long}/schedule` | `200` with `CampaignResponse`. The body contains `weekdays` and optional `trackingStartDate`. |
| `GET C/{id:long}/sessions` | Existing `200` paged response. Add `attendedUserIds` and `absentUserIds` to each item. |
| `PUT S/date` with `{ "date": "2027-01-18" }` | `200` with the same session ID and current session response, including attendance. |
| `PUT S/absences/{userId:long}` and `DELETE S/absences/{userId:long}` | `204` to mark or clear. No body. Require a positive `userId` with `RequestValidationHelper.ValidateId`. |
| `DELETE S` | `204` after manager deletion. |

`schedule` contains `weekdays` and `trackingStartDate`. Return null when a campaign has no recurring schedule. Sort weekdays in `DayOfWeek` order. Use `yyyy-MM-dd` dates. If tracking start is omitted, default to today on initial setup. On an existing schedule, keep the tracking start when it is omitted. Use the same response shape for other operations that return `CampaignResponse`.

Use JSON integers for entity IDs, including `attendedUserIds`, `absentUserIds`, and notification context IDs. Return empty arrays for empty attendance lists. Keep `id`, `date`, `masterUserId`, and `status` unchanged in session responses. Do not expose schedule revisions, skipped keys, `ScheduledOn`, or `IsDateCorrected`.

Return `400` for invalid input or a date outside the allowed creation or move range. Return `401` for missing or invalid authentication and `403` for missing write authority. Return `404` for an unknown or out-of-scope campaign, session, or participant. Return `409` for an occupied date, a blocked tracking start, an ineligible target period, a blocked status or mode, an attempt to delete a non-past session, or a write conflict.

## Migration and rollout

Generate one EF Core migration on the numeric-key baseline with the local `dotnet-ef` tool. Add the new columns, tables, and constraints without changing existing campaign or session IDs. Do not add an ID conversion. Leave existing recurring campaigns without a schedule until a manager configures them. Do not infer weekdays, tracking dates, or occurrence keys for existing records. Exclude unconfigured campaigns from the job.

The notification column already supports the new kind name. Keep its string mapping and size. No notification data migration is required.

Requiring `schedule` on recurring creation changes that request contract. The session and campaign response changes are additive. Do not leave an older API version accepting campaign writes after rollout. A schema rollback can lose schedule revisions, absence markers, and deletion keys. Do not apply such a rollback to retained data without a separate data plan.

## Requirements coverage and verification

Follow [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Reuse the existing fixed clock, save probe, PostgreSQL fixture, and job timing tests. Give recurring creation fixtures valid weekdays. Use explicit legacy data for scenarios that need a previously unconfigured campaign. Keep each job timing test focused on its own hosted service.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0028-AC-01, US-0028-AC-02 | Schedule and occurrence generation; validation; contracts | Check required weekdays, local default, legacy setup, earlier bounds, cancelled blockers, and first-setup rollback. |
| US-0028-AC-03, US-0028-AC-04 | Schedule and occurrence generation; notifications | Edit weekdays with an occupied target and a valid date that stays fixed. Verify IDs, absence markers, one notice per recipient, and rollback on notification failure. |
| US-0028-AC-05, US-0028-AC-06 | Schedule and occurrence generation; scheduled job | Check today, a far-future move, cancellation, historical weekday revisions, a backdated start, and a repeat after downtime. Verify the same committed state on repeat. |
| US-0028-AC-07 | Scheduled job; corrections, attendance, and deletion | Pause and resume. Complete manually and through last-participant deletion. Verify the completion day, removal of future corrections, and eligible new dates after reactivation. |
| US-0028-AC-08, US-0028-AC-09 | Corrections, attendance, and deletion | Check computed status without a job run, lifecycle boundary parity, inclusive participation dates, gaps, and historical master attribution. |
| US-0028-AC-10, US-0028-AC-15 | Corrections, attendance, and deletion; contracts | Mark and clear absence. Check a former participant, past attendance, future markers, a date correction, no notification, and signed-in read access. |
| US-0028-AC-11, US-0028-AC-12, US-0028-AC-16 | Corrections, attendance, and deletion; validation; contracts | Check both date bounds near local midnight, same-date readback, an occupied date, Paused, Ended, manager and participant roles, first oneshot assignment, and notification rollback. |
| US-0028-AC-13, US-0028-AC-14 | Stored records; corrections, attendance, and deletion | Delete a past recurring session and check that it stays absent through a job run and a start-date edit. Keep the single oneshot session through generation and completion. |

Verify that PostgreSQL generates revision and session keys. Check numeric IDs in routes, response bodies, and notification context. Check rejection of a nonpositive absence target ID.

Check that a timed-out job attempt does not overlap a later run. Race generation with a campaign edit and verify that committed results have no duplicate occurrence. Commit a weekday edit after local midnight while the job uses the previous date. Verify that the job skips the campaign and that the next run uses the new weekdays. Race an absence write with a session read. Verify that the same account cannot appear in both lists. Delete a session during a same-date readback and verify `404`. Use disposable local data to review query plans. Add performance indexes only when a measured query needs one. Run repository checks in devenv and verify the new API operations on a separate local server with disposable data. These checks are planned, not executed.

## Open questions and risks

- No design question remains open.
- Historical scans can use more time as campaign history grows. A timeout can delay campaigns later in the scan. Review local query cost before adding persisted catch-up progress or new indexes.
- The job does not run at an exact local wall-clock time. The displayed Held status does not depend on its timing.

## Implementation sequence

1. Add the schedule, occurrence, and absence mappings and one EF migration.
2. Extend request validation, the campaign and session projections, and session recording.
3. Add schedule edits, absence writes, deletion, completion cleanup, and the weekday notification.
4. Register the recurring generation job and connect it to the shared recording operation.
5. Update affected fixtures and verify the API, persistence, generation, and rollback behavior.
