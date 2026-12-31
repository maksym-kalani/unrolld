# Campaign pause, completion, and reactivation — PRD 0025

- Feature: `campaign-status`
- Status: Approved
- Approved requirements: Draft Git blob `9a2d5be3b58f30a4395e3c5921cf60e3bda6bd31`, approved by the user.
- User-directed revision: Reject an authorized request for the current status without making changes.
- Task: [Unrolld #85](https://todo.laufin.xyz/tasks/314)
- Story SDD: [Campaign status](../sdd/0035-campaign-status.md).
- Related PRDs/SDDs: [Notifications](0018-notifications.md#business-rules), [campaign history](0022-campaign-history.md#business-rules), [campaign participation](0023-campaign-participation-and-master-transfer.md#business-rules), and [campaign invitations](0024-campaign-invitations.md#business-rules).

## Problem and desired outcome

Groups need to pause or end play without losing their campaign. They must be able to restart play in the same campaign and keep its history.

## Users and scenarios

Story ID: `US-0025`.

As an active campaign creator or current master, I want to change the campaign status so that my group knows when play stops or starts.

## Scope

- Pause, resume, completion, and reactivation.
- Status rules for existing participation, master transfer, and invitation operations.
- History for each status change and an in-app notification for manual completion.

## Non-goals

- Session scheduling, recurrence, attendance, cancellation, and accounting.
- Campaign mode conversion, character editing, and history feed presentation.
- Manual confirmation, inactivity checks, and new notification kinds.

## Business rules

### Authority and transitions

Only the active creator or current master can change the campaign status. Staff have no exception. Check authority even if the requested status is the current status.

| Action | Current status | New status |
|---|---|---|
| Pause | Ongoing | Paused |
| Resume | Paused | Ongoing |
| Complete | Ongoing or Paused | Ended |
| Reactivate | Ended | Ongoing |

Reject other status changes. An authorized request for the current status is invalid and adds no change, history entry, or notification.

Use the current calendar date in the instance time zone. The user cannot select an effective date. Keep the recording time and effective date for each change.

### Effects on campaign operations

1. A Paused campaign stops play. It permits group management, invitations, and character changes under their usual rules.
2. An Ended campaign prevents ordinary campaign changes until reactivation. These include joining, leaving, removal, master transfer, invitation sending and acceptance, and character edits.
3. A recipient can decline an eligible pending invitation to an Ended campaign. Decline changes neither campaign status nor membership.
4. Account deletion retains its [cleanup and succession rules](0023-campaign-participation-and-master-transfer.md#account-deletion), including in an Ended campaign.

### History and notification

1. Pause, resume, and reactivation each add one status entry. They do not record completion. Reactivation does not change earlier completions.
2. Manual completion adds one completion entry with the previous status, actor, cause, effective date, and recording time. It does not add a separate status entry.
3. Completion keeps active participation, master assignments, characters, and earlier campaign records. A later completion adds another completion entry.
4. Completion sends `CampaignCompleted` to each active participant except the actor. The notification identifies the actor and campaign. Other status changes send no notification.
5. The new status, history entry, and required notifications succeed or fail together.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0025-AC-01 | The active creator or current master requests a status change. | Only the listed transitions succeed. Other callers cannot change or repeat the status, including staff without campaign authority. |
| US-0025-AC-02 | An authorized user pauses, resumes, or reactivates a campaign near a date boundary. | The campaign shows the new status. History shows one change with its actor, instance calendar date, and recording time. No completion or notification is added. |
| US-0025-AC-03 | An authorized user completes an Ongoing or Paused campaign. | The campaign becomes Ended. History shows one completion with its previous status, actor, cause, date, and time. Active membership, master, characters, and earlier records stay unchanged. |
| US-0025-AC-04 | An authorized user repeats the current status or completes a reactivated campaign. | A repeat is rejected and adds no history or notification. Reactivation preserves earlier completions. A later completion adds one new entry. |
| US-0025-AC-05 | A completion succeeds or a required write fails. | Each required recipient receives one completion notification with campaign context. The actor receives none. A failed operation changes no status, history, or notification. |
| US-0025-AC-06 | A group or invitation operation targets a Paused or Ended campaign. | Paused retains the ordinary permissions. Ended blocks the ordinary changes, including departure by the sole master. Decline remains available to an eligible recipient. |
| US-0025-AC-07 | Account deletion affects an Ended campaign. | Deletion still applies cleanup and succession. It does not record an additional completion. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Allow completion from either Ongoing or Paused. | The user confirmed that resumption is not necessary before completion. |
| Reject a request for the current status. | The user selected an invalid-request response without any writes. |
| Preserve history and use the established status and completion entries. | [PRD 0022](0022-campaign-history.md#completion) and task #85. |
| Preserve group, invitation, and account-deletion behavior. | [PRD 0023](0023-campaign-participation-and-master-transfer.md#business-rules) and [PRD 0024](0024-campaign-invitations.md#responding). |
| Notify active participants except the actor when manual completion succeeds. | Task #85 and [PRD 0018](0018-notifications.md#business-rules). |

## Open questions

None for the product scope.
