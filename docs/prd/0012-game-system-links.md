# Game system links — PRD 0012

- Feature: `game-system-links`
- Status: Approved; URL validation follows the user's explicit PR35 follow-up instruction.
- Approval source: The user selected standard `[Url]` behavior and approved this follow-up. Unchanged requirements retain the approval recorded for Draft Git blob `179f9f42c53b3a26dbea7e7e19814138ad24d067`.
- Related PRDs/SDDs: [Links SDD](../sdd/0019-game-system-links.md); [catalog management](0003-game-system-management.md#business-rules); [discovery](0004-game-system-discovery.md#business-rules); [soft delete and restore](0009-soft-delete-and-restore.md#business-rules); [rating summary](0010-game-system-rating-summary.md#business-rules); [file uploads](0011-file-uploads.md#business-rules).

## Problem and desired outcome

Users need reference links and enough description space to learn about a game system.
Staff need to save these details with the catalog entry.
Users must receive the same valid text when they read the entry.

## Users and scenarios

Story ID: `US-0012`.

As a user, I want reference links and sufficient description space so that I can learn about a game system.

- An Admin or Moderator creates an entry with a description and optional reference links.
- Staff replace all links or clear them during an edit.
- A signed-in user reads links in catalog lists and details.
- Staff recover a deleted entry with its previous links.

## Scope

- Increase the optional game-system description limit to 5000 characters.
- Add zero or more named URLs to each game system.
- Preserve links through creation, editing, discovery, soft deletion, and restoration.
- Keep existing catalog access and overwrite rules.

## Non-goals

- Separate actions for individual links, link ordering, or reordering.
- Shared link ownership, additional link details, or a link-count limit.
- Automatic visits to external addresses or checks that a resource remains available.
- Changes to uploaded files, ratings, search, sorting, pagination, or access rules.
- User interfaces, version checks, or a new concurrent-edit policy.

## Business rules

1. A description remains optional. Its maximum length is 5000 characters for creation and editing.
2. Text lengths use the catalog's existing character-count rule.
3. Each link contains only a name and a URL.
4. A link name is required and has a maximum length of 200 characters.
5. A link URL is required and has a maximum length of 2000 characters.
6. The URL must pass the standard .NET `[Url]` attribute. It accepts HTTP, HTTPS, and FTP prefixes. It does not require a host or full URI syntax validation.
7. Neither link field can be null, empty, whitespace-only, contain NUL, or exceed its length limit.
8. A link collection cannot contain a null item.
9. The product preserves exact valid names, URLs, and descriptions. It does not trim or normalize them.
10. Creation with omitted links, null links, or an empty collection produces an entry without links.
11. An edit replaces the entire link collection. A nonempty collection replaces every previous link.
12. An edit with omitted links, null links, or an empty collection clears every previous link.
13. Invalid creation or editing leaves saved catalog data unchanged. The product does not apply a valid part of an invalid request.
14. Admins and Moderators can create or change entries. All recognized signed-in roles retain normal discovery access.
15. Normal lists and detail reads return the visible entry's links. Existing name and rating ordering do not change those links.
16. Soft deletion retains links but hides the entry from normal use. Authorized staff recovery lists retain the links.
17. Restoration returns the same entry and links to normal discovery.
18. Existing entries start without links after the upgrade. Their other details, uploaded files, and ratings remain unchanged.
19. Editing links preserves the entry reference, creation time, and uploaded files. Existing overwrite behavior remains unchanged.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0012-AC-01 | Staff create or edit an entry with a valid description of 5000 characters. | The operation succeeds and preserves the exact description. |
| US-0012-AC-02 | Staff create or edit an entry with a description of 5001 characters. | Validation fails. No entry is added or changed. |
| US-0012-AC-03 | Staff create an entry with zero, one, or multiple valid links. | The entry contains the supplied links. Omitted, null, and empty collections each produce no links. |
| US-0012-AC-04 | Staff edit an entry that already has links and supply a nonempty collection. | Only the supplied links remain. The entry reference, creation time, and uploaded files remain unchanged. |
| US-0012-AC-05 | Staff edit an entry that already has links and omit links, supply null, or supply an empty collection. | Each form clears the entire collection. A later read returns no links. |
| US-0012-AC-06 | Creation or editing contains an invalid link field or a null link item. | Validation fails without adding or changing catalog data. This includes missing, blank, NUL, overlong, relative, and unsupported-prefix values. FTP and prefix-based values accepted by `[Url]` are valid. |
| US-0012-AC-07 | A permitted user reads a saved entry through detail, normal lists, or rating-sorted lists. | Links preserve exact valid text. Each link provides only its name and URL. No link order is promised. |
| US-0012-AC-08 | A caller uses catalog operations with or without the required access. | Existing access rules remain unchanged. Denied writes change no data, and links grant no additional access. |
| US-0012-AC-09 | Staff soft-delete an entry with links, read the recovery list, and restore the entry. | Normal discovery hides the deleted entry. Permitted recovery retains its links. Restoration makes those links visible again. |
| US-0012-AC-10 | Existing catalog data is upgraded. | Existing entries have no links. Their descriptions, identities, creation times, deletion states, uploaded files, and ratings remain unchanged. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Use 5000 description characters and multiple named links. | User-confirmed task #72 requirements. This replaces the earlier 2000-character description limit in [catalog management](0003-game-system-management.md#business-rules). |
| Require bounded names and standard `[Url]` validation, and preserve valid text. | The user's explicit PR35 follow-up instruction replaces the earlier HTTP(S), host, and URI syntax restrictions. |
| Clear links for omitted, null, and empty edit inputs. | The user's final task #72 decision adopts full replacement, consistent with [catalog management](0003-game-system-management.md#business-rules). |
| Keep existing access, deletion, ratings, and file behavior. | User-confirmed task #72 scope; [discovery](0004-game-system-discovery.md#business-rules), [soft deletion](0009-soft-delete-and-restore.md#business-rules), [ratings](0010-game-system-rating-summary.md#business-rules), and [files](0011-file-uploads.md#business-rules). |
| Keep links simple and optional. | The user excluded individual-link actions, ordering, shared ownership, additional details, and a collection-count limit. |

## Open questions

None.
