# Game system management — PRD 0003

- Feature: `game-system-management`
- Status: Approved
- Approved requirements: Draft Git blob `f4a2af91c0cab3bf36374a82ccb58260660a35ca`, approved by the user under REVIEW-01.
- Related PRDs/SDDs: [Management SDD](../sdd/0004-game-system-management.md), all sections; [Discovery PRD](0004-game-system-discovery.md), Business rules.

## Problem and desired outcome

Users need a maintained catalog to identify and choose published game systems and editions.
Admins and Moderators add entries and correct their details.
Only an Admin can permanently remove an entry.
Success means that authorized creation, correction, lookup, and discovery satisfy their acceptance criteria.

## Users and scenarios

Story ID: `US-GSM`.

As an authenticated Admin or Moderator, I want to create catalog entries and replace their details.

Recognized roles are Admin, Moderator, and User.
Admins and Moderators maintain any entry, without an ownership restriction.
Ordinary Users retain discovery access but cannot create or change entries.

## Scope

- One API-only story covers creation, full replacement of editable details, and permanent deletion by an Admin.
- Editable details comprise the name, description, and cover image reference.
- The product records the creation time and preserves it during changes.
- Authorized callers receive success results or failures for invalid input and missing entries.
- Staff maintain published systems and their editions and avoid accidental duplicates.

## Non-goals

- Soft deletion, deleted-entry lists, and restoration.
- Unique catalog names or automatic duplicate prevention.
- Separate reporting, resolution, or automatic merge mechanisms.
- Automatic publication classification or a publication approval queue.
- Cover image address validation or image uploads.
- Session links, campaigns, ratings, reviews, and favorites.
- Anonymous catalog management.
- User interfaces, interface terminology, and product-usage analytics.
- Version checks or rejection of stale edits or deletes.

## Business rules

1. Only authenticated Admins and Moderators can create entries or change any entry.
2. Users without valid authentication cannot manage entries.
3. Authenticated users without a recognized role cannot manage entries.
4. Each creation and change requires a name that contains a non-whitespace character.
5. The name limit is 200 characters.
6. The optional description limit is 2000 characters.
7. The optional cover image reference limit is 500 characters.
8. A change replaces all editable details.
9. Omitted optional details become absent after a change.
10. A change preserves the entry reference and creation time.
11. Only an authenticated Admin can delete an entry. Deletion permanently removes the entry from the catalog.
12. A missing entry causes a change or deletion to fail.
13. Different entries can have the same name.
14. The product does not check the address format of a cover image reference.
15. Staff include published systems and their editions only. They exclude variants and homebrew.
16. Admins and Moderators correct entries and avoid accidental duplicates. Duplicate names remain accepted.
17. Content eligibility is a staff responsibility, not an automatic classification result.
18. Later writes can overwrite earlier edits. Changes replace details rather than merge them.
19. Text containing a null character fails validation before the product stores it.
20. Ordinary Users cannot create or change entries.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-GSM-AC-01 | An authenticated Admin or Moderator creates or changes an entry. | Both roles can perform the operation. Entry ownership does not restrict access. |
| US-GSM-AC-02 | A person lacks valid authentication or an authenticated user lacks a recognized role. | The person cannot create, change, or delete catalog entries. |
| US-GSM-AC-03 | An authorized staff member creates an entry with valid details. | The catalog contains a distinct entry with the supplied details and a recorded creation time. Omitted optional details remain absent. |
| US-GSM-AC-04 | A creation or change has a missing, empty, or whitespace-only name, or exceeds a field limit. | The request fails validation. Limits are 200 name characters, 2000 description characters, and 500 cover image reference characters. |
| US-GSM-AC-05 | An authorized staff member changes an existing entry with valid details. | All editable details take the supplied values. Omitted optional details become absent. The entry reference and creation time remain unchanged. |
| US-GSM-AC-06 | An authorized staff member changes an entry that does not exist. | The change fails because the entry is missing. |
| US-GSM-AC-07 | An authenticated Admin deletes an existing entry. | The product permanently removes the entry. Normal catalog browsing and detail access no longer return it. |
| US-GSM-AC-08 | An authenticated Admin requests deletion of an entry that does not exist. | The deletion fails because the entry is missing. |
| US-GSM-AC-09 | An authorized staff member creates or changes an entry with another entry's name. | The product does not reject the request because the name already exists. |
| US-GSM-AC-10 | A cover image reference meets the length limit but does not have an address format. | The product does not reject the request because of its address format. |
| US-GSM-AC-11 | An authenticated Moderator or User without the Admin role requests deletion. | The product denies the request and does not remove the entry. |
| US-GSM-AC-12 | Staff submit an older copy after another completed edit. | The product accepts valid replacement details without a version check. Those details can overwrite the earlier edit. |
| US-GSM-AC-13 | Staff select and maintain catalog content. | Staff include published systems and editions, exclude variants and homebrew, and avoid accidental duplicates. No automatic classifier is required. |
| US-GSM-AC-14 | A creation or change contains a null character in any editable text field. | The request fails validation before storage. Existing entries remain unchanged. |
| US-GSM-AC-15 | An authenticated User without Admin or Moderator membership requests creation or change. | The product denies the request. Catalog data remains unchanged, and authorized discovery remains available. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| One management story covers creation, changes, and physical deletion. | The user confirmed this grouping. Permanent deletion remains unchanged under CAT-01. |
| Only Admin and Moderator can create or edit entries. | [Review register](../specification-review.md#confirmed-answers), DEC-22 and CAT-01. This replaces earlier all-role write permission. |
| Staff maintain published systems and editions without a duplicate workflow. | Review register, DEC-23–DEC-24 and CAT-02–CAT-03. |
| Success uses observable acceptance criteria, without analytics or interface development. | Review register, DEC-25–DEC-26 and CAT-04–CAT-06. |
| Updates replace editable details and accept overwrites without version checks. | Review register, DEC-44 and TECH-06. |
| Invalid text and overlong mapped fields fail validation before storage. | Review register, DEC-47 and TECH-09. Cover-address format validation remains excluded. |
| Discovery remains a separate story. | The user separated browse, name search, detail, sort, and page behavior. |

## Open questions

No catalog policy question remains open in the review register.
The user approved this question-free document under REVIEW-01.
Document approval does not authorize implementation or deployment.
