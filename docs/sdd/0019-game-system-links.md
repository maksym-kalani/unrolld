# Game system links — SDD 0019

- Feature: `game-system-links`
- Status: Approved requirements; the user's explicit PR35 follow-up approves standard `[Url]` and shared-helper nested validation.
- PRD: [Game system links](../prd/0012-game-system-links.md).
- PRD source revision: Git blob `4658e7f72af0cf0e688bec15362af0aae6cb7f0b`, which records the explicit follow-up instruction and the earlier approval for unchanged requirements.
- Convention baseline: `8ed3a21c269c00caae70c7f827ded2da6841bb22`.
- Related SDDs: [Project standards](0001-project-standards.md); [management](0004-game-system-management.md); [discovery](0005-game-system-discovery.md); [shared lists](0009-shared-list-queries.md); [soft delete](0015-shared-soft-delete.md); [rating summary](0017-game-system-rating-summary.md); [file uploads](0018-file-uploads.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

Staff can save reference links with a game system. Catalog responses return these links.
The description limit is 5000 UTF-16 code units. This replaces the older 2000-unit limit.
Keep the current file fields, rating queries, access rules, and catalog replacement behavior.
The newer file and soft-delete contracts take precedence over older cover-reference and physical-deletion descriptions.

## Decisions and sources

The technical sources below refer to the convention baseline, not to this feature's implementation.
The PRD owns the new product behavior.

| Decision | Reason | Approved behavior or existing technical source |
|---|---|---|
| Store links in a separate required one-to-many relationship. | A link belongs to one system. Internal keys do not add public identity or order. | PRD scope; `GameReview` entity shape; SDD 0001, Entities and persistence. |
| Use standard `[Url]` and shared-helper nested validation. | HTTP and direct service callers reject invalid input before storage access. | The user's explicit PR35 follow-up instruction; `RequestValidationHelper.Validate`, `GameService.CreateAsync`, and `UpdateAsync`. |
| Use database-generated child keys and map one child response at a time. | The database assigns new entity keys. Each mapper owns its entity's response. | `GameReviewService.CreateAsync`, `GameReviewMapper.ToResponse`, and SDD 0001. |
| Use `ICollection<GameLink>` for the navigation. | The entity does not need a concrete list API. | `User.RefreshTokens` and `User.UserRoles`. |
| Replace the full collection on PUT. | Omitted, null, and empty inputs all clear links. | PRD rules 11–12; existing catalog replacement behavior. |
| Include links before the existing catalog projection. | The mapper receives the selected systems and their children without a query per system. | `UsersService.QueryStaffAsync`; SDD 0017, Catalog queries. |
| Use the parent's named soft-delete filter on children. | Required navigation queries must have the same visibility. | `GameReviewConfiguration.Configure`; SDD 0015, Reads. |
| Use required-dependent cascade behavior. | Replacement removes old child rows. Soft deletion does not remove the parent row. | `RefreshTokenConfiguration.Configure` and the required Identity join relationships. Review and file retention rules do not apply to links. |
| Check the parent deletion token during child replacement. | A link-only edit must not bypass deletion-state concurrency checks. | `GameTrackingHelper.TrackForWriteAsync`; SDD 0015, Writes. |

## Components and data

### Models

| Component | Design |
|---|---|
| `Game.Description` | Optional string with maximum length 5000. |
| `Game.Links` | `ICollection<GameLink>`, initially empty. No count cap or ordinal. |
| `GameLink` | Regular data entity with internal `long Id`, required `long GameId`, parent navigation, `Name`, and `Url`. |
| `GameLinkConfiguration` | Required name up to 200, required URL up to 2000, required parent FK, cascade behavior, FK index, and named visibility filter. |
| `CreateGameRequest`, `UpdateGameRequest` | Description maximum 5000; nullable `IReadOnlyList<GameLinkRequest?>`. |
| `GameLinkRequest`, `GameLinkResponse` | Only `Name` and `Url` are public link data. |
| `GameResponse.Links` | Non-null `IReadOnlyList<GameLinkResponse>`, initially empty. Detail and recovery responses inherit it. |

Keep types in the existing data entity, configuration, business model, and mapper folders.
Do not add a repository, service, dependency, or controller for individual links.
Measure lengths with the existing .NET string-length rule: UTF-16 code units.
Preserve exact valid text. Do not trim, normalize, change casing, or truncate it.
Do not accept a child ID or return internal keys, ownership fields, or ordering metadata.

### Validation

Both link fields use `[Required]`, `[MaxLength]`, and `[NoNullByte]`.
The URL field also uses the standard `System.ComponentModel.DataAnnotations` `[Url]` attribute.
`Required` handles absent and blank values.
`[Url]` accepts HTTP, HTTPS, and FTP prefixes, without host or full URI syntax checks.
Do not add URI parsing or stricter URL guards. Store the submitted string unchanged.
Do not visit the address or check its content or availability.

MVC performs normal nested model validation for HTTP requests.
Both service writes call only `RequestValidationHelper.Validate(request)` before storage access.
The `Validate(object? request)` overload validates the parent and dispatches its links for both create and update types, including a parent passed as `object`.
The public static `Validate(IReadOnlyList<GameLinkRequest?>? links)` overload accepts null and empty collections.
It validates each child through the object overload. A null child throws `BusinessValidationException`.
A null object request remains invalid. Use an explicit object type for null-request calls.
Validate the complete collection before adding a parent, assigning fields, clearing links, or adding children.
An invalid later item must not permit an earlier valid item to change state.
Keep the helper's class accessibility and behavior for other requests unchanged.
Do not add interfaces, object-level annotations, recursive reflection, serializer rules, or action filters.

### Writes and mapping

The service creates each new child without an assigned key. PostgreSQL assigns the key during saving.
Creation adds the parent and supplied children as one graph.
Omitted, null, and empty collections produce no children.

Update loads the active parent and its children with tracking.
After validation and a successful lookup, mark the parent's unchanged `DeletedAt` property as modified.
This uses its existing concurrency token even when name and description do not change.
Do not replace the service's nullable missing-parent result with a different helper contract.
Replace editable catalog fields, clear the child collection, and add the supplied new children.
Mark each new child as `Added` through `context.GameLinks.Add`.
An unassigned key must let EF Core treat a new child as an added row.
The required relationship removes tracked orphans.
One `SaveChangesAsync` commits the parent and child changes atomically.
Pass the cancellation token to each database operation.

`GameLinkMapper.ToResponse` maps one link.
`GameMapper` composes those mappings for normal, detail, and recovery responses.
Mappers do not generate keys or validate requests.

Keep parent identity, creation time, file slots, attachments, and reviews unchanged.
Keep ordinary catalog overwrite behavior. Do not add ETags, client versions, retries, or a concurrency coordinator.
Concurrent ordinary writes retain provider-dependent outcomes; no serialized whole-document order is promised.

### Reads and deletion visibility

Include `Links` before the existing entity and rating projection for catalog lists and detail.
Keep no-tracking reads, matching filters, independent catalog counts, SQL ordering, and page selection.
Rating sorts still calculate summaries before paging. Other catalog sorts keep their current projection order.
Do not load review rows or issue a link query for each returned system.
No link order is promised.

Apply the existing named `SoftDelete` filter with `link.Game.DeletedAt == null`.
Links do not have their own deletion timestamp.
Soft deletion changes only the parent timestamp and retains child rows.
Normal reads and edits keep the filter enabled.
Staff recovery queries check permission before disabling only that named filter.
Recovery results include retained links. Restoration makes the same links visible again.

## Contracts and access control

Keep the routes and policies in `GamesController`.

| Operation | Link behavior | Existing access and result |
|---|---|---|
| POST catalog entry | Omitted, null, or `[]` is empty. A nonempty array supplies all links. | Admin or Moderator; 201 with the catalog response. |
| PUT catalog entry | Omitted, null, or `[]` clears all links. A nonempty array replaces all links. | Admin or Moderator; 200 with the catalog response. |
| Normal list and detail GET | Return `links`, including `[]`, for each visible system. | Any recognized signed-in role; 200. |
| Recovery list | Return links for selected systems, including deleted systems. | Admin or Moderator; 200. |
| Delete and restore | Retain child rows and apply the parent's visibility. | Existing staff policies and results. |

Each public link has only `name` and `url`.
For example: `{"name":"Rules","url":"https://example.test/rules"}`.
Direct service updates have the same replacement rules as HTTP updates.
Write responses still omit `ratingSummary`; lists still omit attachments.
Detail file metadata and staff uploader visibility remain unchanged.

Invalid requests return 400 through the shared Problem Details pipeline.
Direct service validation throws `BusinessValidationException` before storage or tracking changes.
Keep the existing safe error-field mapping. Do not add a new indexed nested-path contract.
Missing or deleted ordinary detail and update targets retain 404 behavior for valid requests.
Authentication, permission, and concurrent-write errors retain their existing contracts.
Keep whole exception logs and structured operation messages. Do not log submitted link values.

## Migration and rollout

The [numeric baseline](0038-numeric-entity-identifiers.md#migration-and-rollout) includes the link table and its generated keys.
The migration expands nullable `Games.Description` to `character varying(5000)`.
It creates the empty link table with its required FK and index.
Keep every earlier migration byte-for-byte. Do not recreate the removed cover-reference field.
CLR collection and modifier changes do not require a different relational schema.

Existing systems receive no child rows.
Preserve descriptions, identities, creation times, deletion states, stored-file references, and reviews.
Use the existing startup migration process.
No deployment or production data change is authorized by this design.

Clients must send their complete desired collection on PUT.
An older client that omits links clears saved links.
The reverse migration drops links and shrinks descriptions to 2000.
It can destroy link data or fail on longer descriptions. Do not use it for routine application rollback.

## Requirements coverage and verification

Use [SDD 0013](0013-unit-test-policy.md) for isolated unit tests and [SDD 0014](0014-integration-test-policy.md) for HTTP and PostgreSQL tests.
Keep unit tests with their source file. Use HTTP for integration application actions and a fresh no-tracking context to verify committed state.

| PRD criterion | Design section | Verification |
|---|---|---|
| US-0012-AC-01–02 | Models; Validation. | Accept 5000 UTF-16 units and reject 5001 on both writes. Preserve valid text and unchanged data after rejection. |
| US-0012-AC-03 | Writes and mapping. | Create with zero, one, and multiple links. Check omitted, null, and empty forms. |
| US-0012-AC-04–05 | Writes and mapping; Contracts. | Replace or clear through HTTP. Check committed children, orphan removal, parent identity, creation time, and file references. |
| US-0012-AC-06 | Validation. | Check field rules and URL syntax. Check null and invalid later items at HTTP and direct service boundaries before storage access or mutation. |
| US-0012-AC-07 | Reads and deletion visibility. | Check exact public fields and text in writes, detail, normal pages, and rating-sorted pages with several systems. |
| US-0012-AC-08 | Contracts and access control. | Keep the caller-role checks. Verify denied writes and recovery reads do not change or disclose data. |
| US-0012-AC-09 | Reads and deletion visibility. | Delete, inspect permitted recovery states, and restore. Compare retained rows. Race a link-only update against deletion after lookup. |
| US-0012-AC-10 | Migration and rollout. | Review additive operations and the description limit for data safety. Use shared startup coverage. Keep current-schema checks for catalog, file, review, and deletion behavior. |

Use the shared migration coverage in [SDD 0014](0014-integration-test-policy.md#migration-and-rollout).
Do not maintain historical catalog and review models for this additive table.
Verify the EF Core query translation, page totals, rating order, and included children with PostgreSQL.
Verify field attributes and single-entity mapping without a database.
Verify direct service validation with mocks, including rejection before database or save access.
Run repository checks and independent live HTTP checks against the finished build.
Keep execution evidence separate from this design.

## Risks

- Full replacement intentionally clears links when the field is omitted.
- No link-count cap applies. Existing request transport limits remain unchanged.
- External resources can change or disappear. Standard `[Url]` checks prefixes, not full URI syntax, hosts, or resource availability.
- The deletion token cannot detect a complete delete-and-restore cycle between lookup and save.
- Schema rollback can lose link data or fail on descriptions longer than 2000 units.
