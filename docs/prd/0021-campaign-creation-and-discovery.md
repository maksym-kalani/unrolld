# Campaign creation and discovery — PRD 0021

- Feature: `campaign-creation-and-discovery`
- Status: Approved
- Approved requirements: Draft Git blob `b9d6d2787929800a78684c7c0c7b18f45cd97e9c`, approved by the user.
- Task: #5
- Story SDD: [Campaign creation and discovery](../sdd/0031-campaign-creation-and-discovery.md).
- Related PRDs/SDDs: [Catalog discovery](0004-game-system-discovery.md#business-rules), [user deletion](0006-user-deletion.md#business-rules), [soft delete and restore](0009-soft-delete-and-restore.md), and [instance time zone](0019-instance-time-zone.md#business-rules).

## Problem and desired outcome

Users form groups outside Unrolld. They need a shared record for a catalog game. They must be able to find it again without group management or session records.

## Users and scenarios

Story ID: `US-0021`.

As a campaign creator, I want to record and find a campaign so that my group has a shared record.

- A signed-in user creates a oneshot or recurring campaign for an available catalog game.
- A signed-in user finds a campaign in the directory and opens its detail.
- When an administrator deletes the only participant's account, other users can still open the campaign and read its history.

## Scope

- Campaign creation, directory, and detail.
- One campaign identity for both modes.
- The initial participant and master, with participation periods, master assignments, and completions in the detail.
- Continued access after catalog game soft deletion or account deletion.

## Non-goals

- Membership changes, master transfer, internal join (#84), invitations (#55), user-driven status transitions (#85), and characters (#86).
- Session records and reads (#87), automatic accounting (#52), mode conversion (#51), and cancellation (#64).
- The `CampaignHistory` journal (#79), feed delivery (#66), profile statistics (#63), and yearly recaps (#80).
- Public recruitment, applications, session start times, duration, availability, free slots, and calendar management.
- Campaign files. The file capability from #3 is for later character work.
- New self-service account deletion or broader account-security changes. Broader cross-request account and catalog guarantees remain deferred until after v0.1.

## Business rules

1. An eligible signed-in user can create a campaign. Any signed-in user with a recognized role can browse and open any campaign. Staff have no additional campaign management rights.
2. Creation requires a name, an available catalog game ID, and a choice of oneshot or recurring mode. The product checks current account eligibility and game availability during creation.
3. A name must contain a non-whitespace character and no NUL. The maximum length is 200 UTF-16 code units, as for catalog game names. The product keeps valid text unchanged. Different campaigns can have the same name.
4. Campaign statuses are Ongoing, Paused, and Ended. A new campaign is Ongoing. Its creator is its only active participant and its first master.
5. The creator's account ID does not change when membership, master, status, or mode changes later. A campaign with active participants has exactly one current master, who is an active participant.
6. The directory uses the catalog rules for literal name substring search, sorting, and pages. It can combine exact active member account ID, status, and catalog game ID filters. A former participation period alone does not match the active member filter.
7. Each directory item shows the campaign ID, name, mode, status, creation time, and game ID. It does not include histories.
8. Detail adds game availability, creator account ID, current master account ID when there is a master, and all available participation periods, master assignments, and completions. The histories and current state must agree within one response. Account references use IDs only. Detail does not show game names, character fields, or session fields.
9. Participation periods and master assignments retain effective calendar dates and recording times. Effective dates use the configured [instance time zone](0019-instance-time-zone.md#business-rules).
10. Soft deletion of a linked game does not remove its reference or prevent campaign reads. Detail shows that the game is unavailable until restoration.
11. Account deletion ends the sole participant's active participation period and current master assignment. It keeps the campaign, account IDs, and earlier history. With no active participants, the campaign has no master and is Ended.
12. If the campaign was not already Ended, account deletion adds a completion with the effective date and the account-deletion actor's ID. It keeps all earlier completions. It sends no departure, removal, or completion notifications.
13. Creation and all its related records succeed together. Account deletion and its campaign changes also succeed together.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0021-AC-01 | An eligible signed-in user submits a valid name, an available game, and either mode. | The product creates one Ongoing campaign in the selected mode. Its creator is the only active participant and current master. |
| US-0021-AC-02 | A user supplies a valid name, a duplicate name, or an invalid name. | The product keeps valid text unchanged and permits duplicate names. It rejects names with only whitespace, a NUL, or more than 200 UTF-16 code units. |
| US-0021-AC-03 | The mode is missing or invalid, the creator is no longer eligible, the game is missing or hidden, or a required creation write fails. | The product does not create the campaign or any of its related records. |
| US-0021-AC-04 | A signed-in user, staff member, or anonymous caller requests campaign creation or a read. | Recognized signed-in users can read any campaign. Staff have no extra campaign rights. Anonymous callers cannot create or read campaigns. |
| US-0021-AC-05 | A user searches, sorts, or pages through the directory. | The result follows the catalog name search and page rules. It supports name and creation time sorts, with name ascending by default. |
| US-0021-AC-06 | A user applies any combination of active member account ID, campaign status, and game ID. | Only campaigns that match each supplied filter count toward the result. A former participation period alone does not match the active member filter. |
| US-0021-AC-07 | A user lists campaigns or opens detail. | The directory has only summary fields. Detail contains all available histories and a consistent current state, with no character or session fields. |
| US-0021-AC-08 | A participation period or master assignment starts or ends. | The history retains its effective calendar date in the instance time zone and its recording time. |
| US-0021-AC-09 | A linked catalog game is soft-deleted and later restored. | The campaign remains readable with the same game ID. Detail reports the game as unavailable until restoration. |
| US-0021-AC-10 | Account deletion ends the only active participation. | Detail keeps the original creator and other account references. The period and assignment close, the master is absent, and the campaign is Ended. |
| US-0021-AC-11 | Account deletion leaves no active participants in a campaign. | Unless the campaign was already Ended, it gains one dated completion that identifies the deletion actor. Earlier completions remain and no campaign notifications result. |
| US-0021-AC-12 | A required write fails during account deletion or campaign cleanup. | Neither the account deletion nor the campaign changes take effect. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Deliver creation and reads before group changes or sessions. | Task #5 as supplied by the user. #84 must support multi-participant deletion before it adds another participant. |
| Count name length as the catalog does. | The user selected the existing catalog length rule. |
| Use the catalog directory controls. | Task #5 adopts [catalog discovery](0004-game-system-discovery.md#business-rules). |
| Use IDs for linked games and accounts. | The user selected ID-only references and availability in detail, without game names or account profile fields. |
| Preserve campaigns and show complete histories. | Task #5 requires consistent detail and retains links after account or game deletion. [User deletion](0006-user-deletion.md#business-rules) keeps the original account IDs. |
| Use the configured instance time zone for effective dates. | Task #5 adopts the instance time zone from #81. |

## Open questions

None for product behavior. The SDD will specify the API and persistence design.
