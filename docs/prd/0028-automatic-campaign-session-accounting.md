# Automatic campaign session accounting and attendance exceptions — PRD 0028

- Feature: `automatic-campaign-session-accounting`
- Status: Approved
- Approved requirements: Draft Git blob `cce0710ff1cefba21d2edec9a22741d17cad2c57`, approved by the user.
- Task: [Unrolld #52](https://todo.laufin.xyz/tasks/278)
- Story SDD: [Automatic campaign session accounting](../sdd/0039-automatic-campaign-session-accounting.md).
- Related PRDs/SDDs: [Campaign creation](0021-campaign-creation-and-discovery.md#business-rules), [campaign participation](0023-campaign-participation-and-master-transfer.md#business-rules), [campaign status](0025-campaign-status.md#business-rules), [campaign sessions](0027-campaign-sessions.md#business-rules), [notifications](0018-notifications.md#business-rules), and [instance time zone](0019-instance-time-zone.md#business-rules).

## Problem and desired outcome

Groups need a record of their sessions and attendance. The application must schedule regular sessions and calculate attendance without manual confirmation for each session.

## Users and scenarios

Story ID: `US-0028`.

As a campaign participant, I want the application to record regular sessions and let my group correct exceptions.

- A manager sets the weekdays for a recurring campaign and later changes them.
- A participant moves today's or a future session or marks a participant absent.
- A manager deletes a past session before moving the tracking start date forward.
- A signed-in user views recorded sessions and attendance.

A manager is the active creator or current master. Staff roles give no additional campaign write permissions.

## Scope

- Recurring schedules, initial session reserves, daily generation, and recovery after downtime.
- Automatic attendance, absence corrections, and changes to assigned dates for today's and future sessions in both campaign modes.
- Manual deletion of past recurring sessions and automatic removal of future recurring sessions at completion.
- Per-session attendance reads and notifications for direct date corrections and weekday changes.

## Non-goals

- Public manual session creation, manual confirmation, start times, duration, availability, and calendar management.
- Mode conversion (#51), public cancellation actions (#64), profile statistics (#63), and yearly recaps (#80).
- Session restoration and changes to the unified campaign history feed.
- Broader concurrency guarantees and account-security work deferred from v0.1.

## Business rules

### Schedule setup and changes

1. A new recurring campaign requires at least one recurring weekday. An existing recurring campaign without a schedule can keep its records and receive a schedule later.
2. Only a manager can configure or change the weekdays and tracking start date. The initial tracking start date defaults to today in the instance time zone.
3. A tracking start date can be earlier than today. It cannot precede the campaign creation date recorded by the application.
4. Reject a move of the tracking start date forward if any recorded session has a date before the proposed start date. This includes cancelled sessions. A manager must delete earlier records before the date can move past them.
5. Apply new weekdays from today. Leave past sessions unchanged. Move today's and later automatically scheduled sessions to the new weekdays. Keep their IDs and absence markers. Do not move sessions with direct date corrections or explicit cancellation.
6. If another session of the campaign occupies the target date, move the automatic session to the next free date on the new schedule. Keep sessions with direct date corrections on their assigned dates.
7. A weekday change to an existing schedule sends `CampaignDaysChanged` once to each other active participant. The notification identifies the actor and campaign. Changes to the weekdays, resulting date moves, and required notifications succeed or fail together.
8. Initial setup and tracking start date changes alone send no weekday notification. Automatic date moves caused by weekday changes send no `SessionDateChanged` notifications.

### Generation and lifecycle

1. When an Ongoing recurring campaign first gets a schedule, create its initial reserve as part of the same operation. Failed setup leaves no partial reserve.
2. Maintain a reserve of three uncancelled sessions dated today or later. Count a session that a participant moved to a distant future date. Keep existing sessions if the reserve has more than three.
3. Keep cancelled records but do not count them in the reserve. Generate the next available scheduled occurrence when the reserve needs a session.
4. One daily job refills the reserve and records eligible occurrences missed during downtime. It also records missing eligible past occurrences from a backdated tracking start. When a later edit reduces the reserve, refill it on the next job run.
5. Use the weekdays that applied on each past date. If the tracking start moves earlier than the first schedule, use the first schedule for the newly included dates.
6. Give each scheduled occurrence one session ID. Do not recreate an occurrence because its session moved to another date, was explicitly cancelled, or was manually deleted.
7. Suspend generation while a campaign is Paused or Ended. A Paused campaign keeps its future session records and corrections. Do not automatically cancel those records.
8. When a recurring campaign ends, remove all sessions dated after its completion date, including sessions with explicit corrections. Keep earlier sessions and sessions on the completion date. Completion and removal succeed or fail together.
9. Once the campaign resumes or reactivates, it is eligible for generation again. Do not fill dates excluded by Paused or Ended periods. After reactivation, the job can schedule new sessions on eligible dates removed by completion. Do not recreate removed sessions as past credit for their original dates before reactivation.
10. A oneshot keeps its single session. Do not set a recurring schedule, generate more sessions, or remove the oneshot session on completion.

### Held status and attendance

1. Use the session status and lifecycle rules from [PRD 0027](0027-campaign-sessions.md#session-reads-and-states). Evaluate lifecycle changes and completions together. Completion is not a second lifecycle change.
2. A session is Held only when its date is before today, its lifecycle permits play on that date, and it is not explicitly cancelled. Status follows these facts when read. The daily job does not mark sessions Held.
3. Count attendance only for Held sessions. A participant qualifies if a participation period covers the session date, unless there is an explicit absence. Count the acceptance and departure dates. Give no credit before acceptance, after departure, or during a gap before return.
4. Apply the master assignment for the session date. A subsequent transfer does not give the successor credit for earlier dates. Do not give attendance credit to a master who does not qualify for attendance.
5. Signed-in users can view per-session attendance and recorded absences. A dated session that is not Held gives no attendance credit. An undated session gives no attendance credit.

### Corrections and deletion

1. An active participant can mark a participant absent from a dated session if that person's participation covers the session date. The date can be in the past or future. An active participant can remove a marker even if a date correction changed the target's eligibility.
2. Keep attendance markers with their session when its date changes. Recalculate credit using the corrected date. An absence affects only the selected participant. Changes to absence markers send no notifications.
3. An active participant can move today's or a future session in either mode. Use the instance time zone to determine today. Reject a move of a past session or a move to a past date. Reject a date before campaign creation or a date occupied by another session of the same campaign. Keep the same session ID.
4. Keep the existing rules for first assignment of an undated oneshot. Only a manager can assign its first date, and only while the campaign is Ongoing. First assignment can use a past date on or after campaign creation. The move limits do not apply to first assignment or to absence corrections.
5. A direct date change sends `SessionDateChanged` to each other current active participant. The notification identifies the actor, campaign, and session. Save the change and all required notifications together. A request that repeats the stored date sends no new notification.
6. Ongoing and Paused campaigns allow weekday, start date, absence, and assigned-date corrections under the same permissions. Ended campaigns do not allow these edits.
7. Only a manager can delete a recurring session whose date is before today. The campaign must be Ongoing or Paused. A deleted session and its attendance corrections are no longer available and give no credit. Do not recreate its scheduled occurrence. A manual deletion sends no notification.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0028-AC-01 | A recurring campaign is created, or a manager sets the first schedule for an existing Ongoing campaign. | Creation requires weekdays. First setup saves the schedule and three uncancelled upcoming sessions together. The default tracking start is today. A failed setup leaves no partial result. |
| US-0028-AC-02 | A user supplies a tracking start before creation, or moves it past a recorded session. | The change is rejected, even if the earlier record is cancelled. A start date before today but not before creation is valid. |
| US-0028-AC-03 | A manager changes the recurring weekdays, with or without a collision. | Past sessions, directly corrected dates, and cancelled dates stay unchanged. Affected automatic sessions move to the new schedule. If another session occupies a target date, use the next free date on that schedule. Session IDs and absence markers stay the same. |
| US-0028-AC-04 | A manager changes existing weekdays, makes an edit to the tracking start only, or encounters a required notification failure. | A weekday change sends one `CampaignDaysChanged` notification per other active participant. The other edit sends none. Failure leaves the schedule, dates, and notifications unchanged. |
| US-0028-AC-05 | The daily job runs after some sessions pass, a date changes, or cancellation reduces the reserve. | It refills the reserve to three using available scheduled occurrences. Today and a distant manually moved future session count. Cancelled records stay visible but do not count. |
| US-0028-AC-06 | A run follows downtime or a backdated tracking start. | It fills missing eligible occurrences using the weekdays that applied to those dates. Repeated runs do not duplicate an occurrence or overwrite a correction. |
| US-0028-AC-07 | A recurring campaign is Paused, resumes, ends, or reactivates. | Paused preserves existing sessions and suspends generation. Completion removes future sessions but keeps the completion day. Generation resumes for eligible dates and does not credit intervening inactive days. |
| US-0028-AC-08 | A session is undated, from today, in the future, cancelled, or on a past date that lifecycle history permits or excludes. | Status follows the existing read rules. Only an eligible, uncancelled past session is Held. No job run is necessary to change the displayed status. |
| US-0028-AC-09 | Participation starts, ends, or resumes around a Held session, or a master transfer occurs. | Attendance includes both participation boundaries and excludes gaps. Master attribution follows the session date and does not change because of a later transfer. |
| US-0028-AC-10 | An active participant marks or clears an absence from a past or future session. | Date move limits do not block absence corrections on past sessions. The marker changes only the selected person's accounting. A date change preserves the marker. An authorized clear restores the normal rules, not unconditional credit. No absence notification is sent. |
| US-0028-AC-11 | A participant moves today's or a future session to an allowed date, repeats that date, chooses an occupied date, or a required notification fails. | A successful move keeps the session ID and notifies each other active participant once. Repeats send nothing. An occupied date or a failed notification produces no partial change. |
| US-0028-AC-12 | A caller attempts schedule management, correction, or deletion with insufficient authority or in an Ended campaign. | The write is rejected. An active participant can move a session while Ongoing or Paused. Paused does not generate sessions. Only a manager can first assign a date to an undated oneshot, and only while Ongoing. |
| US-0028-AC-13 | A manager deletes a past recurring session, then the daily job runs or the manager moves tracking start forward. | The session and its attendance corrections stay absent. The job does not recreate the occurrence, and the removed session no longer blocks the start-date change. |
| US-0028-AC-14 | The daily job runs for a campaign in oneshot mode, or a oneshot ends. | Its single session remains. No recurring schedule or additional session is generated. |
| US-0028-AC-15 | A signed-in or anonymous user reads a session's attendance and absence information. | A signed-in user can read per-session results. Anonymous callers have no access. The feature does not return profile statistics. |
| US-0028-AC-16 | An active participant attempts to move a past session or move a session to a past date. | The move is rejected without a date change or notification. Today follows the instance time zone, not the caller's. First assignment to an undated oneshot can still use a past date on or after campaign creation. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Reuse stable records, computed Held status, lifecycle boundaries, and historical master attribution. | [Task #52](https://todo.laufin.xyz/tasks/278), [PRD 0027](0027-campaign-sessions.md#business-rules), and the user's Held-status decision. |
| Require weekdays on new recurring campaigns. Apply weekday edits from today and backfill with historical weekdays. | The user's initial-schedule, backfill, and weekday-change decisions. |
| Use participation dates inclusive of departure. Allow absence undo and signed-in reads. | The user's attendance decisions and [PRD 0023](0023-campaign-participation-and-master-transfer.md#business-rules). |
| Permit corrections while Paused. Keep the completion day. Allow new sessions after reactivation. | The user's status and reactivation decisions and [PRD 0025](0025-campaign-status.md#business-rules). |
| Block moving tracking start past existing sessions. Allow managers to delete only past recurring sessions and prevent regeneration. | The user's tracking start and deletion decisions. |
| Refill after edits on the next job run. For an automatic move, skip occupied dates on the new schedule. | The user's reserve and schedule collision decisions. |
| Limit direct moves to today's and later sessions and dates. Reject moves to occupied dates. | The user's date move decisions. First assignment and absence correction rules remain unchanged. |
| Send one `CampaignDaysChanged` per other active participant for weekday changes. Keep `SessionDateChanged` for direct date changes only. | The user's notification decisions and [PRD 0018](0018-notifications.md#business-rules). |

## Open questions

None for the proposed product scope. The SDD will define request and read contracts, occurrence identity, the job, and storage.
