# Profile favorite games — PRD 0015

- Feature: `profile-favorite-games`
- Status: Approved
- Approved requirements: Draft Git blob `d1c4bc7d6cb516fb3659d0484630160d88f5a4da`, approved by the user.
- Previous approval: Draft Git blob `5dc033a17dd9cc26a9e81f610e6a3fba2682bd82` records the approved scope before the user removed paging.
- Related PRDs/SDDs: [Profile favorite games SDD](../sdd/0022-profile-favorite-games.md) (planned); [user profiles](0014-user-profiles.md#business-rules); [game system discovery](0004-game-system-discovery.md#business-rules); [soft delete and restore](0009-soft-delete-and-restore.md#business-rules); [user deletion](0006-user-deletion.md#business-rules).

## Problem and desired outcome

Users need to show which game systems they enjoy. Other users can learn what a person enjoys when they view that person's profile.

## Users and scenarios

Story ID: `US-0015`.

As a user, I want favorite games on my profile so that others can see what I enjoy.

- An owner adds or removes a game system from their favorites.
- An owner views their favorites. Another permitted reader views the same favorites on the owner's profile.
- A reader views a profile with no visible favorites.

## Scope

- An API for an owner to add or remove one favorite at a time.
- One list of all visible favorites on the existing API profile.
- Rules for favorites when an account or game system becomes unavailable.

## Non-goals

- A client interface or changes to ordinary or staff directory results.
- Games that are not in the catalog, changes to catalog access, or a custom favorites order.
- Bulk changes, staff access exceptions, or new profile privacy settings.

## Business rules

1. Only a signed-in User, Moderator, or Admin can add or remove their own favorites. No caller can change another account's favorites.
2. A favorite identifies one active entry in the game system catalog when the owner adds it. Separate catalog entries count as different favorites.
3. An account can have no favorites. There is no fixed limit on the number of favorites an account can save.
4. An owner adds or removes one favorite at a time. An addition cannot create a duplicate. A removal must match a saved favorite.
5. The product rejects an addition or removal for a missing or soft-deleted game system. A rejected change does not change saved favorites.
6. Favorites use the existing profile access rules. An owner and other permitted readers see the same list. Staff have no exception.
7. Each visible favorite shows the current catalog name, the game system reference, and the current logo reference if available. File access does not change.
8. The list shows the most recently added favorites first. Favorites with the same addition time have a stable order while the data stays unchanged.
9. The profile response contains all visible favorites without pages or a size limit. The separate [web tab](0035-mobile-web-frontend.md#acceptance-criteria) uses catalog pages and sorting.
10. The profile shows an empty list when there are no visible favorites.
11. Soft deletion of a game system hides the favorite and keeps the selection. Restoration makes it visible again in its original addition order.
12. A ban hides the profile but keeps its favorites. When the profile is visible again, it shows the favorites that still meet the catalog visibility rules.
13. Account deletion removes the account's favorites.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0015-AC-01 | An owner opens their visible profile, and another permitted reader opens it. | Both see the same favorites for unchanged data. Each favorite shows its current catalog name, game system reference, and logo reference if available. |
| US-0015-AC-02 | A caller cannot view the profile under the existing access rules. | The caller cannot view the favorites. Staff have no exception, and favorites are not available in directory results. |
| US-0015-AC-03 | An owner adds two distinct active catalog entries, then removes one. | Both entries appear after the additions, even if their names match. Only the selected entry disappears after removal. |
| US-0015-AC-04 | A caller without permission tries to change favorites, or an owner requests an invalid change. | The product rejects the change and preserves the list. Invalid changes include duplicate additions, removals of absent favorites, and requests for missing or soft-deleted systems. |
| US-0015-AC-05 | A profile has multiple visible favorites or no visible favorites. | The profile shows all visible favorites in one list, newest added first, with stable ties for unchanged data. It shows an empty list when there are no visible favorites. |
| US-0015-AC-06 | Staff soft-delete a saved game system and later restore it. | While deleted, the favorite does not appear. After restoration, it appears again based on its original addition time. |
| US-0015-AC-07 | A profile is hidden by a ban, the ban ends, or the account is deleted. | No favorites are visible during the ban. They are available again when the profile returns, subject to game system visibility. Account deletion removes the favorites. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Extend the existing profile API without a client interface. | The user selected API-only delivery and access for existing profile readers. See [user profiles](0014-user-profiles.md#business-rules). |
| Use catalog entries and let only the owner make changes. | The user selected additions and removals of one game system at a time. The user selected rejection of repeated changes and changes for unavailable systems. |
| Show a single list without a fixed limit on saved favorites. | The user removed paging and confirmed that the list has no cap. The order remains newest additions first. |
| Show three catalog details. | The user selected the name, game system reference, and optional logo reference. |
| Keep favorites through reversible restrictions and remove them on account deletion. | The user selected hide and restore for game systems, and confirmed that account bans hide favorites and account deletion removes them. See [soft delete and restore](0009-soft-delete-and-restore.md#business-rules) and [user deletion](0006-user-deletion.md#business-rules). |

## Open questions

None for product behavior. The SDD will specify the API contract and storage design.
