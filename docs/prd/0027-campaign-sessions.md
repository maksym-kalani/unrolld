# Campaign session records and reads — PRD 0027

- Feature: `campaign-sessions`
- Status: Approved
- Approved response revision: Draft Git blob `628c0a4106a3e84a29bbd23450ead1128be1a565`, approved by the user.
- Approved baseline requirements: Draft Git blob `9ad3a086ae12a114ce45d31366634aa0e32d7d88`, approved by the user.
- Task: [Unrolld #87](https://todo.laufin.xyz/tasks/316)
- Story SDD: [Campaign sessions](../sdd/0037-campaign-sessions.md).
- Related PRDs/SDDs: [Campaign creation](0021-campaign-creation-and-discovery.md#business-rules), [participation](0023-campaign-participation-and-master-transfer.md#business-rules), [campaign status](0025-campaign-status.md#business-rules), [notifications](0018-notifications.md#business-rules), [instance time zone](0019-instance-time-zone.md#business-rules), and [account deletion](0006-user-deletion.md#business-rules).

## Problem and desired outcome

A group can create a oneshot before it knows the session date. Users need stable session records that show which sessions are planned, held, or cancelled.

## Users and scenarios

Story ID: `US-0027`.

As a campaign participant, I want to see sessions, dates, and statuses so that I can track my group's play.

## Scope

- Stable session records for campaigns in either mode.
- Creation and first date assignment for the one session of a oneshot.
- Signed-in reads and status filters for recorded sessions.
- Support for recording recurring occurrences in #52, without a public manual creation workflow.

## Non-goals

- Recurring schedules and generation, attendance exceptions, and changes to an assigned date (#52).
- Campaign mode conversion (#51) and public cancellation actions (#64).
- Session photos (#49), session comments (#62), profile statistics (#63), and yearly recaps (#80).
- Manual confirmation of recurring sessions, master overrides, recruitment, start times, duration, availability, and calendar management.

## Business rules

### Creation and first date assignment

1. Each session belongs to one campaign. Keep the campaign and session identities when a user assigns a date or a later feature converts the campaign mode.
2. A oneshot has exactly one session from creation. The creator can supply its date or leave it unknown. A failed creation leaves neither the campaign nor its session.
3. Do not generate sessions for recurring campaigns as part of this feature. The recurring work in #52 uses the same session records.
4. Only the active creator or current master can first assign a date after creation. Staff have no exception. The campaign must be Ongoing.
5. The session date must be on or after the campaign creation date in the instance time zone. A past date within this range is valid.
6. First date assignment updates the existing session. It sends `SessionDateChanged` to each other current active participant. The notification identifies the actor, campaign, and session. The product identifies the actor from the signed-in account, not from caller input.
7. The date and required notifications succeed or fail together. A rejected request does not change the date or send a notification.
8. If an authorized caller repeats the same date, return the session without a change or another notification. Do not accept a different date in this feature.

### Session reads and states

Signed-in users can read sessions for any readable campaign. Include undated sessions and show that their date is unknown. Anonymous callers cannot read sessions.

Apply the first applicable rule in this table. Use the configured instance calendar date to determine today.

| Condition | Status |
|---|---|
| The session is explicitly marked not held, with or without a date. | `Cancelled` |
| The session is undated, dated today, or dated in the future. | `Planned` |
| The session has a past date eligible under the lifecycle rules. | `Held` |
| The session has a past date excluded by the lifecycle rules. | `Cancelled` |

- Users can select one status or view all sessions. The result total counts all sessions that match the selection, not just the current page. Do not show a separate held count.
- Session status does not depend on master attribution. An undated session receives no attendance credit. Do not assign a date by inference.
- A clock or lifecycle change can change the displayed status. It does not mark the session not held or send a session notification.
- This feature has no public action to mark a session not held. Task #64 owns public cancellation actions.

### Lifecycle eligibility

1. Pause-start and resume dates remain eligible. Exclude dates strictly between them. During an open pause, exclude dates after the pause-start date until play resumes.
2. The completion date remains eligible unless the pause rules exclude it. Exclude dates after completion until reactivation. Reactivation does not make those earlier dates eligible.
3. Evaluate the session date against the campaign's lifecycle history. Do not use the current campaign status alone.

### Master attribution and account deletion

1. Attribute a dated session to the last master who held the role on that calendar date. Do not permit a manual override.
2. A master change can change attribution for a future session. A change on a later date does not reassign an earlier session.
3. Account deletion keeps session records and historical account attribution under the existing deletion rules.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0027-AC-01 | A user creates a oneshot with or without a date, or a required creation operation fails. | Successful creation gives the campaign one session with a stable identity. The session shows the supplied date or an unknown date. Failure leaves neither record. |
| US-0027-AC-02 | A caller first assigns a date to an undated oneshot session. | Only its active creator or current master can assign the date, and only while the campaign is Ongoing. Staff have no exception. |
| US-0027-AC-03 | A user supplies a date at creation or at first assignment. | The product accepts the creation calendar date and later dates, including past dates in that range. It rejects dates before campaign creation. |
| US-0027-AC-04 | First date assignment succeeds, an authorized caller repeats the date, or a required notification fails. | Success keeps the session ID. Each other active participant gets one `SessionDateChanged` notification with the actor, campaign, and session. A repeat returns the session without further writes. Failure changes neither the date nor notifications. |
| US-0027-AC-05 | A signed-in user or anonymous caller requests recorded sessions. | Signed-in users can read sessions with their dates and statuses, including undated sessions. Anonymous callers cannot read them. |
| US-0027-AC-06 | A campaign has undated, past, current-day, future, or explicitly cancelled sessions. | Explicit cancellation always appears as `Cancelled`. Other undated, current-day, and future sessions appear as `Planned`. Eligible past sessions appear as `Held`. The date boundary follows the instance time zone. |
| US-0027-AC-07 | Past dates fall on or between pause, resume, completion, and reactivation dates. | The lifecycle rules determine `Held` or `Cancelled` for each date. Completion does not override a pause exclusion. Reactivation does not restore credit for earlier Ended days. |
| US-0027-AC-08 | One or more master transfers occur on, before, or after a recorded session date. | Attribution uses the last master who held the role on that date. Transfers on later dates do not reassign earlier sessions. |
| US-0027-AC-09 | Account deletion ends participation or a master assignment. | The session remains readable with the same identity. Historical attribution retains the original account ID. |
| US-0027-AC-10 | Recurring generation or mode conversion is added later. | Generation can record occurrences through the shared session operation. Conversion can keep existing campaign and session identities. This feature exposes neither workflow. |
| US-0027-AC-11 | A user requests a page with or without a status filter. | The page and total use the same status rules. Without a filter, the total counts all sessions. With a filter, it counts all matches across pages. |
| US-0027-AC-12 | The clock or campaign lifecycle changes the displayed session status. | The session keeps its date and explicit cancellation marker. A change to the displayed status alone sends no notification. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Extend oneshot creation and allow the initial date to be unknown. | [Task #87](https://todo.laufin.xyz/tasks/316), acceptance criteria. |
| Do not backfill sessions. | The user confirmed there are no existing oneshots to migrate. |
| Use existing authority, calendar dates, and notification context. | Task #87, [campaign status](0025-campaign-status.md#business-rules), [instance time zone](0019-instance-time-zone.md#business-rules), and [notifications](0018-notifications.md#business-rules). |
| Use historical lifecycle boundaries and the last master on the session date. | Task #87, acceptance criteria. [Campaign history](0022-campaign-history.md#business-rules) does not set attribution order. |
| Show past lifecycle exclusions as `Cancelled` without marking the record not held. | The user confirmed `Cancelled` for a past session excluded by a Paused or Ended period. |
| Filter by session status instead of returning a separate held count. | The user requested one filtered list with the standard matching total. |

## Open questions

None for the product scope. The story SDD will define the read contracts, the shared recording operation, and storage.
