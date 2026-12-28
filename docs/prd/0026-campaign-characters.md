# Campaign characters — PRD 0026

- Feature: `campaign-characters`
- Status: Approved
- Approved requirements: Draft Git blob `8bb9be7ceaa519a396d5c7bdea8906c9a6e5d455`, approved by the user.
- Task: [Unrolld #86](https://todo.laufin.xyz/tasks/315)
- User-directed revisions: Record when each character is active. Hard delete removes the character, its image, and all its activity periods.
- Story SDD: [Campaign characters](../sdd/0036-campaign-characters.md).
- Related PRDs/SDDs: [Account deletion](0006-user-deletion.md), [file uploads](0011-file-uploads.md), [campaign discovery](0021-campaign-creation-and-discovery.md), [campaign participation](0023-campaign-participation-and-master-transfer.md), [campaign invitations](0024-campaign-invitations.md), and [campaign status](0025-campaign-status.md).

## Problem and desired outcome

A participant can play different characters in one campaign. A participant can also play several characters at the same time. The campaign must keep earlier characters when a participant adds another character or stops playing one.

## Users and scenarios

Story ID: `US-0026`.

As a campaign participant, I want to manage several characters so that I can change characters or play several at the same time.

- An active participant adds another character without changing an existing character.
- A returning participant can use a saved character again.
- A signed-in reader can see saved characters and their current images.

## Scope

- Multiple characters for each participant in recurring and oneshot campaigns.
- A required name, an optional image, and an active or inactive state for each character.
- Character creation, editing, activation, deactivation, deletion, and reads.
- Dated periods that show when each character was active.
- Character deactivation when participation ends.

## Non-goals

- Transfer of characters between participants or campaigns, edits by other participants, and additional character fields or states.
- Session matching, character selection for sessions, attendance credit, session counts, and session lists. Later tasks own these rules and results.
- Character audit entries and changes to the unified history API.
- Public recruitment, session times, duration, availability, and calendar management.
- New notification kinds. Sessions, statistics, and the unified history API are not prerequisites.

## Business rules

### Ownership and state

1. An active participant who is not the current master can create characters and change or delete their own characters. Creator and staff status give no exception.
2. The owner can edit an inactive character and activate it again. Creating a character starts it active unless the owner chooses inactive.
3. One participant can have several active characters in the same campaign. Adding a character does not overwrite, delete, or deactivate another character.
4. Deleting a character permanently removes it, its image, and all its activity periods. Deletion does not change other characters or participation records.
5. A character's state does not change participation, the master role, or the participant count. Paused permits changes under the usual ownership rules. Ended prevents changes until an authorized user reactivates the campaign. Completion does not change saved characters or their states.

### Activity periods

1. Creating an active character or activating an inactive one starts a new activity period. Creating an inactive character does not start a period.
2. Deactivating a character ends its current period and keeps all earlier periods. To keep the record of a character's use, deactivate the character instead of deleting it.
3. Use the current calendar date in the instance time zone for each start and end. Keep the time of each change so changes on the same date stay distinct.
4. A name or image change does not change activity periods. A request that keeps the current state does not add or close a period.
5. The periods preserve the inputs for later session counts and lists. This feature does not decide which sessions count.

1. A name must contain a non-whitespace character and no NUL. The maximum length is 200 characters. The product keeps valid text unchanged.
2. The owner cannot clear the name. The owner can add, replace, or remove the image without changing the name or state.
3. Character images follow catalog picture validation. The accepted formats are JPEG, PNG, and WebP. The maximum file size is 10 MiB.
4. An invalid name, a rejected image, or a failed write leaves the saved character data unchanged.

### Participation and visibility

1. Voluntary departure, removal, and account deletion close all open character periods at the end of participation. They keep the character records, names, images, and earlier periods.
2. The end of participation and the character deactivation succeed or fail together. Account deletion keeps its existing succession, completion, and notification rules.
3. A return to the campaign keeps all saved characters inactive. An eligible owner can start new activity periods for the characters they want to use.
4. Master transfer preserves character records, states, and periods. Authority to change characters follows the current master role.
5. A signed-in user who can read the campaign can read its active and inactive characters, including those of former participants. The user can download their current images.
6. Anonymous users cannot read characters or download their images. Character operations add no notifications. Existing participation notifications stay unchanged.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0026-AC-01 | An eligible owner adds characters in a recurring or oneshot campaign. | A new character starts active unless the owner chooses inactive. Several characters can be active at the same time. Earlier characters stay unchanged. |
| US-0026-AC-02 | An eligible owner edits an inactive character, changes its state, or deletes it. | The requested change succeeds. Deletion permanently removes that character, its image, and its activity periods. Other characters and participation records stay unchanged. |
| US-0026-AC-03 | A former participant, a nonparticipant, or the current master attempts a character change. An active participant tries to change another participant's character. | The change is rejected. Creator or staff authority alone does not permit the operation. |
| US-0026-AC-04 | An eligible owner supplies a name, then tries to clear it or use blank, overlong, or NUL text. | Valid text stays unchanged. Invalid text is rejected and does not change saved data. |
| US-0026-AC-05 | An eligible owner adds, replaces, or removes an image. The owner also tries an invalid upload. | Valid changes affect only that image. Catalog picture validation applies. Invalid uploads and failed writes preserve saved data. |
| US-0026-AC-06 | A participant leaves, is removed, or has their account deleted. | All their open character periods end with their participation. Names, images, and earlier periods remain. If the write fails, neither change takes effect. |
| US-0026-AC-07 | A former participant returns or the campaign transfers the master role. | A return does not start new character periods. Transfer preserves character states and periods. Permissions follow the new roles. |
| US-0026-AC-08 | A signed-in user opens a campaign's characters or downloads an image. An anonymous or otherwise ineligible reader makes the same request. | The permitted reader can read active and inactive characters and download their current images. Other readers get no character data or images. |
| US-0026-AC-09 | An eligible owner tries character changes in a Paused, Ended, or reactivated campaign. | Paused permits changes. Ended preserves saved characters and prevents changes. Reactivation restores the usual rules. |
| US-0026-AC-10 | Character data changes, including when participation ends. | No character notification is added. Existing participation notifications are unchanged. |
| US-0026-AC-11 | An owner creates an inactive character, activates it, deactivates it, and activates it again on the same date. | The first activation starts one period. Deactivation ends it. The next activation starts a separate period. The system keeps the dates and times of both periods. |
| US-0026-AC-12 | An owner changes a name or image, or submits the same active state again. | The activity periods stay unchanged. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Use separate characters, with no exclusive active slot. Keep names and images when participation ends. | [Task #86](https://todo.laufin.xyz/tasks/315). |
| Start a character active unless the owner chooses inactive. Deactivate characters on account deletion and retain the character data. | The user confirmed both choices in the task interview. |
| Record activity periods now. Deactivate a character to keep its periods or hard delete it to remove them. | The user confirmed the activity and deletion rules. Later tickets own session counts and lists. |
| Use catalog picture validation. | Task #86 and [PRD 0011](0011-file-uploads.md#business-rules). |
| Keep campaign visibility, stable participation, succession, and status rules. | [PRD 0021](0021-campaign-creation-and-discovery.md#business-rules), [PRD 0023](0023-campaign-participation-and-master-transfer.md#business-rules), and [PRD 0025](0025-campaign-status.md#effects-on-campaign-operations). |

## Open questions

None for the product scope. The story SDD defines the API and storage design after PRD approval.
