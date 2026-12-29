# Campaign session cancellation — PRD 0030

- Feature: `campaign-session-cancellation`
- Status: Approved
- User-directed conversion revision: Remove the undated original session during conversion. Keep a dated original session unchanged.
- Approved requirements: Draft Git blob `f4edd1ec9abbfbfca44e66b015e055f19fa6929d`, approved by the user.
- Task: [Unrolld #64 (Vikunja 290)](https://todo.laufin.xyz/tasks/290)
- Story SDD: [Campaign session cancellation](../sdd/0041-campaign-session-cancellation.md).
- Related PRDs: [Campaign status](0025-campaign-status.md#effects-on-campaign-operations), [session records](0027-campaign-sessions.md#session-reads-and-states), [session accounting](0028-automatic-campaign-session-accounting.md#business-rules), [mode conversion](0029-oneshot-to-recurring-conversion.md#business-rules), and [notifications](0018-notifications.md#business-rules).

## Problem and desired outcome

A group needs to record recurring sessions that will not take place or did not take place. These sessions must give no play credit. The group must also be able to correct an accidental cancellation.

## Users and scenarios

Story ID: `US-0030`.

As an active campaign participant, I want to cancel a recurring session or undo its cancellation so that the record and attendance stay correct.

A participant can cancel a future session when the group cannot meet. A participant can correct a past session that did not take place. A participant can undo a cancellation if the plan changes or the cancellation was incorrect.

## Scope

- Explicit cancellation and reversal for dated sessions in recurring campaigns.
- Session status, attendance credit, and schedule generation after either action.

## Non-goals

- Cancellation in oneshot mode and changes to session deletion.
- Changes to dates, absence corrections, campaign status, or mode conversion.
- Profile statistics, yearly recaps, start times, duration, availability, calendar management, and mobile push.

## Business rules

### Authority and eligible sessions

1. Only a current active participant can cancel a session or undo a cancellation. Staff have no exception.
2. Both actions require an Ongoing or Paused recurring campaign. Ended campaigns do not permit either action.
3. The session must have a date. The date can be in the past, today, or in the future.
4. A oneshot session cannot be cancelled in oneshot mode. Its existing date assignment and move rules stay unchanged.
5. After conversion, a dated original session follows the recurring rules. Conversion removes an undated original session.
6. Reject a cancellation if the session already shows `Cancelled`. An explicit cancellation or a lifecycle exclusion can cause that status.
7. Permit reversal only for an explicit cancellation on a session that still exists. A lifecycle exclusion alone is not an explicit cancellation.
8. A rejected or failed action does not change the session.

### Session records and accounting

1. Both actions keep the session ID, campaign ID, mode, date, and recorded corrections. Neither action creates a campaign or deletes the session.
2. The session shows `Cancelled` after the action. If the session record remains, its status stays `Cancelled` after the date passes.
3. The session counts as neither held nor attended by any participant. Marking one participant absent does not cancel the session.
4. The session does not count toward the upcoming reserve. The existing generation job refills the reserve on its next eligible run.
5. While the session record remains, generation does not recreate its scheduled occurrence.
6. Completion still removes recurring sessions dated after the completion date, including cancelled sessions. The existing rules for deletion and generation after reactivation stay unchanged.
7. Recurring campaigns cannot convert to oneshot, even when their only session is cancelled.

### Effects of reversal

1. Apply the existing lifecycle and attendance rules after reversal. A lifecycle-excluded session still shows `Cancelled` and gives no credit.
2. An eligible past session shows `Held` and gives credit under the usual attendance rules. A session dated today or later shows `Planned`.
3. A restored session dated today or later counts toward the upcoming reserve. Keep existing sessions if the reserve exceeds its target.

### Notifications

Cancellation and reversal send no notifications. Do not send `SessionCancelled`.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0030-AC-01 | An active participant cancels a dated session in an Ongoing or Paused recurring campaign. | The session shows `Cancelled`. Past, current, and future dates are eligible if the session is not already `Cancelled`. |
| US-0030-AC-02 | An inactive participant or nonparticipant attempts either action, or the campaign is Ended. | The request is rejected. Staff have no exception. No session changes. |
| US-0030-AC-03 | A caller tries to cancel a oneshot session or the original session after conversion. | Oneshot mode rejects cancellation. After conversion, the usual rules apply to a retained dated session. An undated original session no longer exists. |
| US-0030-AC-04 | The selected session already shows `Cancelled` because of an explicit action or a lifecycle exclusion. | The request is rejected. The session does not change and no new notification appears. |
| US-0030-AC-05 | A past session is cancelled, or a future cancellation passes its date. | The session retains its identity, campaign, mode, date, and corrections. It shows `Cancelled` and gives no held or attendance credit. |
| US-0030-AC-06 | A participant records an absence without cancelling the session. | The absence affects only that participant. It does not cancel the session or change another participant's credit. |
| US-0030-AC-07 | Cancellation reduces the upcoming reserve and the generation job runs. | The job excludes the cancelled session from the reserve and fills the gap. It does not duplicate the cancelled occurrence. |
| US-0030-AC-08 | A recurring campaign ends with a cancelled session dated after completion. | Completion removes that session under the existing future-session cleanup rule. |
| US-0030-AC-09 | Cancellation or reversal succeeds, is rejected, or fails. | Neither action sends a notification. A rejected or failed action leaves the session unchanged. |
| US-0030-AC-10 | An active participant undoes an explicit cancellation in an Ongoing or Paused recurring campaign. | The same session remains. An eligible past session gives credit under the usual rules. A lifecycle-excluded session still gives no credit. |
| US-0030-AC-11 | A participant undoes cancellation of a session dated today or later after the job filled the reserve. | The session shows `Planned` and counts toward the reserve. No other session is removed. |
| US-0030-AC-12 | A caller tries to undo a cancellation on a removed session or a session without an explicit cancellation. | The request is rejected. It does not add a session, change lifecycle history, or change attendance. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Apply cancellation only to dated sessions in recurring mode. | The user excluded oneshot cancellation. [PRD 0029](0029-oneshot-to-recurring-conversion.md#business-rules) keeps a dated original session and removes an undated one. |
| Reject an already cancelled session. | The user selected rejection for both explicit cancellation and a lifecycle exclusion. |
| Keep completion cleanup unchanged. | The user chose to remove future cancelled sessions under [PRD 0028](0028-automatic-campaign-session-accounting.md#generation-and-lifecycle). |
| Use existing accounting and access rules. | Task #64, [PRD 0025](0025-campaign-status.md#effects-on-campaign-operations), [PRD 0027](0027-campaign-sessions.md#session-reads-and-states), and [PRD 0028](0028-automatic-campaign-session-accounting.md#business-rules). |
| Keep conversion one-way. | The approved [PRD 0029](0029-oneshot-to-recurring-conversion.md#business-rules) supersedes the older reverse-conversion rule on the board. |
| Allow reversal for any retained, dated session with an explicit cancellation. | The user selected the same permission as cancellation and the existing accounting rules after reversal. |
| Send no notifications for either action. | The user declined a reversal notification and removed the original task's `SessionCancelled` requirement. |

## Open questions

No open product question. The story SDD will define the write contract.
