# Personal yearly play recap — PRD 0034

- Feature: `personal-yearly-play-recap`
- Status: Approved baseline with user-confirmed catalog, review, and web viewer revisions.
- Approved baseline: The user approved draft Git blob `cca12a16a9161009b98adf213f239c0fab18f4a5`.
- Catalog and review revision: The user selected existing records only, with no backfill or new history capture.
- Task: [Unrolld #80 (Vikunja 309)](https://todo.laufin.xyz/tasks/309).
- Story SDD: [Personal yearly play recap](../sdd/0045-personal-yearly-play-recap.md).
- Related PRDs: [Instance time zone](0019-instance-time-zone.md), [campaign sessions](0027-campaign-sessions.md), [session accounting](0028-automatic-campaign-session-accounting.md), [session cancellation](0030-campaign-session-cancellation.md), [profile statistics](0031-profile-statistics.md), [profile favorites](0015-profile-favorite-games.md), [wishlists](0032-game-wishlists-and-selection-counts.md), [reviews](0008-game-system-ratings-and-reviews.md), [notifications](0018-notifications.md), and [user deletion](0006-user-deletion.md).

## Problem and desired outcome

Users need a private annual summary of their recorded play, shared sessions, catalog interests, and reviews. An annual issue preserves its reporting dates and results. It is separate from the all-time profile statistics.

## Users and scenarios

Story ID: `US-0034`.

As a user, I want to read my yearly recap so that I can review my play activity, shared sessions, and catalog interests.

- A user receives an in-app notification when their issue is available.
- A user with no activity receives an issue with no credited play.
- A user reads an older issue or receives a missed issue after the application starts again.

## Scope

- Annual issue generation, catch-up, and private access to stored results.
- Play activity, session roles, shared play, play frequency, catalog additions, and review creation.
- One in-app notification for each new recap.
- A private recap list and viewer in the web application. Use the user-selected `recaps-v3` design.

## Non-goals

- Changes to all-time profile statistics or to the campaign-history foundation.
- Session times, measured or estimated hours, campaign completion or conversion metrics, and extra streak types.
- Comparisons with other users, percentiles, independent verification, or manual confirmation of regular sessions.
- Backfill, new catalog or review history, event sourcing, a reporting platform, and recalculation after publication.
- Push or email delivery and public sharing links.

## Business rules

### Annual schedule and eligibility

- The December 30, 2026 rollout waits until December 3, 2027 to release its first recap. Do not create a 2026 issue.
- If an instance first enables the feature in 2027 or later, use its rollout year for the first issue. Do not create earlier issues.
- Plan each release for the first Friday in December in the instance time zone. If the first issue is due when the feature starts, generate it without changing its reporting dates.
- Include the reporting start date and exclude the reporting end date. End each issue's period on its planned release date.
- Start the first period on December 1 of the preceding year. Start each later period on the previous issue's planned end date.
- Generate missed issues automatically when the application is available again. An incomplete run is not a new first issue. Do not move a period boundary when a run is late.
- Create an issue for each account registered before the period end, if the account is not deleted at generation. Include eligible accounts with no activity. A late run does not make later registrations eligible.

### Play credit and rankings

- Apply the existing credited-session rules. Use recorded session dates, not session creation dates. Use the corrected records available at generation.
- Undated, cancelled, and lifecycle-excluded sessions give no credit. Sessions dated today or later in the instance time zone give no credit.
- Give a participant credit only when a participation period covers the session date and the participant is not absent. Current membership does not replace historical attendance.
- Count each credited session once. Count each catalog game and campaign with credit once. Both campaign modes qualify. Mode changes do not make a second campaign.
- Rank catalog games and campaigns by credited session count. Combine session counts from all campaigns for the same catalog game.
- Use the master for the session date to split credited sessions into master and player totals. Each session contributes to exactly one role total. A later master change does not reassign earlier sessions.
- Count distinct other users who share at least one credited session with the owner. Rank co-players by the number of shared credited sessions. Include masters in both results.
- A shared session requires credit for both users. Rank historical masters by shared credited sessions in which the owner was a player. A departure and return do not remove earlier shared credit.
- Rank tags by the number of distinct credited catalog games with each tag at generation. A game contributes once to each tag, regardless of campaigns, session count, or role.
- Equal counts share a position. The next distinct count uses the next position. Show up to three positions per ranking, or five for tags. Include all entries tied at the last position.

### Calendar activity

- Show counts for every calendar month that overlaps the period, including months with no credit. Identify each month by its year and month.
- Show every month tied for the highest positive count. If no session qualifies, show no most-active month.
- Count months with at least one credited session. Calculate the average sessions per week over the full reporting period, including time without credit.
- Use calendar days to account for partial weeks in the average. Use Monday through Sunday for the longest consecutive-week streak.
- A week with no credited session breaks the streak. Include partial boundary weeks if they contain qualifying credit. Do not split the streak at January 1.

### Catalog additions and reviews

- Count distinct games in the user's favorites and wishlist at generation, if the current entry was added during the period. Keep the two counters independent.
- Do not count removals. If a user removes and adds a game again, use the date of the current entry.
- Count reviews created during the period that still exist at generation. An edit does not count as a creation. A deleted review does not count.
- Use the stored addition and creation dates in the instance time zone. Apply the same reporting period as for play credit.
- Use the records already available at generation. Do not copy earlier records or record new activity history for recaps.

### Delivery, retention, and access

- Store the issue year, the reporting dates, and the result for each eligible user. Later source corrections do not change a published result.
- Save the recap and its in-app notification together. If the save fails, neither becomes available.
- The notification identifies the saved recap and issue year. A repeat or an interrupted run does not create a duplicate for the same user and issue year.
- A signed-in user can query only their own stored issues. Use the shared pagination contract and show newer years first by default. Issue year is the only additional filter.
- Reading stored issues does not calculate results or trigger generation.
- On account deletion, remove the owner's recaps. Keep historical participation credit in other owners' results. Apply the existing notification cleanup rules.

### Web recap list and viewer

- Show the list on the signed-in user's own Statistics tab. Place it immediately to the right of the statistics on wide screens and below the statistics on phones. Do not show the list on another profile.
- Open an issue from the list or its recap-ready notification. Return to the page that opened the viewer.
- Show all 19 metrics in the v3 viewer. Keep tied entries and distinguish months by year. Use real issue data. Do not show sample issues or sample results.
- Let users change cards with buttons, arrow keys, or a swipe. Show a plain card counter with no action. Use a back arrow with no visible text. Let users save the current card as a branded PNG. The application does not publish the image.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0034-AC-01 | An instance enables recaps for the December 30, 2026 rollout. | No 2026 issue exists. The first issue is due on December 3, 2027, in the instance time zone. Its period starts on December 1, 2026, and excludes December 3, 2027. |
| US-0034-AC-02 | A later run is delayed, missed, or interrupted. | The application generates missing recaps upon recovery. Later periods start at the preceding planned end date. Repeated or late runs do not shift dates or duplicate results. |
| US-0034-AC-03 | Accounts include a user with no activity, a later registration, and a deleted account. | The eligible user with no activity gets a recap with zero play counts. An account registered at or after the period end or deleted before generation does not get the issue. |
| US-0034-AC-04 | Credited sessions span play dates on both period boundaries, several campaigns for one game, and a campaign mode change. | Count the start date, not the end date. Count each session once and each credited game and campaign once. Rank games across their campaigns. |
| US-0034-AC-05 | Records include undated, current-day, future, cancelled, and lifecycle-excluded sessions, plus an absence and a participation gap. | Apply existing play credit rules and the corrected session dates available at generation. Ineligible or absent participants get no credit. |
| US-0034-AC-06 | A master transfer, absence, departure, or return changes who receives credit on different dates. | Use historical master and attendance credit. The two role totals sum to the session total. Shared counts and ranks require credit for both users. |
| US-0034-AC-07 | Qualifying games repeat across campaigns and share tags. Some rankings include tied counts. | Each game contributes once to each tag. In every ranking, ties share one position and do not skip the next position. Keep all ties at the ranking limit. |
| US-0034-AC-08 | Monthly activity includes two Decembers, a most-active tie, empty months, and a streak across New Year. | Distinguish the Decembers. Return both highest positive months, count active months, and include the entire period in the weekly average. A qualifying streak crosses New Year. |
| US-0034-AC-09 | Sessions occur in partial boundary weeks and on dates outside the reporting period. | Only credited dates in the period can extend the streak. If there is no credit, there is no most-active month and the streak and average are zero. |
| US-0034-AC-10 | A user removes or adds a game again before generation. | Count only current entries added in the period. An entry can count once in each list. Do not report removal totals. |
| US-0034-AC-11 | A user edits or deletes a review before generation. | Count only reviews that still exist and were created in the period. An edit does not change which period the creation belongs to. |
| US-0034-AC-12 | A generation attempt fails while saving a user, then runs again. | The failed save leaves neither result nor notification for that user. A successful retry creates exactly one of each. Existing issues and notifications are not duplicated. |
| US-0034-AC-13 | A user queries recaps across multiple issues. Source data changes after publication. | The user receives only their own stored results, newest first by default, with shared pagination and an optional year filter. Corrections do not change results or trigger generation on read. |
| US-0034-AC-14 | An account with a recap and a recap notification is deleted. | The private recap and notification are removed. Other owners keep their historical credit. |
| US-0034-AC-15 | An instance first enables recaps in 2027 or later. | Its first issue uses the rollout year. If that issue is already due, generation starts after startup without changing the reporting dates. |
| US-0034-AC-16 | The user opens their Statistics tab on a wide screen or a phone. | Their recaps appear to the right or below, respectively. An empty list explains that no recap is available. Another profile has no recap list. |
| US-0034-AC-17 | The user opens an issue from Statistics or Notifications. | The viewer shows the stored results in v3 cards. The user can navigate and save a card, and return to the entry page with the back arrow. The card counter does not respond to input. An unavailable issue has no demo result. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Generate immutable, owner-only issues with planned December boundaries, catch-up, thematic metrics, and in-app delivery. | [Task #80](https://todo.laufin.xyz/tasks/309). |
| Release the first recap in December 2027 for the December 30, 2026 rollout. | The user confirmed that this rollout waits for next December and does not produce a 2026 issue. |
| Use the rollout year for later deployments. Exclude registrations at or after the scheduled period end. | The user selected the rollout year and the planned eligibility cutoff during the PRD review. |
| Count only existing wishlist entries, favorites, and reviews at generation. Do not backfill, add history capture, or report removal counts. | The user selected existing records only. This replaces the earlier history decision. |
| Use consecutive ranking positions, show no most-active month for zero play, and remove the owner's recaps on deletion. | The user selected these rules during the PRD review. Recap-only activity records are no longer in scope. |
| Use the v3 design for the viewer and place the list beside Statistics or below it on mobile. | The user selected the `recaps-v3` handoff and the responsive profile placement. |
| Share play credit, role attribution, and the instance calendar with existing behavior. | [PRD 0019](0019-instance-time-zone.md), [PRD 0028](0028-automatic-campaign-session-accounting.md), and [PRD 0031](0031-profile-statistics.md). |

## Open questions

None for the PRD. The SDD must specify stored metrics, issue progress, and the read and notification contracts.
