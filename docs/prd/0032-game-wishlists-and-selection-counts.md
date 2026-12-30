# Game wishlists and selection counts — PRD 0032

- Feature: `game-wishlists-and-selection-counts`
- Status: Approved
- Approved requirements: The user approved draft Git blob `ac47da7071029aa3b649b43f11fd0140fe1184c5`.
- Task: [Unrolld #90 (Vikunja 319)](https://todo.laufin.xyz/tasks/319).
- Story SDD: [Game wishlists and selection counts](../sdd/0043-game-wishlists-and-selection-counts.md) (planned).
- Related PRDs/SDDs: [User profiles](0014-user-profiles.md#business-rules), [profile favorite games](0015-profile-favorite-games.md#business-rules), [game system discovery](0004-game-system-discovery.md#business-rules), and [game system rating summary](0010-game-system-rating-summary.md#business-rules).

## Problem and desired outcome

Users need a list of catalog games they want to play. Separate favorite and wishlist counts show how many users selected each game in each way.

## Users and scenarios

Story ID: `US-0032`.

As a user, I want a wishlist and per-game selection counts so that I can track my interests and see other users' interest.

- A signed-in user adds or removes a game on their wishlist.
- The owner or another permitted reader opens a profile to view its wishlist.
- A catalog reader views the two counts or uses one count to order the results.

## Scope

- Owner changes to one wishlist entry at a time.
- One wishlist on the existing profile, separate from favorites.
- Two counts on the existing active catalog list and detail reads.
- Catalog ordering by either count in either direction.

## Non-goals

- Client interface changes, new profile visibility settings, and wishlist results in user directories.
- Bulk changes, pages in the profile response, and manual changes to the wishlist order.
- Changes to favorite writes, catalog access, or the default catalog order.

## Business rules

1. A signed-in User, Moderator, or Admin can change only their own wishlist. Staff have no exception.
2. An owner can add an active catalog game once. The product rejects repeated additions, removals of absent entries, and changes for missing or soft-deleted games.
3. A wishlist entry and a favorite for the same game are independent. Changing one selection does not change the other.
4. The existing profile visibility rules also apply to the wishlist. Anonymous visitors cannot read it. An owner and other permitted readers see the same list.
5. The profile response contains all visible wishlist entries without pages or a fixed limit. The separate [web tab](0035-mobile-web-frontend.md#acceptance-criteria) uses catalog pages and sorting. An empty wishlist shows no entries.
6. Each entry shows the current catalog name, game reference, and logo reference if available. Show the newest additions first. Use ascending game ID for equal addition times.
7. Soft deletion of a game hides its wishlist entry but keeps the selection. Restoration makes the entry visible again in its original order.
8. A ban hides the profile but keeps its selections. Account deletion removes both favorites and wishlist entries.
9. An active game's favorite count and wishlist count each count distinct users with the applicable saved selection. Selections from banned accounts still count.
10. A user can contribute to both counts for the same game. A count is zero when there are no applicable selections.
11. After a successful addition or removal, the next catalog read reflects the change. A rejected change does not change either count.
12. Active game counts appear in the catalog list and detail. Recovery lists show counts only for active entries. Deleted entries show no counts until restoration.
13. The active catalog supports ascending and descending order by either count. Apply existing search and filters before ordering, and select the page after ordering.
14. Equal counts use ascending game ID. A zero count is a normal sort value. The default catalog order does not change.
15. The product rejects both count sorts for staff recovery lists of deleted games or of both active and deleted games.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0032-AC-01 | A signed-in owner adds an active game to the wishlist, then removes it. | Only the owner's wishlist changes. The favorite selection does not change, even if the owner selected the game in both lists. |
| US-0032-AC-02 | A caller without permission tries to make a change, or an owner requests an invalid change. | The product rejects the request. The wishlist and counts do not change. |
| US-0032-AC-03 | The owner and another permitted signed-in reader view a profile with saved entries or with an empty wishlist. | Both see the same wishlist, with current game details and the specified order. An empty wishlist has no entries. |
| US-0032-AC-04 | An anonymous visitor or another caller without profile access requests the wishlist. | They cannot see it. Staff have no exception. The user directories do not show the wishlist. |
| US-0032-AC-05 | Different users add favorites or wishlist entries for a game. One user selects the game in both lists. | The list and detail show one contribution per user in each applicable count. Each count is zero if it has no contributions. |
| US-0032-AC-06 | An owner adds or removes either selection, or the product rejects a repeated addition. | The next catalog read shows the new value after a successful change. The other count does not change. A repeated addition does not increase the count. |
| US-0032-AC-07 | Staff soft-delete a selected game and later restore it. | The game is absent from wishlists while deleted. Recovery lists show no counts for it. Restoration returns the retained counts and the original wishlist order. |
| US-0032-AC-08 | An account with both selections is banned, the ban ends, or the account is deleted. | The ban hides the profile but does not change either count. The wishlist returns when the profile becomes visible. Deletion removes both contributions. |
| US-0032-AC-09 | A caller combines either count sort with existing active catalog search, filters, and paging. | Results use the selected direction and ascending game ID for ties, including ties at zero. Paging takes place after sorting the matches. |
| US-0032-AC-10 | A caller omits the sort field, or staff select either count sort in a recovery list. | An omitted field uses the existing default order. A recovery list rejects either count sort. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Add a separate wishlist to the existing profile and add two catalog counts. | [Task #90](https://todo.laufin.xyz/tasks/319) defines the wishlist, profile access, count rules, and sorting. |
| Match favorites for list display and rejected changes. | The user selected the [profile favorites rules](0015-profile-favorite-games.md#business-rules). |
| Count retained selections during a ban. | The user selected counts based on saved selections and confirmed removal on account deletion. |
| Limit count sorting to active catalog lists. | The user selected the [rating sort precedent](0010-game-system-rating-summary.md#business-rules) for recovery lists. |

## Open questions

None for product behavior. The SDD will define the API contract, storage, and query design.
