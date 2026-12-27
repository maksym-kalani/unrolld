# Game naming — SDD 0025

- Feature: `game-naming`
- Status: Approved
- Approved design: Draft Git blob `1eb0e64950d83a7cbd27153c293ad4c9657c51fc`, approved by the user.
- PRD: Not applicable. This change renames existing contracts without adding product behavior.
- PRD source revision: Not applicable.
- Codebase inspected at: `c3bb5acaff6dfc003cf37ab0f1b99c816df3b93e`, with the preliminary CLR entity rename in the working tree.
- Related PRDs/SDDs: [Catalog management](0004-game-system-management.md), [catalog discovery](0005-game-system-discovery.md), [files](0018-file-uploads.md), [links](0019-game-system-links.md), [tags](0020-game-system-tags.md), [profile favorites](0022-profile-favorite-games.md), and [review rename](0024-game-system-review-filters.md#migration-and-rollout).

## Context and constraints

Use `Game` in application code, HTTP contracts, and PostgreSQL names. Apply the same approach as the review rename.
Do not change permissions, visibility, validation, or the meaning of the catalog data. Each game still represents one game system.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Rename the code, HTTP contract, and database together. | Names agree across layers. Existing clients must change their requests. | The user requested all names and selected the review rename as the precedent. |
| Replace the old names without aliases. | The API has one contract. An older client must update before use. | The user selected the same approach as [the review rename](0024-game-system-review-filters.md#contracts-and-access-control). |
| Rename PostgreSQL objects in place in one new migration. | Existing rows and keys stay in place. The deployment must stop old instances before the change. | [Review migration precedent](0024-game-system-review-filters.md#migration-and-rollout). |

## Components and data

- Rename `GameSystem` to `Game` in current C# names. Include controllers, services, interfaces, requests, responses, mappers, configurations, entity members, and tests.
- Use `Game` for navigation properties, `GameId` for foreign keys, and `Games` for the catalog context set. Use `game` in catalog locals, parameters, and lambdas, including test helpers and examples. Use `AttachmentsPerGame` for the PDF count limit. Keep unrelated code names unchanged.
- Update log property names, route builders, the development UI, and documentation links that refer to current identifiers.
- Keep stored IDs, game names, descriptions, links, tags, files, favorites, and reviews unchanged. Keep enum values and rules unrelated to the rename.
- Keep old migrations and their IDs unchanged. Tests that target older schemas use the names from the schema under test.

## Contracts and access control

| Existing contract | New contract |
|---|---|
| `/api/game-systems` and its child routes | `/api/games` with the same child paths and HTTP methods. |
| `gameSystemId` in review queries and create requests | `gameId`. The `/api/reviews` paths do not change. |
| `gameSystemId` in favorite requests and results | `gameId`. The `/api/users/me/favorites` paths keep the same structure. |
| `GameSystem*` and related OpenAPI names | `Game*` and their corresponding names. |

Use the new paths in `Location` headers and API examples. Do not add old route or field aliases. Keep request validation, paging, sorting, access policies, and error statuses unchanged.

## Migration and rollout

### Database identifiers

| Existing table | New table |
|---|---|
| `GameSystems` | `Games` |
| `GameSystemLinks` | `GameLinks` |
| `GameSystemTags` | `GameTags` |
| `UserFavoriteGameSystems` | `UserFavoriteGames` |
| `Reviews`, `StoredFiles` | No table rename. Rename their game foreign key columns and related object names. |

Rename `GameSystemId` columns to `GameId`. Rename each primary key, foreign key, and index whose name contains the old term. Keep the same relationships, index definitions, and delete behavior.

Use the local EF tool to create a migration and its snapshot. Use rename operations in `Up` and reverse renames in `Down`. Use PostgreSQL rename statements in this migration where EF Core has no suitable operation. Do not drop, recreate, or copy tables, rows, keys, or indexes.

Keep the stored file check constraint with its existing name and rule. Verify that it applies to the renamed foreign key column. Update duplicate error mapping for reviews, tags, and favorites to match their new database names.

Update API clients and regenerate clients that use OpenAPI schema names. Stop old API instances before applying the migration. Run the new API only after the migration completes.
For rollback, stop the new API, reverse the database migration, and restore the previous API and client versions.

## Requirements coverage and verification

No new business criterion applies. Verify existing behavior with [unit](0013-unit-test-policy.md) and [integration](0014-integration-test-policy.md) checks.

| Technical check | Design section | Planned verification |
|---|---|---|
| Current code uses the new names. | Components and data. | Build the solution. Search for the old identifiers outside migration history and prior-schema fixtures. |
| Clients can use the new contracts. | Contracts and access control. | Check `/api/games`, child routes, and `Location` headers. Check the `gameId` fields in review and favorites requests and responses where applicable. Check that old catalog routes are unavailable. |
| The migration preserves existing data. | Database identifiers. | Upgrade a populated prior schema. Check game IDs and links to tags, links, files, favorites, and reviews. Reverse the migration and check the same rows and relationships. |
| Rules still apply after the rename. | Contracts and access control; Database identifiers. | Run the existing access, soft-delete, concurrency, and rating tests. Check duplicate errors and the stored file check constraint. |

## Open questions and risks

This change breaks older HTTP clients and database callers. Old and new API versions cannot share the same schema during rollout. PostgreSQL needs locks to rename the objects.

## Implementation sequence

1. Rename current C# identifiers and update public routes, fields, and the development UI.
2. Generate and review the in-place EF Core migration and its reverse operations.
3. Update affected specifications, client examples, fixtures, and tests.
4. Run the full solution checks and live HTTP checks against an isolated database.
