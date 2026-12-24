# Game system links — SDD 0019

- Feature: `game-system-links`
- Status: Approved
- Approved design: Draft Git blob `836692bba327ba20d80606b816bf59b0645bc9f1`, approved by the user.
- PRD: [Game system links](../prd/0012-game-system-links.md).
- PRD source revision: Git blob `cb0815b17c9f6fac54889d1e0335603d9545c1c9`, which records approval of Draft blob `179f9f42c53b3a26dbea7e7e19814138ad24d067`.
- Codebase inspected at: `8ed3a21c269c00caae70c7f827ded2da6841bb22`, with the uncommitted task #72 candidate changes.
- Related PRDs/SDDs: [Project standards](0001-project-standards.md#components-and-data); [management](0004-game-system-management.md#write-behavior); [discovery](0005-game-system-discovery.md#contracts-and-access-control); [shared lists](0009-shared-list-queries.md); [soft delete](0015-shared-soft-delete.md); [rating summary](0017-game-system-rating-summary.md); [file uploads](0018-file-uploads.md).

## Context and constraints

This design defines the task #72 target and records the current uncommitted implementation separately.

The 5000-character description limit replaces the older limit in SDD 0004 and SDD 0005.
Their older cover-reference and permanent-deletion descriptions do not replace the newer file and soft-delete contracts.
Keep the current stored-file fields, rating projection, access rules, and catalog overwrite behavior.
Follow the [shared standards](0001-project-standards.md), rather than adding a repository layer, dependency, serializer converter, or concurrency coordinator.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use 5000 UTF-16 code units for descriptions. | This retains the existing .NET string-length convention and matches request limits with storage. | User-confirmed task #72 limit and length convention. |
| Store links in a separate required one-to-many relationship. | Internal keys support persistence without adding public link identity or ordering. | User-confirmed separate entity and table, with technical GUID keys permitted. |
| Use complete replacement on PUT. | Omitted, null, and empty inputs all clear links. No presence tracking is needed. | The user's final task #72 replacement decision. |
| Apply nested validation locally at both boundaries. | This reuses DataAnnotations without changing validation for unrelated requests. | User-confirmed validation before persistence or tracked mutation; [standards](0001-project-standards.md#models-and-mapping). |
| Load links with the existing catalog projection. | Explicit mapping serves list, detail, and recovery responses without per-entry link queries. | User-confirmed read scope; [rating projection](0017-game-system-rating-summary.md#catalog-queries). |
| Match the parent's named soft-delete filter on links. | Required navigation queries retain consistent visibility without EF warning 10622. | User-confirmed filter requirement; [shared soft delete](0015-shared-soft-delete.md#reads). |

## Components and data

### Target model and request types

| Component | Design |
|---|---|
| `GameSystem.Description` | Optional string with `[MaxLength(5000)]`. |
| `GameSystem.Links` | Collection of `GameSystemLink` children, initially empty. No count cap or ordinal. |
| `GameSystemLink` | Internal `Guid Id`, required `Guid GameSystemId`, required parent navigation, `Name`, and `Url`. |
| `GameSystemLinkConfiguration` | Required name up to 200, required URL up to 2000, parent FK, and FK index. |
| `CreateGameSystemRequest`, `UpdateGameSystemRequest` | Description maximum 5000; nullable `IReadOnlyList<GameSystemLinkRequest?>` with local collection validation. |
| `GameSystemLinkRequest`, `GameSystemLinkResponse` | Only `Name` and `Url` are public link data. No internal key, owner, ordinal, or other metadata is returned. |
| `GameSystemResponse` | Non-null `Links` array, empty when no links exist. Detail and recovery responses inherit it. |

Measure request lengths with the existing .NET string-length rule: UTF-16 code units, not Unicode scalar values.
Map valid text without trimming, casing changes, URL normalization, or truncation.
Do not add per-link routes or accept an existing link ID for ownership assignment.

### Validation before mutation

`GameSystemLinkRequest` uses `[Required]`, `[MaxLength]`, and `NoNullByte` on both fields.
Its `IValidatableObject.Validate` requires an absolute URI, an HTTP or HTTPS scheme, a host, and a well-formed original string.
Parse only to validate. Save the submitted URL string, not the parsed URI's normalized representation.

Apply `GameSystemLinksAttribute` to the collection on both catalog requests.
It accepts a null collection, rejects null items, and validates every supplied link with `Validator.TryValidateObject`.
This local attribute makes nested validation available to the HTTP model validator and direct service callers.
`RequestValidationHelper` remains top-level for unrelated request types.

`CreateAsync` and `UpdateAsync` call `RequestValidationHelper.Validate` before database access or tracked changes.
Validate the entire request before adding a parent, changing fields, clearing links, or adding children.
An invalid update must leave an already-tracked parent and its links unchanged.

### Writes and reads

Creation assigns internal link GUIDs and adds the parent with its children.
A missing, null, or empty collection maps to no children.

Update loads the active parent and its links with tracking.
It replaces editable catalog fields and clears the existing child collection.
It adds the supplied replacement children and explicitly marks them `Added` through `context.GameSystemLinks.AddRange`.
Without that state, EF can treat a generated GUID as an existing row and attempt an update.
The required relationship uses cascade orphan deletion to remove replaced children.
One `SaveChangesAsync` commits the catalog and link changes atomically.

Keep the existing `DeletedAt` concurrency check and ordinary catalog overwrite behavior.
Do not add ETags, client versions, retries, or a new coordinator.
Catalog edits do not change file slots or attachments.

For list and detail reads, include `Links` before the existing rating projection.
Keep no-tracking reads, catalog filters, page selection, rating sorting, and summary calculations unchanged.
The mapper copies links into normal, detail, and recovery responses.
Do not issue one link query per returned system or promise a link order.

### Deletion visibility

Apply the named `SoftDelete` filter to links with `link.GameSystem.DeletedAt == null`.
Keep the parent relationship required and match the principal's named filter.
Direct link queries must not expose children of a deleted parent by default.

Soft deletion changes only the parent's deletion timestamp. It does not remove link rows.
Restoration clears that timestamp and makes the retained links visible again.
For recovery lists, check staff permission before disabling only the named soft-delete filter.
The recovery query must return the retained links without exposing them to ordinary callers.

### Existing implementation evidence

The inspected candidate contains the model, local validation, read loading, and replacement behavior described above.
Relevant sources are [the service](../../src/Unrolld.Business/Services/GameSystemService.cs), [mapper](../../src/Unrolld.Business/Mappers/GameSystemMapper.cs), [link validation](../../src/Unrolld.Business/Models/GameSystem/GameSystemLinkRequest.cs), [collection validation](../../src/Unrolld.Business/Models/GameSystem/GameSystemLinksAttribute.cs), and [EF configuration](../../src/Unrolld.Data/Configurations/GameSystemLinkConfiguration.cs).
Implementation evidence does not replace independent live verification.

## Contracts and access control

Keep the existing routes and policies in [GameSystemsController](../../src/Unrolld.Api/Controllers/GameSystemsController.cs).

| Operation | Link behavior | Existing access and success result |
|---|---|---|
| `POST /api/game-systems` | Omitted, null, or `[]` means empty; a nonempty array supplies all links. | Admin or Moderator; 201 with catalog response. |
| `PUT /api/game-systems/{id}` | Omitted, null, or `[]` clears every link; a nonempty array replaces every link. | Admin or Moderator; 200 with catalog response. |
| Normal catalog list and detail GET | Return `links`, including `[]`, with each visible system. Rating-sorted lists retain the same links. | Any recognized signed-in role; 200. |
| Catalog recovery list | Return links for the selected systems, including retained links for deleted systems. | Admin or Moderator; 200. |
| Delete and restore | Retain link rows and apply the parent's visibility. | Existing Admin or Moderator policies and results remain unchanged. |

Each public link object contains only `name` and `url`.
An example is `{"name":"Rules","url":"https://example.test/rules"}`.
Do not add presence flags or change global serializer behavior.
A direct-service update without `Links`, with `Links = null`, or with an empty collection also clears links.

Invalid bodies return 400 through existing validation and [Problem Details](0010-api-infrastructure.md#errors-and-validation).
Direct service validation throws `BusinessValidationException` before mutation.
Missing or deleted ordinary detail and update targets retain their existing 404 behavior.
Authentication, forbidden, and concurrent-write errors retain their current contracts.
Links do not grant access to a hidden parent or alter file and rating response fields.

## Migration and rollout

Generate one EF migration, its designer, and the model snapshot.
The candidate migration is [20261224010055_AddGameSystemLinks](../../src/Unrolld.Data/Migrations/20261224010055_AddGameSystemLinks.cs).
It expands `GameSystems.Description` to nullable `character varying(5000)` and creates `GameSystemLinks` with its required FK and index.
Retain every earlier migration byte-for-byte. Do not recreate the removed cover-reference field.

Existing systems receive no child rows, so their link arrays are empty.
Preserve existing descriptions, IDs, timestamps, deletion states, stored-file references, and reviews.
Use the existing startup migration process. Document approval does not authorize deployment or a production database change.

Clients must send their complete desired collection on PUT. An older client that omits links clears any saved links.
The reverse migration drops link data and shrinks descriptions to 2000 characters.
That rollback can lose links or fail on longer descriptions. Do not use it as a routine application rollback.

## Requirements coverage and verification

Follow [unit test policy](0013-unit-test-policy.md) and [integration test policy](0014-integration-test-policy.md).
Keep unit checks isolated and HTTP/database checks in `Unrolld.IntegrationTests` with real Kestrel and disposable PostgreSQL.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0012-AC-01 | Target model and request types. | Create and update with 5000 UTF-16 units; compare saved and returned text. |
| US-0012-AC-02 | Validation before mutation. | Reject 5001 units on both writes; check unchanged saved rows. |
| US-0012-AC-03 | Writes and reads; Contracts and access control. | Create with zero, one, and multiple links; check omitted, null, and empty collections. |
| US-0012-AC-04 | Writes and reads. | Replace persisted links through HTTP and direct service calls; check saved children and unchanged parent identity and files. |
| US-0012-AC-05 | Contracts and access control. | Send raw JSON with omitted, null, and empty links against a nonempty collection; check that each clears it. |
| US-0012-AC-06 | Validation before mutation. | Reject representative invalid fields and null items at both boundaries; check tracked state before any save. |
| US-0012-AC-07 | Writes and reads. | Check exact public link keys and text in writes, detail, normal lists, and both rating-sort paths. |
| US-0012-AC-08 | Contracts and access control. | Retain the caller-role matrix; check denied writes and recovery reads without data changes or disclosure. |
| US-0012-AC-09 | Deletion visibility. | Delete, inspect permitted recovery, and restore; check retained child rows and normal visibility. |
| US-0012-AC-10 | Migration and rollout. | Upgrade existing catalog data; check empty links, preserved fields, and unchanged earlier migration bytes. |

### Executed automated checks

The existing frozen-candidate run passed 733 tests: 170 business, 81 API, and 482 PostgreSQL integration tests.
No test failed or was skipped.
Release restore/build, formatter and verification, pending-model checks, and `git diff --check` passed.
The build had no warnings or errors. Earlier migration files matched their base bytes.

Focused evidence includes [link integration tests](../../tests/Unrolld.IntegrationTests/GameSystems/GameSystemLinkTests.cs), [management boundaries](../../tests/Unrolld.IntegrationTests/GameSystems/ManagementTests.cs), [migration checks](../../tests/Unrolld.IntegrationTests/Infrastructure/MigrationTests.cs), and [mapper checks](../../tests/Unrolld.Business.Tests/Mappers/GameSystemMapperTests.cs).
These automated results concern the implementation candidate, not independent live QA.

### Executed independent live QA

Independent Luna `curl` QA passed ten focused scenarios, with no failures or blocked checks.
Checks covered description boundaries, link creation and replacement, all three clearing forms, invalid input, access, reads, and delete/restore.
Link replacement preserved a real PDF attachment reference and a nonzero rating summary in detail and list reads.
The checks used the finished Release candidate with disposable PostgreSQL, files, keys, and accounts.

## Open questions and risks

- No substantive product or design choice remains open.
- Focused independent live QA passed. Production deployment and rollback remain unverified.
- Full replacement can clear links when a client omits the field. This is intentional, not partial-update behavior.
- No link-count cap applies. Existing request transport limits remain unchanged.
- External resources can change or disappear. URL validation checks syntax, not availability or content.

## Implementation sequence

1. Keep schema, local validation, mapping, and all read/write paths aligned with the approved contracts.
2. Preserve existing access, stored files, rating projections, and migration history.
3. Apply applicable repository checks if implementation changes. Use disposable PostgreSQL for database verification.
4. Verify the finished API through independent live checks before release assessment.
