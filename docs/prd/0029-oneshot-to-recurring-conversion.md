# Oneshot-to-recurring conversion — PRD 0029

- Feature: `oneshot-to-recurring-conversion`
- Status: Approved
- Approved notification revision: Git blob `6aafeaef491927759948a2a5f2dbb2321ebb2104`, approved by the user.
- Approved baseline: Git blob `f4bfc1f2c9c7fa5f717f47f2f2814ac239146eb2`, approved by the user.
- User-directed revision: Remove the original session on conversion only if it has no date. Keep dated sessions unchanged.
- Task: [Unrolld #51 (Vikunja 277)](https://todo.laufin.xyz/tasks/277)
- Story SDD: [Oneshot-to-recurring conversion](../sdd/0040-oneshot-to-recurring-conversion.md).
- Related PRDs: [Campaign creation and discovery](0021-campaign-creation-and-discovery.md#business-rules), [Campaign history](0022-campaign-history.md#lifecycle-and-mode), [Campaign status](0025-campaign-status.md#business-rules), [Campaign sessions](0027-campaign-sessions.md#business-rules), and [Automatic campaign session accounting](0028-automatic-campaign-session-accounting.md#business-rules).

## Problem and desired outcome

A group can continue a oneshot as a recurring campaign. The group keeps the same campaign, session, and history.

## Users and scenarios

The active creator or current master selects recurring weekdays for a oneshot. The oneshot can be Ongoing, Paused, or Ended. Its original session can have a date or have no date.

## Scope

- Convert one existing oneshot to recurring mode.
- Set up recurring accounting from the date of conversion.
- Record the mode change and, when necessary, reactivate the campaign.
- Notify each other active participant in the app.

## Non-goals

- Conversion from recurring to oneshot.
- A separate oneshot entity or changes to invitations, participation, character ownership, or completion rules.
- A new session date action, cancellation action, or calendar feature.
- Push or email delivery.

## Business rules

1. Only the active creator or current master can convert a oneshot. Staff have no exception. A recurring campaign cannot become a oneshot, even if it has only one session.
2. Keep the campaign and original creator. Keep the date, identity, and corrections of a dated original session. Remove the original session if it has no date. Do not change the rules for first date assignment before conversion.
3. Keep invitations, participation periods, master assignments, characters, and earlier history. Both modes use the same rules for invitations, participation, character ownership, and completion.
4. Require the manager to select recurring weekdays. Start recurring tracking on the instance calendar date of conversion. Use the existing accounting rules to fill the initial reserve when the campaign is Ongoing. Create no occurrence before the conversion date or for a date already represented by the original session.
5. An Ongoing campaign stays Ongoing. A Paused campaign stays Paused. Its recurring tracking starts on the conversion date, but generation waits until resumption. The existing lifecycle rules determine when play is eligible.
6. An Ended oneshot becomes Ongoing through the existing reactivation rules. Keep all earlier completions and reactivations.
7. History shows one mode change with the previous mode, new mode, actor, effective date, and recording time. An Ended oneshot also records one reactivation. Later completion keeps its existing event and recipients.
8. Conversion sends one [in-app notification](0018-notifications.md#business-rules) to each active participant except the actor. It identifies the actor and the campaign. This rule applies to any initial campaign status. Reactivation during conversion sends no separate notification.
9. Save the mode change, schedule, history, and notifications together. Any removal of an undated session, reactivation, and initial reserve must succeed or fail with them.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0029-AC-01 | The active creator or current master converts an Ongoing oneshot. | The same campaign becomes recurring and stays Ongoing. The original creator, any dated session, invitations, participation, master, characters, and earlier history remain. |
| US-0029-AC-02 | Conversion starts with an undated session, or the original session already occupies a selected date. | Conversion removes an undated session and keeps a dated session unchanged. An occupied date gets no second session. The existing reserve rules apply from the instance calendar date of conversion, not earlier. |
| US-0029-AC-03 | A manager converts a Paused oneshot. | It stays Paused. Tracking starts on the conversion date. Generation waits until resumption and uses the existing lifecycle rules. |
| US-0029-AC-04 | A manager converts an Ended oneshot. | It becomes Ongoing. History shows one reactivation and one mode change. Earlier completions and reactivations remain. |
| US-0029-AC-05 | Someone attempts conversion without manager authority, or attempts to make a recurring campaign a oneshot. | No change occurs. This rule applies to staff without campaign authority and to recurring campaigns with only one session. |
| US-0029-AC-06 | Conversion succeeds, or a required part fails. | Success records the mode change with both modes, actor, date, and time. Failure keeps the original session and leaves no partial change, history item, new session, or notification. |
| US-0029-AC-07 | A manager converts a oneshot with other active participants. | Each other active participant gets one in-app notification with the actor and campaign. The actor, former participants, and pending invitees get none. A repeated request sends none. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Permit only oneshot-to-recurring conversion. | The user removed the reverse direction from task #277. |
| Permit campaign managers and keep the pause. | The user confirmed these rules for task #277. |
| Remove only an undated original session during conversion. | The user directed this change during task #64 implementation. |
| Start tracking on the conversion date. Preserve identity and records. | Task #277. [PRD 0027](0027-campaign-sessions.md#business-rules) and [PRD 0028](0028-automatic-campaign-session-accounting.md#business-rules) supply session and accounting rules. |
| Record mode change and reactivation as separate facts. | [PRD 0022](0022-campaign-history.md#lifecycle-and-mode) and [PRD 0025](0025-campaign-status.md#business-rules). |
| Notify each active participant except the actor. | The user confirmed the recipient rule for task #277. |

## Open questions

No open product question.
