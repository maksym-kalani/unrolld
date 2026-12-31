# Shared soft delete — SDD 0015

- Feature: `shared-soft-delete`
- Status: Approved
- Approved design: Draft Git blob `d34c78056153ae6d710955202a7c14d049a72a68`, approved by the user.
- PRD: [Soft delete and restore](../prd/0009-soft-delete-and-restore.md)
- PRD source revision: Approved PRD Git blob `97552c833549c65ca139d8a754421f4cd3891d1c`.
- Codebase inspected at: `0732a9baff683d39ab972734276aaf8fabe413b6`
- Related PRDs/SDDs: [Project standards](0001-project-standards.md); [Shared list queries](0009-shared-list-queries.md); [User deletion](0007-user-deletion.md), a separate account lifecycle.

## Context and constraints

This design supports reversible deletion for the resource types listed in the PRD.
The initial adopter is `Game`. Adoption does not change other entity types or their relationships.
Account deletion keeps its own privacy and access rules. `User` does not adopt this pattern.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Require a nullable UTC `DeletedAt` property through `ISoftDeletable`. | Services can read and write the timestamp directly. An EF shadow property would require access through EF. | The user selected an explicit property and the `deleted_at` column. |
| Register the mapping in each adopting entity's EF configuration. | The adoption is visible at the entity configuration. EF does not scan for interface implementations. | The user selected per-entity registration through a shared method. |
| Use a named EF Core query filter. | Ordinary queries exclude deleted records by default. An authorized query can disable this filter without disabling other filters. | The user selected the named filter rather than explicit query predicates at each call site. |
| Use tracked writes and a concurrency token on `DeletedAt`. | EF checks the loaded timestamp when it saves. A concurrent change to ordinary fields alone does not cause a deletion-state conflict. | The user selected tracked writes in line with the [project standards](0001-project-standards.md#components-and-data). |

## Components and data

- Each adopting entity implements `ISoftDeletable` with a `DateTime? DeletedAt` property. A null value identifies an active record. A UTC value identifies a deleted record.
- A shared data-layer configuration method maps the property to `deleted_at`, adds the named filter, and sets the concurrency token.
- The entity's `IEntityTypeConfiguration<T>` calls that method. The interface alone does not register the mapping or filter.
- Resource services use `AppDbContext` directly. This design does not add a repository or a `SaveChanges` interceptor.

## Contracts and access control

### Reads

- Keep the filter enabled for normal lists, totals, and lookups. Apply the same visibility to both the count and the page query.
- Use an EF LINQ query for a lookup that must enforce the filter. `FindAsync` can return a tracked entity without running a query.
- Check resource permissions before a recovery query disables the soft-delete filter. Disable only that named filter.
- Check navigation queries as well as direct queries. An inner join to a required, filtered entity can change the result set.

### Writes

- Load an active record to delete it. Set `DeletedAt` to the current UTC time and save with `SaveChangesAsync`.
- Load a deleted record to restore it. Clear `DeletedAt` and save with `SaveChangesAsync`.
- Keep the filter enabled during ordinary edit lookup. Do not assign `DeletedAt` during an edit.
- EF rejects the write if the stored timestamp no longer matches the loaded timestamp. The resource contract defines the result for that conflict.
- Each resource retains its own permission checks, routes, and responses. This design does not convert a call to `Remove` into soft deletion.

## Migration and rollout

Add the nullable column to the `Game` mapping only. Existing game systems start active because they have no deletion state to migrate.
Previously removed rows remain absent. Review any rollback that removes `deleted_at`: dropping the column without handling deleted rows can expose them again.

## Requirements coverage and verification

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0009-AC-01 | Writes. | Verify in PostgreSQL that deletion sets the UTC timestamp and retains the same row and fields. |
| US-0009-AC-02 | Reads and writes. | Restore a deleted row and verify that ordinary queries return the same ID, creation time, and details. |
| US-0009-AC-03 | Reads and writes. | Verify that unauthorized delete and restore requests do not change the record. Verify denial before a recovery query can expose deleted records. |
| US-0009-AC-04 | Writes. | Repeat delete and restore requests. Verify that requests for the wrong state do not change the timestamp or other fields. |
| US-0009-AC-05 | Reads and writes. | Check ordinary lookup and edit after deletion. Race an edit that loaded an active row against deletion and verify that the stale edit does not save. |
| US-0009-AC-06 | Reads. | Verify that normal list items and totals exclude deleted rows and that an authorized recovery query disables only the soft-delete filter. |

Review the migration's nullable column and unchanged account mapping.
Use the shared startup coverage in [SDD 0014](0014-integration-test-policy.md#migration-and-rollout).
Use feature tests for active records, retained rows, and account deletion. Do not copy an older model for this column.

## Open questions and risks

The shared design does not select resource-specific HTTP responses for state conflicts.
A tracked entity can bypass a new filtered lookup if code uses `FindAsync`. A write that bypasses tracked `SaveChangesAsync` does not receive the configured concurrency check automatically.

## Implementation sequence

1. Define `ISoftDeletable` and the shared EF configuration method in the data layer.
2. Implement the interface on `Game`, call the method from its EF configuration, and generate the migration.
3. Use filtered LINQ lookups and explicit tracked delete and restore writes in the game system service.
4. Add authorized recovery access under the resource contract and run the planned PostgreSQL integration checks.
