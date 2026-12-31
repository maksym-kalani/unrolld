# Campaign participation and master transfer — PRD 0023

- Feature: `campaign-participation-and-master-transfer`
- Status: Approved
- Approved requirements: Draft Git blob `76dc81407726e30c190160c2349ddc6676bb7d9c`, approved by the user.
- Task: [Unrolld #84](https://todo.laufin.xyz/tasks/313)
- Story SDD: [Campaign participation and master transfer](../sdd/0033-campaign-participation-and-master-transfer.md).
- Related PRDs/SDDs: [Campaign creation and discovery](0021-campaign-creation-and-discovery.md#business-rules), [campaign history](0022-campaign-history.md#business-rules), [notifications](0018-notifications.md#business-rules), [user deletion](0006-user-deletion.md#business-rules), and [instance time zone](0019-instance-time-zone.md#business-rules).

## Problem and desired outcome

Campaign groups change over time. Users need to manage the group without losing earlier participation or master assignments.

## Users and scenarios

Story ID: `US-0023`.

As a campaign participant, I want group changes to preserve history so that I can see earlier participation and master assignments.

- A participant leaves a campaign, or a campaign manager removes another participant.
- The active creator or current master appoints a new master.
- An invited user joins for the first time or returns after an earlier period ends.
- Account deletion removes a participant. If necessary, the application selects a new master or ends the campaign.

## Scope

- Voluntary departure, removal, and master transfer in Ongoing and Paused campaigns.
- An internal join operation for invitation acceptance in #55. Verify this operation without the public invitation workflow.
- Account deletion in campaigns that can have more than one active participant.
- History and in-app notifications for the group changes in this story.

## Non-goals

- Sending, accepting, or declining invitations through a public interface, and invitation response notifications (#55).
- User-driven status changes (#85), character fields (#86), session credit (#52), and mode conversion (#51).
- Changes to the unified history interface or to ownership of history facts (#79).
- Public joining, recruitment, friendship or follow requirements, session times, duration, availability, and calendar management.
- Confirmation by the new master or effective dates that users can select.

## Business rules

### Membership and authority

1. A campaign with active participants has exactly one current master. The master must be an active participant.
2. An active creator or current master can appoint any active participant other than the current master. An active creator can appoint themselves if someone else is master.
3. A transfer takes effect immediately without confirmation. It ends the previous assignment and starts the next assignment. Keep the creator's identity and all earlier assignments.
4. An active creator or current master can remove another active participant. They cannot remove the creator or current master.
5. An active participant can leave voluntarily unless they are the current master. The master must transfer the role before leaving. Departure and removal end participation without completing the campaign.
6. An Ended campaign rejects joining, voluntary departure, removal, and manual master transfer. This rule also prevents the last master from leaving voluntarily.
7. A departed creator keeps their identity as creator but loses creator management rights. A new accepted invitation restores those rights on return. Staff roles do not give extra rights for group operations.

### Joining and returning

1. The internal join operation starts participation on the invitation-acceptance date in the instance time zone. It rejects an already active account and a campaign with 25 active participants.
2. Count each active account once, including the master and any active creator. Pending invitations do not reserve places.
3. A user who left or was removed must accept a new invitation to return. The return starts another period and keeps all earlier periods.
4. Joining does not credit sessions before acceptance or during gaps in participation. Session credit belongs to #52.
5. There is no public join operation. Task #55 checks invitation ownership and calls the join operation as part of acceptance. Acceptance and participation must succeed or fail together.

### History and dates

1. Record the actor, cause, effective date, and recording time separately for each participation start and end.
2. Use the current calendar date in the instance time zone for voluntary departure, removal, and master transfer. Do not accept a past or future date from the user.
3. For each master change, record the actor, cause, effective date, and recording time. Link the new assignment to the previous assignment.
4. A transfer or succession adds one master change to history, not a separate assignment end. An assignment that ends without a successor adds an assignment end to history.
5. Campaign completion alone does not close a master assignment.

### Account deletion

1. End the deleted account's active participation, including in Ended campaigns. Keep attribution, earlier records, and the creator's identity. Use the deletion actor and the instance calendar date of deletion.
2. If the deleted account was not the master, keep the current master. If it was the master and active participants remain, prefer the active creator as successor.
3. If the active creator cannot succeed the master, select the participant whose current period started on the earliest date. If several participants share that date, select one at random.
4. If no active participant remains, close the last master assignment without a successor. End the campaign and add a completion only if it was not already Ended.

### Notifications and consistency

| Change | Notification | Recipients |
|---|---|---|
| Voluntary departure | `CampaignParticipantLeft` | Remaining active participants. |
| Removal | `CampaignParticipantRemoved` | The removed participant and remaining active participants. |
| Master transfer or deletion-driven succession | `CampaignMasterChanged` | Current active participants after the change. |

1. Exclude the actor from each list. For succession, use the account-deletion actor. Account deletion sends no departure or removal notification.
2. Use the existing notification kinds and context. Identify the removed participant for removal and both masters for a master change.
3. Participation changes, master changes, any required completion, and required notifications succeed or fail together. If a deletion-driven change fails, the account deletion also fails.
4. Conflicting joins cannot cause a campaign to exceed 25 active participants or start two active periods for one account. Conflicting transfers cannot create two current masters.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0023-AC-01 | An active creator or current master selects a different active participant, including an active creator who selects themselves. | The selected participant becomes the current master immediately. The old assignment ends. History shows one master change with both masters, the actor, cause, date, and time. |
| US-0023-AC-02 | A participant who is not the master leaves, or an active creator or master removes another active participant who is neither creator nor master. | In Ongoing and Paused campaigns, the selected period ends without changing campaign status. History records the end and keeps earlier facts. |
| US-0023-AC-03 | A caller lacks group authority, the target is not eligible, or the campaign is Ended. | The applicable group operation fails without changing membership, master, status, history, or notifications. |
| US-0023-AC-04 | A creator leaves after transferring the master role, then accepts a new invitation. | Creator identity never changes. Creator management rights stop at departure and return with the new participation period. Earlier periods remain. |
| US-0023-AC-05 | An invitation acceptance calls the internal join operation for a new or returning participant. | The operation starts one period on the acceptance date and keeps earlier periods. No public join operation or session credit is added. |
| US-0023-AC-06 | A join targets an already active account or a campaign with 25 active participants. | The join is rejected. Pending invitations do not count toward the limit. |
| US-0023-AC-07 | A membership or master change occurs near a date boundary. | History shows the instance calendar date and the recording time. The actor and cause remain visible after account deletion. |
| US-0023-AC-08 | Account deletion removes a non-master, a master with remaining participants, or the last active participant. | It closes the affected period. It keeps the master, selects a successor, or closes the final assignment as applicable. Earlier facts and creator identity remain. |
| US-0023-AC-09 | Several participants could succeed a deleted master. | The active creator has priority. Otherwise, the successor comes from the earliest current start date. Equal earliest dates use random selection. |
| US-0023-AC-10 | Account deletion leaves no active participants. | History shows the final assignment end. It shows a new completion only if the campaign was not already Ended. |
| US-0023-AC-11 | A departure, removal, transfer, or succession succeeds. | Each required recipient receives the applicable notification once. The actor receives none. The notification context follows its existing contract. |
| US-0023-AC-12 | A required change or notification fails, or joins or transfers conflict. | A failed operation leaves no partial result. Committed results preserve the participant limit, one open period per active account, and one current master. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Keep creator identity, active creator permissions, immediate transfer, and current-day effective dates. | [Task #84](https://todo.laufin.xyz/tasks/313), acceptance criteria and grooming record. |
| Limit membership to 25 active participants. | The user raised the limit from 10 during [task #55](https://todo.laufin.xyz/tasks/281) refinement. |
| Keep joining internal to invitation acceptance. | [Task #84](https://todo.laufin.xyz/tasks/313), acceptance criteria and #55 handoff. |
| Extend account deletion to select a successor or apply the existing final-participant completion rule. | [Task #84](https://todo.laufin.xyz/tasks/313) and [PRD 0021](0021-campaign-creation-and-discovery.md#business-rules). |
| Keep existing history facts and notification context. Add the succession notification without adding departure or removal notifications for deletion. | [Task #84](https://todo.laufin.xyz/tasks/313), [PRD 0022](0022-campaign-history.md#business-rules), and [PRD 0018](0018-notifications.md#business-rules). |

## Open questions

None for product behavior. The SDD will specify the API and write coordination.
