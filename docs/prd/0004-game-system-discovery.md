# Game system discovery — PRD 0004

- Feature: `game-system-discovery`
- Status: Approved
- Approved file API revision: Draft Git blob `21ee1ff048928218611245b8693bba3cd78148b1`, approved by the user.
- Approved requirements: Draft Git blob `0343dd2cba72e10d594661de83422c24385e78f1`, approved by the user under REVIEW-01.
- Related PRDs/SDDs: [Discovery SDD](../sdd/0005-game-system-discovery.md), all sections; [Management PRD](0003-game-system-management.md), Business rules; [File uploads PRD](0011-file-uploads.md), Business rules.

## Problem and desired outcome

Users need to find published game systems and editions and inspect their details.
Name search, result order, and pages help users identify and choose catalog entries.
Success means that lookup and discovery satisfy the observable acceptance criteria.

## Users and scenarios

Story ID: `US-GSD`.

As an authenticated user with a recognized role, I want to browse and search game systems and inspect their details.

Recognized roles are Admin, Moderator, and User.
A user can browse a page, search by name, change the order, and inspect one entry.

## Scope

- API-only catalog browsing and name search.
- Detail access for one catalog entry.
- Ordering by name or creation time.
- Page selection, result totals, and page navigation information.
- Invalid query and missing-entry results.

## Non-goals

- Anonymous discovery.
- Search within descriptions or file metadata.
- Full-text search, relevance ranking, or extra filters.
- Deleted-entry lists and restoration.
- Ratings, reviews, favorites, uploads, and session links.
- Changes to catalog management rules.
- User interfaces, interface terminology, empty-result presentation, and product-usage analytics.
- Frozen totals or page membership during concurrent catalog changes.
- Universal matching and ordering equivalence across languages.

## Business rules

1. Every authenticated Admin, Moderator, and User can browse, search, and inspect entries.
2. A person without valid authentication or a recognized role cannot use catalog discovery.
3. Each result provides the entry reference, name, optional description, and creation time.
4. Name search uses lowercase substring comparison.
5. An omitted, empty, or whitespace-only search does not restrict results.
6. A nonblank search retains its spaces.
7. The product does not search other fields.
8. The default order is name ascending.
9. An explicit order can use name or creation time, ascending or descending.
10. Without a selected order field, the product uses the complete default order.
11. Equal primary values use a stable secondary order for an unchanged catalog.
12. The default page is 1, and the default page size is 20.
13. Page numbers start at 1. Page sizes range from 1 through 100.
14. Result totals count all matching entries before page selection.
15. An empty or beyond-last page returns no entries and keeps the matching total from the count read.
16. Zero matches in the count read produce zero total pages.
17. A next page exists when the requested page number is below the total page count.
18. Previous-page information depends only on whether the requested page number exceeds 1.
19. A missing individual entry produces a missing-entry result.
20. Unsupported ordering and invalid page requests produce validation failures.
21. Concurrent changes can alter totals, page entries, and later pages. Lists do not promise a shared data snapshot.
22. Search and ordering do not promise universal case equivalence across languages.
23. Text containing a null character and invalid order directions fail validation.
24. Catalog lists and detail provide optional logo and artwork IDs. Only detail lists the PDF attachments, as specified in the [file uploads PRD](0011-file-uploads.md).

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-GSD-AC-01 | An authenticated Admin, Moderator, or User browses, searches, or inspects an entry. | Each recognized role can use discovery. |
| US-GSD-AC-02 | A person lacks valid authentication or an authenticated user lacks a recognized role. | The person cannot browse, search, or inspect catalog entries. |
| US-GSD-AC-03 | A user browses or searches the catalog. | Each result supplies the entry reference, name, optional description, creation time, and optional logo and artwork IDs. It does not include PDF metadata. |
| US-GSD-AC-04 | A user supplies a name search or leaves it blank. | Nonblank search uses lowercase substring comparison and retains spaces. Omitted, empty, and whitespace-only searches do not restrict results. |
| US-GSD-AC-05 | A user requests an existing individual entry. | The user receives the list fields and the PDF attachment list. The [file uploads PRD](0011-file-uploads.md) defines the metadata and access rules. |
| US-GSD-AC-06 | A user requests an individual entry that does not exist. | The product reports that the entry is missing. |
| US-GSD-AC-07 | A user selects name or creation-time ordering, or omits the order field. | Explicit ordering supports both directions. An omitted field uses name ascending. Equal primary values retain a stable secondary order for an unchanged catalog. |
| US-GSD-AC-08 | A user omits page controls or selects valid page controls. | Defaults are page 1 and 20 entries. The product returns the selected page and page size. Valid sizes range from 1 through 100. |
| US-GSD-AC-09 | A query has matching entries, no matches, or a page beyond the last page. | Totals describe the count read. Empty pages retain those totals. Navigation follows the page-number rules. Zero counted matches produce zero total pages. |
| US-GSD-AC-10 | A user selects unsupported ordering or an invalid page request. | The query fails validation instead of silently replacing the invalid selection. |
| US-GSD-AC-11 | Concurrent catalog changes occur between list reads or page requests. | Totals and entries can differ between reads. Page membership can change. Stable ordering applies only to unchanged data. |
| US-GSD-AC-12 | A query contains a null character or an invalid order direction. | The query fails validation. A blank order field does not excuse an invalid direction. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| One discovery story covers browse, name search, detail, sort, and page behavior. | The user confirmed this grouping. |
| Discovery serves every recognized authenticated role. | [Review register](../specification-review.md#confirmed-answers), DEC-22 and CAT-01 preserve read access. |
| Success uses observable criteria. Interfaces and analytics remain excluded. | Review register, DEC-25–DEC-26 and CAT-04–CAT-06. |
| Lists permit concurrent changes without a shared snapshot. | Review register, DEC-45 and TECH-07. |
| Existing lowercase substring and spacing semantics remain. | Review register, DEC-46 and TECH-08. Provider-specific details belong in the Discovery SDD. |
| Invalid enums and null characters fail validation. | Review register, DEC-47 and TECH-09. |
| Management remains a separate story. | The user grouped creation, changes, and permanent deletion in the Management PRD. |
| Show picture IDs and put PDF metadata on detail only. | The user selected this response contract in the [file uploads PRD](0011-file-uploads.md). |

## Open questions

No catalog policy question remains open in the review register.
The user approved this question-free document under REVIEW-01.
Document approval does not authorize implementation or deployment.
