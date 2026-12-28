# Campaign history foundation — PRD 0022

- Feature: `campaign-history`
- Status: Approved baseline with a user-directed campaign response revision.
- Approved requirements: Draft Git blob `c7721927236a938544cdf16285f6edb11c014f74`, approved by the user.
- Previously approved requirements: Draft Git blob `1c4cea8be55165ec2a6c8cf913637bd85243c1c5`.
- Task: [Unrolld #79](https://todo.laufin.xyz/tasks/308)
- Story SDD: [Campaign history foundation](../sdd/0032-campaign-history.md).
- Related PRDs/SDDs: [Campaign creation and discovery](0021-campaign-creation-and-discovery.md#business-rules), [campaign design](../sdd/0031-campaign-creation-and-discovery.md), [instance time zone](0019-instance-time-zone.md#business-rules), and [notifications](0018-notifications.md#business-rules).

## Problem and desired outcome

Current campaign values do not explain when a change occurred or who did it. Users need one history that shows the recorded facts without duplicates.

## Users and scenarios

Story ID: `US-0022`.

As a campaign participant, I want one campaign history so that I can see past participation, master roles, and campaign milestones.

- A user creates a campaign. Its history shows creation, the first participation start, and the initial master assignment.
- An administrator deletes the only active participant's account. The history shows the resulting changes and identifies the actor.
- A signed-in user finds one campaign by its ID in the directory and browses its history separately.

## Scope

- One paginated history of participation, master roles, completion, and lifecycle changes for each campaign.
- Extend the creation and sole-participant account deletion operations delivered in #5. Task #5 remains complete.
- Use one current campaign response for creation and directory results. Filter the directory by campaign ID instead of using a separate detail operation.
- Define the history rules that later features must follow. Do not implement their operations in #79.

## Non-goals

- Group operations and succession (#84), user-driven status changes (#85), mode conversion (#51), and invitation acceptance (#55).
- History items for sessions, session date changes, cancellations, attendance exceptions, or invitation lifecycle. Those facts stay in their own records.
- A character-edit audit, a new notification kind, session start times, duration tracking, or annual snapshots.
- Cursor navigation, access to individual history items, and recovery of older campaign data. There are no existing campaign records at rollout.
- A rule for same-day session master attribution. #87 owns that decision. History order does not set that rule.

## Business rules

### History and attribution

1. Each fact appears once in the combined history. One operation can produce several different facts.
2. The campaign selected for the request identifies the campaign for all its items. Each item shows its kind, actor, effective date, recording time, and applicable context. Leave unrelated context fields empty.
3. The effective date identifies when the change takes effect. The recording time identifies when the application recorded it. Use the configured instance time zone for effective dates.
4. Keep attribution after account deletion. Notification expiry does not remove history.

### History pages and current campaigns

1. Apply the existing signed-in read permissions to the directory and history. The directory can filter by exact campaign ID with the other filters. A campaign that does not match returns no item.
2. Creation and directory items show the creator, current master if present, and a flat list of user IDs of active participants. The list is empty when no participants are active. Do not calculate current state from history.
3. These responses keep the game ID but do not show a game availability flag. They do not return participant objects, periods, assignments, completions, or combined history.
4. Combine all applicable facts before selecting a page. Count the facts in the combined result, not the source records. Count separate period starts and ends. Do not count suppressed duplicate events.
5. Show the latest effective date first. For equal dates, show the latest recording time first. If both are equal, keep the order stable while the data does not change.
6. Use the existing numbered-page defaults and limits. A client replaces the displayed list when it moves to another page. History items have no public ID.
7. The directory and history are separate requests. They do not share a snapshot. A concurrent change can affect page membership or totals under the existing list rules.

### Participation

1. Creation starts the creator's first participation period. Invitation acceptance starts a period on the acceptance date. A return starts a new period, keeps earlier periods, and adds no separate return item.
2. Each start records its cause: campaign creation or invitation acceptance. Each end records its cause: voluntary departure, removal, or account deletion.
3. Keep separate actors, effective dates, and recording times for the start and end of each period.
4. Manual completion preserves active participation. Account deletion applies its separate cleanup rules.

### Master roles

1. Creation assigns the creator as the initial master.
2. A manual transfer or deletion-driven succession closes the previous assignment and opens the next one. Record one change with both masters, the actor, cause, effective date, and recording time.
3. Closing the previous assignment during a transfer or succession does not add a separate assignment-ended item. Ending an assignment without a successor adds one assignment-ended item.
4. Pause and manual completion preserve master assignments. Account deletion applies its separate cleanup and succession rules.

### Completion

1. A completion records the actor, effective date, recording time, previous status, and cause. The cause is authorized manual completion or deletion of the last active participant's account.
2. An authorized request for the current status adds no transition, completion, or notification. Deletion of the last active account adds no completion if the campaign was already Ended.
3. Reactivation keeps all prior completions. A subsequent completion adds a new record.

### Lifecycle and mode

1. The creation fact preserves the initial mode and Ongoing status. Initial participation and master assignment are separate facts.
2. Pause changes Ongoing to Paused. Resume changes Paused to Ongoing. Neither action records a completion.
3. Reactivation changes Ended to Ongoing and preserves earlier history.
4. Each conversion records the previous mode, new mode, actor, effective date, and recording time. Conversion of an Ended oneshot to recurring records one mode change and one reactivation. It does not change earlier completions.
5. The application uses creation, pause, resume, reactivation, and completion facts together when it calculates lifecycle periods.

### Consistency

1. A domain operation, its history facts, and required notifications succeed or fail together.
2. The existing #5 account deletion operation does not send campaign notifications. This feature does not change notification kinds or contexts.

## Acceptance criteria

### Foundation checks for #79

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0022-AC-01 | A user creates a campaign in either mode. | The history shows one creation, one participation start, and one initial master assignment. The creation keeps the initial mode and Ongoing status. |
| US-0022-AC-02 | Account deletion removes the only active participant. | The history shows one participation end and one master assignment end. Each identifies the deletion actor and cause. If the campaign changes to Ended, the history also shows one completion with the previous status and deletion cause. |
| US-0022-AC-03 | Account deletion removes the only active participant of an already Ended campaign. | The history shows the new participation and assignment ends. It adds no completion and preserves all earlier completions. |
| US-0022-AC-04 | A required domain or history write fails during creation or account deletion. | Neither the domain operation nor its history facts take effect. If account deletion fails, the account remains unchanged. |
| US-0022-AC-05 | A caller requests the directory or history. | Existing campaign-read permissions apply. History for a missing campaign returns the not-found result. A directory filter for a missing ID returns an empty page. |
| US-0022-AC-06 | An operation occurs near a date boundary, an attributed account is deleted, or notifications expire. | Use the instance calendar date for the facts. Keep the recording time separate. Retain the attribution and facts after account deletion or notification expiry. |
| US-0022-AC-12 | A user requests a default, explicit, invalid, or beyond-last history page. | Use the shared defaults and reject invalid controls. Count the combined facts, including applicable start and end items, but not suppressed duplicates. A beyond-last page is empty and retains the count-read total. |
| US-0022-AC-13 | A user pages through unchanged history that has different effective dates, recording times, or tied times. | Show effective dates descending, then recording times descending. Ties keep a deterministic order across pages. Items have no public ID. |
| US-0022-AC-14 | A user creates a campaign or filters the directory by its ID. | Each campaign item shows its current state, creator, current master if present, and active participant user IDs. Only matching campaigns count. History is available in a separate request. |

### Producer checks for later tasks

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0022-AC-08 | #84 records a transfer, succession, departure, or removal, or #55 accepts an invitation. | Each applicable fact appears once, with its own cause and attribution. A return adds only a new start. A transfer or succession does not add a separate assignment end. |
| US-0022-AC-09 | #85 pauses, resumes, completes, or reactivates a campaign. | The history keeps the applicable transition or completion once. Current-status requests add nothing. Reactivation keeps prior completions, and a later completion adds one new record. |
| US-0022-AC-10 | #51 converts a campaign mode. | The history shows the previous and new mode. An Ended oneshot converted to recurring also shows one reactivation and keeps prior completions. |
| US-0022-AC-11 | A later operation fails to save a domain change, history fact, or required notification. | The application saves none of them. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Present one history with no duplicate facts. | The revised history and event ownership rules for [#79](https://todo.laufin.xyz/tasks/308). They replace the earlier standalone journal proposal. |
| Use the directory for current campaign reads and a separate paginated history. | The user directed removal of the detail endpoint and use of an ID filter. Keep existing campaign permissions and [shared page rules](../sdd/0009-shared-list-queries.md). |
| Show newest facts first without public item IDs. | The revised #79 ordering and page navigation rules. |
| Extend only the current writers in #79. | Completed task #5 remains unchanged. Later tasks own their operations and history facts. |

## Open questions

None.
