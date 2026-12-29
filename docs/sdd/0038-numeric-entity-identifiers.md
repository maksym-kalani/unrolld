# Numeric entity identifiers — SDD 0038

- Feature: `numeric-entity-identifiers`
- Status: Implementation authorized for Unrolld #89. This document records the approved task decisions.
- Task: [Unrolld #89](https://todo.laufin.xyz/tasks/318)
- PRD: Not applicable. This task changes the shared entity key contract, not a business story.
- PRD source revision: Not applicable.
- Codebase inspected at: `4a8b1528b2451d31e7623ad7da1e3df2e80f6592`.
- Related PRDs/SDDs: [Project standards](0001-project-standards.md), [unit tests](0013-unit-test-policy.md), [integration tests](0014-integration-test-policy.md), [files](0018-file-uploads.md), and [campaign sessions](0037-campaign-sessions.md).

## Context and constraints

Public entity URIs must be short. No production deployment or existing database needs conversion.
The approved task includes Identity users, roles, claim primary keys, foreign keys, API contracts, validation, documentation, and tests.
Existing business access, deletion attribution, transactions, and error rules remain unchanged.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use PostgreSQL `bigint` identity primary keys and C# `long`. | PostgreSQL allocates entity keys. Public URIs use decimal numbers. No custom generator applies. | Approved #89 task and implementation authorization. |
| Keep composite relationship keys. | Their components remain matching numeric foreign keys. | Explicit implementation authorization. |
| Keep random security and storage values. | Entity keys must not replace tokens, stamps, blob keys, or correlation identifiers. | Approved #89 task. |
| Initialize new databases with a replacement migration baseline. | The unreleased UUID schema needs no conversion chain. Existing databases are not compatible. | Authorized selection of a new-database schema strategy. |
| Use `GENERATED ALWAYS AS IDENTITY`. | Normal inserts cannot assign entity keys. Seeding also uses database-generated values. | Implementation choice within the approved database-generation requirement. |

## Components and data

Reuse `AppDbContext.ApplyConfigurationsFromAssembly` and the existing entity configurations.
Configure each single-column entity primary key as an identity column. Identity claim entities expose `long` primary keys.
Identity login, token, and membership composite keys keep their external text components where applicable.

Reuse tracked graphs in `GameService` and `CampaignService`. Establish navigation relationships before saving new dependents.
Where a parent has only a scalar reference, save the new principal before assigning its key.
Keep these saves in the existing transaction. This applies to picture slots and invitation notification context.
Return session keys only after `SaveChangesAsync` assigns them.

Keep `StoredFile.BlobKey` as a random UUID. Keep refresh secrets, token hashes, JWT `jti`, security stamps, and concurrency stamps unchanged.

## Contracts and access control

Expose entity identifiers as JSON integers and decimal route values. Use `long` route binding instead of GUID binding.
Use positive-ID DataAnnotations on request identifiers. Optional identifiers remain nullable and do not filter when absent.
Keep complete collection validation in `RequestValidationHelper`.
Standard nullable numeric query binding converts blank text to `null`.
Reuse the resource-filter pattern to preserve the approved blank-ID rejection on both user directories.
Keep the ordinary protected-input filter before that check.

JWT subject claims remain text because the claim API requires strings. Format and parse numeric subjects with invariant culture.
Reject malformed, out-of-range, and nonpositive subjects. Use invariant text when calling Identity string-ID methods.
Ownership and retained attribution compare numeric IDs, including after account deletion.
No new authorization or logging mechanism applies.

## Migration and rollout

Replace the unreleased migrations with a current-schema baseline and a seed migration.
Preserve the three role seeds and omit their primary keys.
The explicit user bootstrap decision of 2026-12-29 replaces only the TECH-14 seed-password policy: no account, membership, or password is seeded.
The first successful registration receives Admin under [account access](0002-account-access.md).
Remove only account and membership seed operations from the unreleased seed migration. Keep its migration identity.
Do not change the initial schema or model snapshot for this seed-only revision. Do not delete real accounts or add a conversion migration.
Do not add application SQL, production-data conversion, UUIDv7, or deployment steps.

## Requirements coverage and verification

| PRD criterion | Design section | Planned verification |
|---|---|---|
| Not applicable: database-generated numeric keys. | Components and data; migration. | Real PostgreSQL startup, generated-key metadata, unassigned inserts, and Identity account/role/claim writes. |
| Not applicable: numeric API references. | Contracts and access control. | Numeric JSON, routes, validation, authenticated ownership, and retained deletion attribution. |
| Not applicable: new dependent relationships. | Components and data. | Campaign creation, participation, character activity, invitations, sessions, catalog links, and picture slots. |
| Not applicable: random values. | Components and data. | Existing credential and blob tests plus numeric-key regression assertions. |

Use the existing migrated PostgreSQL fixture and empty-database startup smoke test. Do not add a fixed migration inventory.
Run stable Release restore, build, all solution tests, and error-severity formatting checks in devenv.
CI owns Docker and Nix VM builds. No benchmark result is claimed.

## Open questions and risks

The API key contract is incompatible with UUID and opaque-string consumers.
Existing development databases need recreation. Existing database conversion is outside this task.
JavaScript clients must preserve 64-bit integer precision. This task does not change the JSON number contract to strings.

## Implementation sequence

1. Convert entities, Identity types, and EF configurations.
2. Convert DTOs, interfaces, mapping, routes, validation, claims, and ownership checks.
3. Correct generated-key relationship sequencing within existing transactions.
4. Replace new-database migrations and preserve seeds.
5. Convert existing tests and examples. Add compact PostgreSQL boundary regressions.
6. Run the required checks and record actual results in the implementation handoff.
