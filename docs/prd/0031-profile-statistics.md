# Profile statistics — PRD 0031

- Feature: `profile-statistics`
- Status: Approved
- Approved requirements: The user approved draft Git blob `d7a8bd4ad02aec6f70ab10046b478d4a305ee29a`.
- Task: [Unrolld #63 (Vikunja 289)](https://todo.laufin.xyz/tasks/289).
- Story SDD: [Profile statistics](../sdd/0042-profile-statistics.md).
- Related PRDs: [User profiles](0014-user-profiles.md#business-rules), [campaign creation and discovery](0021-campaign-creation-and-discovery.md#business-rules), [campaign participation](0023-campaign-participation-and-master-transfer.md#business-rules), [campaign invitations](0024-campaign-invitations.md#business-rules), [campaign sessions](0027-campaign-sessions.md#session-reads-and-states), [session accounting](0028-automatic-campaign-session-accounting.md#held-status-and-attendance), [mode conversion](0029-oneshot-to-recurring-conversion.md#business-rules), and [session cancellation](0030-campaign-session-cancellation.md#effects-of-reversal).

## Problem and desired outcome

Users need an all-time summary of their recorded play. A profile reader can see how many catalog games and campaigns the user played. The reader can see separate session counts for the master and player roles.

## Users and scenarios

Story ID: `US-0031`.

As a user, I want to see play statistics on my profile and on other visible profiles so that I can learn about recorded play activity.

- A user views their own statistics or those of another visible profile.
- A reader views a profile with no credited sessions.
- A reader views the totals again after a session or attendance correction.

## Scope

- Four all-time counters for a visible profile: distinct catalog games, distinct campaigns, master sessions, and player sessions.
- Credited sessions in both oneshot and recurring campaigns.

## Non-goals

- A combined session count, period selectors, date ranges, rankings, extra metrics, and the [personal yearly recap](https://todo.laufin.xyz/tasks/309).
- Session start times, duration or hours-played estimates, availability, free slots, and calendar management.
- Manual confirmation of regular sessions or independent verification of user-maintained records.
- Changes to profile visibility, session recording, or correction permissions.

## Business rules

1. Use the existing profile visibility rules. The owner and other permitted signed-in users see the same totals. Anonymous callers have no access. Staff have no exception for unavailable profiles.
2. Count a session only when the profile owner receives attendance credit under PRD 0028. The session must have a recorded date before today in the instance time zone. It must be eligible under the campaign lifecycle rules and must not be cancelled. The current campaign status does not change earlier credit on its own.
3. The session date must be in a participation period for the profile owner, including its first and last dates. Do not count dates outside all participation periods. An absence removes credit only for the selected participant.
4. A credited session adds one to exactly one role total. Use the master assignment for the session date. If the profile owner was not the assigned master, count the session as a player session. A later transfer does not change earlier role credit.
5. Count each catalog game and each campaign once if it has at least one credited session. Multiple campaigns for the same game count as one game. The same campaign still counts once after a return or a mode conversion. A soft-deleted catalog game still counts.
6. The totals reflect current attendance, cancellations, dates, and session removals. If there are no credited sessions, all four counters show zero.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0031-AC-01 | The owner or another permitted signed-in caller views a visible profile. | Both see the same four counters. Anonymous callers cannot see them. A missing, deleted, or currently banned profile provides no statistics, including to staff. |
| US-0031-AC-02 | A profile has no credited sessions. | All four counters are zero. |
| US-0031-AC-03 | A participant attends sessions in multiple campaigns for one game, including a campaign that changes mode. The catalog game is later soft-deleted. | Each campaign counts once. The game counts once before and after soft deletion. |
| US-0031-AC-04 | A participant attends sessions before and after a master transfer. | The master for each session date gets master credit if eligible for attendance. Any other credited participant gets player credit. A session cannot count for both roles for the same participant. The profile shows no combined session count. |
| US-0031-AC-05 | The records include an undated session, sessions dated today or later, cancelled sessions, and sessions inside or on the boundaries of inactive periods. | Only eligible uncancelled sessions before today can give credit. Apply the existing historical lifecycle rules even after resumption or reactivation. |
| US-0031-AC-06 | A participant accepts an invitation, leaves, and later returns. | Sessions on the first and last dates of each period can count. Sessions before acceptance, after departure, or in a gap do not count. Earlier valid credit remains, and the same campaign does not count twice. |
| US-0031-AC-07 | An authorized correction marks or clears an absence, changes a date, cancels or restores a session, or removes a session. | The next read reflects the corrected credit in each affected counter. An absence does not change the other participants' credit. A game or campaign stops counting if no credited sessions remain for it. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Use the existing profile visibility rules. | [Task #63](https://todo.laufin.xyz/tasks/289) and [PRD 0014](0014-user-profiles.md#business-rules). |
| Show two session role counts and no combined session count. Keep the distinct game and campaign counts. | The user removed the combined session count from the original metrics in task #63. |
| Use held-session status, participation periods, session-date master attribution, and current corrections. | [Task #63](https://todo.laufin.xyz/tasks/289), [PRD 0027](0027-campaign-sessions.md#session-reads-and-states), [PRD 0028](0028-automatic-campaign-session-accounting.md#held-status-and-attendance), and [PRD 0030](0030-campaign-session-cancellation.md#effects-of-reversal). |
| Keep game and campaign identity for historical credit. | The user confirmed that a soft-deleted game still counts. [PRD 0021](0021-campaign-creation-and-discovery.md#acceptance-criteria) keeps the game reference. [PRD 0029](0029-oneshot-to-recurring-conversion.md#business-rules) keeps the campaign through conversion. |

## Open questions

None.
