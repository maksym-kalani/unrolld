# Game system tags — SDD 0020

- Feature: `game-system-tags`
- Status: Approved
- Approved design: Draft Git blob `1192b990d45e92ee0e8a7c00693e96f01e29fffd`, approved by the user. The user selected `201 Created` with an empty body for tag addition during code review.
- PRD: [Game system tags](../prd/0013-game-system-tags.md).
- PRD source revision: Git blob `eff48dcbd872e5bca457aff490210beb669d35e9`, which records approval of draft blob `b57b0a9ba78843183b2818d113aea120aba75`.
- Codebase inspected at: `eefbc0c63cecd29cd0365d7f345eb63b660d5565`.
- Related PRDs/SDDs: [Project standards](0001-project-standards.md); [discovery](0005-game-system-discovery.md); [shared lists](0009-shared-list-queries.md); [soft delete](0015-shared-soft-delete.md); [reviews](0016-game-system-ratings-and-reviews.md); [rating summary](0017-game-system-rating-summary.md); [links](0019-game-system-links.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

A tag belongs to one game system. Users see and filter tags in the catalog. Staff use separate operations to add or remove one value.
There is no tag catalog, public tag ID, or rename operation. Keep existing catalog fields, roles, search, sorting, and pagination.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Store one row per tag with a unique index on the system and value. | Each write changes one row. An array on the parent would need a new mechanism to prevent lost tag changes. | User selected child rows. See [links](0019-game-system-links.md#components-and-data) and `GameReviewConfiguration`. |
| Send the add value as JSON and the remove value as a query parameter. | Query encoding supports valid values that can be difficult to pass in a path segment, such as text with a slash. | User selected JSON add and query remove. |
| Filter active systems only. | Staff can still see saved tags in recovery results without changing the scope of the filter. | User confirmed this boundary in the design interview. |
| Use EF Core split queries when loading links and tags together. | Separate SQL reads avoid multiplying link and tag rows. They do not share a snapshot. | User selected split queries over a separate batch-loading path. |
| Reuse existing catalog policies, validation, errors, and tracked writes. | A tag operation can detect deletion conflicts without a new service layer or concurrency mechanism. | User confirmed reuse. See [project standards](0001-project-standards.md), [soft delete](0015-shared-soft-delete.md#writes), and `GameTrackingHelper`. |

## Components and data

### Storage and mapping

- Add `GameTag` with a database-generated `long Id`, required `GameId`, `Game` navigation, and required `Value`.
- Add `Game.Tags` as an initially empty `ICollection<GameTag>` and register `AppDbContext.GameTags`.
- Configure the required relationship and cascade behavior as for `GameLink`. Soft deletion does not remove tag rows.
- Use `character varying(64)` and the PostgreSQL `C` collation on `Value`. Use a unique index named `IX_GameTags_GameId_Value` on `(GameId, Value)`.
- Use the parent's named `SoftDelete` filter on the tag entity, as on links. Do not add a tag deletion timestamp.

Add a non-null string array `tags` to `GameResponse`, including `[]` for a system with no tags.
Map values in `GameMapper`. Detail and recovery responses inherit the field. The API does not promise a tag order.
The [web revision](0046-mobile-web-frontend.md#web-review-api-additions) permits optional initial tags on creation. The regular update request does not change them. Both write responses include the field.

### Validation

Use `GameTagRequest.Value` for add and remove. Apply `[Required]`, `[MaxLength(64)]`, and `[NoNullByte]`.
Use the existing .NET length rule: 64 UTF-16 code units. Keep valid values unchanged. Do not trim, change case, or normalize Unicode.

Bind `GameQueryRequest.Tags` as a string array from repeated `tags` query parameters. An omitted filter adds no restriction.
Apply the same value checks to each filter item. An explicit blank value is invalid. Do not split a value at commas.
Extend `RequestValidationHelper.Validate` to check all filter items through the annotated tag request.
Service entry points validate the complete request before querying the database or changing tracked state.

### Reads and filtering

Add the tag predicate to the existing no-tracking query before either paging path counts and selects its results.
Remove duplicate filter values with ordinal comparison before building the predicate. In SQL, count assigned rows that match the selected values.
A system matches when that count equals the number of distinct selected values. The unique index ensures that each assigned value counts once.
Keep the existing name predicate. A system must match both filters when the caller supplies both.

Load links and tags with per-query `AsSplitQuery()` where both collections are required. Do not change the global EF Core query configuration.
Keep the existing rating projection, supported sorts, and ascending ID tie-breaker. Do not query for tags separately for each result.
Keep authorized recovery access and disable only the named soft-delete filter in that path. Recovery lists include saved tags but do not accept a tag filter.

### Writes and concurrency

Use `IGameService` and `GameService` for both operations. Use the existing tracked write pattern and pass the cancellation token to database operations.
For add, use `GameTrackingHelper.TrackForWriteAsync` to load an active parent and include its deletion token in the save.
Insert one child. Let the unique index reject duplicates, including concurrent additions of the same value.

For remove, load the active parent with only the child that matches the system and exact value. If the child is absent, return without saving.
If it is present, mark the unchanged `DeletedAt` property as modified, as in the regular catalog update. Remove only the selected child.
Commit each write in one `SaveChangesAsync` call. Do not modify catalog fields, links, files, ratings, or other tags.

A concurrent deletion after the active lookup can cause the save to fail. The tag change does not commit when the deletion token check fails.
If concurrent removals both load the same row, the second save can report a conflict. A later request for the absent value succeeds without changes.
Do not add automatic retries or client version fields. Changes to different tag values do not replace the collection.

## Contracts and access control

Add both tag actions to `GamesController`. Apply `RequireModerator` to these actions. Admins and Moderators can act on any active system.
Keep `RequireUser` for catalog reads. Apply the shared [`no-store` policy](0023-http-response-caching.md#current-unrolld-route-policies). Staff recovery keeps its existing service authorization check.

| Operation | Request | Success |
|---|---|---|
| `POST /api/games/{id}/tags` | JSON object, for example `{"value":"Sci-fi"}`. | `201 Created` with an empty body and a tag-resource `Location`. |
| `DELETE /api/games/{id}/tags` | Query value, for example `?value=Sci-fi`. No request body. | `204 No Content`, including when the active system does not have the value. |
| `GET /api/games` | Optional repeated values, for example `?tags=Sci-fi&tags=Horror`. | `200 OK` with the existing page response and tags on each item. |

The add response identifies the new tag through the remove action URI.
For example, `Location: /api/games/{id}/tags?value=Sci-fi`.
Framework route generation includes the configured path base and URL-encodes the exact saved value.
Clients can use that URI for DELETE. It does not introduce an item GET.
Clients URL-encode query values. For example, transmit `Rules/Print` as `Rules%2FPrint`.
Keep the `{id:long}` route constraint. Do not add a tag read, rename, or replacement route.

| Condition | Result |
|---|---|
| Caller lacks valid authentication or tag write permission. | Existing `401` or `403` result. |
| Value is invalid, or an authorized staff request combines tags with `All` or `Deleted`. | `400` through the existing validation path. |
| Valid tag write targets a missing or deleted game system. | `404` through the existing not-found path. |
| Addition violates `IX_GameTags_GameId_Value`. | `409` through the existing PostgreSQL unique-index mapping in `ExceptionHandlingMiddleware`. Do not expose the tag value or provider details. |
| EF detects a stale write. | Existing `409` through the concurrency error mapping. |

Keep the shared Problem Details pipeline. Do not add tag values to operation logs. Existing HTTP request logging remains unchanged.

## Migration and rollout

Generate `AddGameTags` with the local `dotnet-ef` tool. Include the generated designer and model snapshot. Do not change earlier migrations.
The migration creates the empty tag table and its constraints. It needs no data backfill and does not rewrite game-system rows.
Keep the existing startup migration process. Clients need no changes to existing write calls. The response field and filter are additive.
An application rollback can leave the table in place. A down migration drops the table and loses saved tags.

## Requirements coverage and verification

Use [SDD 0013](0013-unit-test-policy.md) for validation and mapper unit tests. Use [SDD 0014](0014-integration-test-policy.md) for HTTP and PostgreSQL tests.
Use existing catalog and interleaved-write fixtures. Verify committed data with a fresh no-tracking context.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0013-AC-01 | Storage and mapping; Writes and concurrency. | Add several tags as staff. Check `201` with an empty body and an encoded tag-resource `Location`. Check exact text in list and detail. Verify that other catalog data stays unchanged. |
| US-0013-AC-02 | Validation; Contracts and access control. | Check invalid values and the 64-unit boundary. Check case and spacing variants. Race two additions of the same tag and verify one row and one conflict. |
| US-0013-AC-03 | Writes and concurrency. | Remove an encoded value by query, repeat, and verify the other rows are unchanged. Check invalid inputs before database access. |
| US-0013-AC-04 | Storage and mapping. | Edit a tagged system through the existing PUT route and verify saved tags and the returned list. |
| US-0013-AC-05 | Contracts and access control. | Check both write actions for anonymous, User, Moderator, and Admin callers. Verify denied writes leave data unchanged. |
| US-0013-AC-06 | Reads and filtering. | Verify repeated filters, exact comparison, and name matching. Check count and page selection with ordinary and rating sorts. |
| US-0013-AC-07 | Storage and mapping; Reads and filtering. | Verify `[]` on a system without tags and unchanged results without a tag filter. |
| US-0013-AC-08 | Writes and concurrency; Reads and filtering. | Verify tag retention during deletion and restoration. Check recovery visibility, tag filter denial in recovery, and a tag write that races deletion. |

Review the additive migration for data safety. Use the shared startup coverage under [SDD 0014](0014-integration-test-policy.md#migration-and-rollout).
Keep tag retention and catalog-edit checks in the feature tests, without a historical catalog model.
Verify the PostgreSQL query translation and that loading the two collections does not multiply their SQL rows.
Run the required repository checks on the final candidate. Use isolated live HTTP checks to verify the approved scenarios against the finished build.

## Open questions and risks

- Split queries do not freeze page membership or related collections during concurrent changes. Existing list consistency limits still apply.
- The deletion token does not detect a full delete-and-restore cycle between lookup and save.
- Existing HTTP logging can record query values and, at Debug level, bodies. This feature does not change that policy.
- Schema rollback removes saved tags. Application rollback does not require schema rollback.

## Implementation sequence

1. Add the tag entity, configuration, and generated migration.
2. Add tag request validation and the common response mapping.
3. Add the tracked write operations, role-protected actions, and unique-index error mapping.
4. Integrate the tag predicate and split reads with the existing catalog queries.
5. Add focused unit and PostgreSQL tests. Verify the final implementation against the approved scenarios.
