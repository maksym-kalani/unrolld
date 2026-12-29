# Integration test policy — SDD 0014

- Feature: `integration-test-policy`
- Status: Approved. Feature coverage is partial.
- Approved visible account ID revision: Draft Git blob `9cb7f22525d0afc76fc7caed5aa9f890c554568c`, approved by the user.
- Approved internal account ID revision: Draft Git blob `8579da7b7708f81564ed608bd1f3dd6b69d9ca5c`, approved by the user.
- Baseline Git blob: `4da0ea504b63dcbf087c6a527bf92916ff544a3f`.
- Current test-policy amendment: The user authorized test-value cleanup and feature-first integration test ownership. Historical approvals remain unchanged.
- PRD: Not applicable. Shared technical policy.
- PRD source revision: Not applicable.
- Codebase inspected at: `22e0814` (baseline), `a5ae178` (internal account IDs).
- Related PRDs/SDDs: [Project standards](0001-project-standards.md#test-conventions), [Unit test policy](0013-unit-test-policy.md), and the feature SDDs below.

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

Keep integration tests in `Unrolld.IntegrationTests`, separate from unit tests.
Exercise the production API through real HTTP and PostgreSQL. Do not replace application dependencies with mocks.

## Decisions and alternatives

| Decision | Reason |
|---|---|
| Kestrel in the test process, not TestServer. | Requests use a real loopback TCP connection. |
| One PostgreSQL instance per run; one database and API host per test. | Share engine startup cost without sharing test state. |
| Migrate a fresh template, then clone it. | Each test gets the production schema without repeating all migrations. |

## Components and data

The fixture uses Linux and PostgreSQL 16 binaries from devenv.
It starts a private cluster with a Unix socket and no PostgreSQL TCP listener.
Use `TMPDIR` for temporary resources and validate socket path length before startup.

The xUnit 2 assembly runner owns run setup and awaited teardown.
`IntegrationTestBase` manages each test through `IAsyncLifetime`: a database clone, Kestrel host, clients, and key directory.
Use dynamic loopback ports. Run at most four test classes in parallel.
Do not share an API instance, `AppDbContext`, or mutable fixture data between tests.

Inject the connection string and signing settings before production service registration.
Use isolated signing material and DataProtection keys. Do not change process-wide environment variables.

### Test stages

- Arrange: write application data through short-lived EF Core contexts; create accounts and roles through real Identity managers.
- Authentication: call the real login endpoint. Use the issued bearer token on a separate client for each actor.
- Act: send an HTTP request for public application scenarios. Do not call controllers or business services directly for these scenarios. [SDD 0027](0027-notifications.md#requirements-coverage-and-verification) allows the internal notification creation operation to run in a production service scope.
- Assert: check the HTTP result, then read committed state with a fresh `AsNoTracking` context. For denied writes, verify unchanged stored state.

Use xUnit `Assert.*`, typed requests, and `Method_OnCondition_DoesThat` names.
Mark Arrange, Act, and Assert stages with matching comments.
Group integration test folders and namespaces by feature: `Auth`, `Users`, `Roles`, `Moderation`, `Games`, `Reviews`, `StoredFiles`, `Notifications`, and `Campaigns`.
Use `Common` for cross-feature boundary checks and `Infrastructure` for shared runtime checks.
Keep reusable setup, lifecycle, and helper files in the `Unrolld.IntegrationTests` project root.
Keep feature assertions with their owner, including startup, restart, logging, and expiry checks.
Unit tests retain source-folder alignment under SDD 0013.
Fixture controls may inspect lifecycle, isolation, and resource safety directly. Do not test fixture bookkeeping alone.

### Test value and review

- Identify the application contract and concrete failure that each case detects.
- Choose the smallest boundary that detects that failure. Parameterize equivalent inputs.
- Keep HTTP, provider, persistence, atomicity, race, expiry, privacy, and cleanup checks when those boundaries matter.
- Do not repeat unit assertions without a distinct integration boundary.
- Reject fixed schema inventories, fixture self-observation, and duplicate empty-table checks.
- Remove unused helpers, historical contexts, and test data after case removal. Update affected coverage links.

### Cleanup

Bound startup commands, HTTP requests, and teardown. Missing PostgreSQL tools fail the run; they do not skip tests.
Dispose clients and the host before dropping the test database and key directory.
Release template connections before cloning. Keep the prepared template unchanged. Do not clear unrelated connection pools.
Stop PostgreSQL after the run, including failed runs. Release partially created resources after setup failure.
Report cleanup errors without losing the original test failure.

## Contracts and access control

Keep production routing, binding, validation, authentication, authorization, middleware, rate limiting, and logging.
Do not manufacture JWTs. No Admin account or password is seeded.
Use real HTTP registration for initial Admin and ordinary registration scenarios.
Keep Identity-created actors with explicit roles for other fixture setup; they do not receive automatic Admin membership.
The template contains roles only. Dedicated initial-registration tests start without users.
Use only isolated test storage, credentials, and keys. Never send email to real recipients.
Feature contracts remain in their linked PRDs and SDDs.

## Migration and rollout

Create the template from an empty database on each run. Apply every migration from `Unrolld.Data`, including production seeds.
Do not use `EnsureCreated`, InMemory, SQLite, or a separate test schema.
Each clone retains the schema, seed data, and migration history. API startup still runs `ApplyMigrations`.
Administrative SQL is limited to cluster and database lifecycle operations. Application data uses EF Core or Identity.

The shared template executes the production migration chain on every run.
Keep one empty-database API startup smoke test. Check completed migrations and the seed contract without fixed migration counts, IDs, or order.
Keep seed and credential survival checks across host restart with their feature owner.
Do not add an automated test for each migration or copy historical models for routine schema changes.
Review generated migration operations for data safety. Do not treat schema rollback as an application rollback contract.
Add a compact feature-owned transformation test only when an explicit requirement needs a distinct data-transformation or safety guarantee.
Name that guarantee and explain why current-schema behavior and shared startup coverage cannot detect its failure.

## Requirements coverage and verification

The suite tests implemented behavior without changing production contracts.

| Area | Tests |
|---|---|
| Registration, credentials, password policy, recovery, and expiry. | [Auth](../../tests/Unrolld.IntegrationTests/Auth/). |
| Assignment and effective HTTP permissions. | [Roles](../../tests/Unrolld.IntegrationTests/Roles/). |
| CRUD, access, matching, ordering, pagination, and overlapping catalog writes. | [Game systems](../../tests/Unrolld.IntegrationTests/Games/). |
| Staff queries and implemented administrative deletion. | [Users](../../tests/Unrolld.IntegrationTests/Users/). |
| Ban, lift, history, rollback, and expiry. | [Moderation](../../tests/Unrolld.IntegrationTests/Moderation/). |
| Review access, attribution, replacement, and overlapping writes. | [Reviews](../../tests/Unrolld.IntegrationTests/Reviews/). |
| Uploads, downloads, file access, storage startup, and byte cleanup. | [Stored files](../../tests/Unrolld.IntegrationTests/StoredFiles/). |
| Recipient isolation, seen status, and scheduled cleanup. | [Notifications](../../tests/Unrolld.IntegrationTests/Notifications/). |
| Campaign creation, discovery, history, and deletion coordination. | [Campaigns](../../tests/Unrolld.IntegrationTests/Campaigns/). |
| Shared list validation before reads. | [Common](../../tests/Unrolld.IntegrationTests/Common/). |
| HTTP errors, console formatting, migration startup, and fixture safety. | [Infrastructure](../../tests/Unrolld.IntegrationTests/Infrastructure/). |

The tables below define the full target. They are not a claim that every contract is implemented or covered.
Missing product behavior is not represented by skipped tests or passing assertions for the conflicting behavior.

### Account access

Source: [SDD 0002](0002-account-access.md#requirements-coverage-and-verification).
The logout and renewal change verifies sequential behavior. The broader concurrency checks below remain deferred for that change.

| PRD criterion | Design section | Target check |
|---|---|---|
| US-0001-AC-01 | Registration and login; account concurrency and atomic writes. | Verify that real Identity registration writes username, email, selected Admin or User membership, and credentials in one PostgreSQL transaction. |
| US-0001-AC-02 | Settings and validation; registration and login. | Check distinct sequential duplicate errors, normalized-name and email races, strength limits, and safe HTTP 409 on concurrent state conflicts before duplicate checks. |
| US-0001-AC-03 | Registration and login. | Check real username normalization, successful login claims, wrong passwords, and absence of a separate email-login option. |
| US-0001-AC-04 | Registration and login; JWT validation. | Check failed-password lockout, permanent and temporary bans, deletion, and disclosure only after correct password proof through HTTP. |
| US-0001-AC-05 | Renewal and revocation. | Check rotation, invalid records, replay stamp persistence, and termination commit before replay failure. Concurrent use remains deferred. |
| US-0001-AC-06 | Settings and validation; renewal and revocation. | Issue more than five credentials. Check that no count rejection, eviction, or replacement cap applies. |
| US-0001-AC-07 | Requests and responses; renewal and revocation. | Send authenticated logout without a body. Check old bearer and refresh credentials fail for that account only. |
| US-0001-AC-08 | Password change and recovery. | Check current-password proof and atomic password, stamp, and refresh changes. Check that the caller must sign in again. |
| US-0001-AC-09 | v0.1 recovery delivery. | Check that the HTTP request saves a queue row without calling SMTP. Repeat and overlap requests to verify one unchanged row per account before expiry. Check that the job removes expired emails without SMTP and a repeat request can replace an expired email before cleanup. Check uniform responses for absent, banned, deleted, and eligible accounts. |
| US-0001-AC-10 | Password change and recovery. | Check real reset tokens, invalid, expired, and reused tokens, password validation, and termination of all prior credentials. |
| US-0001-AC-11 | Settings and validation; requests and responses. | Check anonymous logout and password-change rejection. Check five real failures cause a 15-minute lockout. Check HTTP throttling. |
| US-0001-AC-12 | Settings and validation. | Check 7/8/128/129-character password boundaries, each strength category, and absence of truncation. |
| US-0001-AC-13 | Settings and validation; renewal and revocation. | Check JWT and response expiry, seven-day refresh expiry, sliding renewal, and absence of an absolute-age limit. |
| US-0001-AC-14 | Password change and recovery. | Check both recovery paths before and after ban or deletion. Include tokens issued before the restriction. |
| US-0001-AC-15 | Password change and recovery. | Check that an eligible reset clears the failed-password counter and lockout but preserves independent restrictions. |
| US-0001-AC-16 | Password change and recovery; registration and login. | Check no confirmation prerequisite, one-hour expiry, and single use with persistent DataProtection keys. |
| US-0001-AC-17 | Account concurrency and atomic writes; JWT validation. | Race login and refresh against logout, replay, password change, and reset. Also race against ban, lift, deletion, role changes, and failed-password writes. Check access cutoff. |
| US-0001-AC-18 | Error responses and secret protection. | Check captured logs and HTTP responses for recovery and SMTP secrets. Test the disabled-mode exception separately. |
| US-0001-AC-19 | Account concurrency and atomic writes; renewal and revocation. | Inject default-role, credential, password, commit, and cleanup failures. Check termination and rotation rollback and preservation of a committed rotation response. |
| US-0001-AC-20 | v0.1 recovery delivery. | Use the existing job clock and a controlled transport. Check that success removes a row and failure or cancellation leaves it pending. Check deletion removes only the account's rows. |
| US-0001-AC-21 | Renewal and revocation. | Replay just before, at, and after original expiry. Check retained rows, cleanup, and preservation of later credentials after expired replay. |
| US-0001-AC-22–23 | Registration and login; account concurrency and atomic writes. | Check role-only seeds, sequential initial registration, and a concurrent initial Admin winner with a 409 loser and no partial writes. Check that a separate resubmission creates a User. Keep failed-registration rollback, deleted or disabled ordinary accounts without an Admin, and restart checks. Source: explicit user bootstrap and single-attempt registration decisions, 2026-12-29. |
| US-0001-AC-24 | v0.1 recovery delivery. | In Production test mode, verify a usable code for an eligible account without an SMTP attempt. Check that disabled credentials are not read. |

Shared account-write checks also include:

- Use barriers for refresh/refresh, refresh/logout, refresh/replay, refresh/ban, login/deletion, reset/restriction, and role/moderation races.
- Inject failures in registration, default membership, credentials, password changes, role audit, deletion, and moderation. Check no partial result commits.
- Check bounded retries and safe terminal conflicts. Check that failed-password counters and lockout persist when the public operation fails authentication.
- Check all-role self-deletion and last-working-Admin coordination across accounts. Check that concurrent moderation leaves at most one active ban.
- Observe existing real Identity cookie and two-factor outcomes without adding features or treating those observations as new requirements.

### Role administration

Source: [SDD 0003](0003-role-administration.md#requirements-coverage-and-verification).

| PRD criterion | Design section | Target check |
|---|---|---|
| US-0002-AC-01 | Roles and membership; assignment and failure order. | Add each missing role with real Identity and PostgreSQL. Check preserved memberships, HTTP 201, and the membership Location. |
| US-0002-AC-02 | Authorization hierarchy; request and result. | Exercise anonymous, User, Moderator, and Admin callers. Check 401/403, actor context, and no unauthorized writes. |
| US-0002-AC-03 | Assignment and failure order. | Check missing account ID 404 and complete validation before Identity lookup. |
| US-0002-AC-04 | Request and result; assignment and failure order. | Check exact names, case changes, surrounding spaces, missing values, NUL, and overlong mapped input through HTTP. |
| US-0002-AC-05 | Concurrency and atomicity. | Race duplicate assignments. Check one membership and one successful audit. Repeated PUT for the committed membership returns 204. |
| US-0002-AC-06 | Durable administrative audit; existing and new credentials. | Inject membership and audit failures. Check rollback and that successful assignments preserve stamps, old JWT claims, and refresh credentials. |
| US-0002-AC-07 | Existing and new credentials. | Assign a role. Check new claims and permitted HTTP actions after real login or renewal. |
| US-0002-AC-08 | Assignment and failure order. | Check every self-assignment, including lower missing roles, using the authenticated account ID. |
| US-0002-AC-09 | Assignment and failure order; concurrency and atomicity. | Race assignment with deletion. Check no membership recreation or restored access after deletion. |
| US-0002-AC-10 | Durable administrative audit. | Check actor and target IDs, canonical role, UTC time, durable commit, deduplication, access restrictions, and no notification. |
| US-0002-AC-11 | Concurrency and atomicity. | Race assignment with issuance, revocation, password, lockout, moderation, and deletion. Check Admin coordination and exhausted retries. |
| US-0002-AC-12 | Durable administrative audit; migration and rollout. | Delete the actor or target. Verify both stored IDs stay unchanged. Check both IDs in authorized audit output and exports. Check any username field for the stored replacement and exclude former profile details. |

### Catalog management

Source: [SDD 0004](0004-game-system-management.md#requirements-coverage-and-verification).

| PRD criterion | Design section | Target check |
|---|---|---|
| US-GSM-AC-01–02 | Contracts and access control. | Check Admin and Moderator create and replace without ownership checks. Check anonymous and unrecognized-role rejection. |
| US-GSM-AC-03–05 | Components and data; contracts and access control. | Check omitted and cleared optional fields, HTTP Location, required names, length limits, and preserved `Id` and `CreatedAt`. |
| US-GSM-AC-07 | Components and data; contracts and access control. | Check later discovery access after deletion. |
| US-GSM-AC-09–10 | Components and data. | Check duplicate-name writes in PostgreSQL. Accept a length-valid cover image reference that is not an address. |
| US-GSM-AC-11 | Contracts and access control. | Check Moderator and User receive 403 on deletion. Check stored data remains unchanged. |
| US-GSM-AC-12 | Content and concurrent writes. | Check stale-copy replacement and overlapping update/delete outcomes. Do not require ETags, version rejection, or serialized outcomes. |
| US-GSM-AC-14–15 | Request fields; authentication and failures; management endpoints. | Check HTTP NUL rejection and unchanged rows. Check ordinary write rejection and retained read access. |

The staff review for US-GSM-AC-13 is not an integration test. The feature SDD retains it.

### Catalog discovery

Source: [SDD 0005](0005-game-system-discovery.md#requirements-coverage-and-verification).

| PRD criterion | Design section | Target check |
|---|---|---|
| US-GSD-AC-01–02 | Contracts and access control. | Exercise both routes with every recognized role. Check denial for anonymous callers and unrecognized roles. |
| US-GSD-AC-04 | Contracts and access control. | Check blank input, preserved spaces, and exclusion of description-only matches. |
| US-GSD-AC-07–08 | Contracts and access control. | Check all catalog sort fields and directions. Check API page-size bounds and the 100-entry limit. |
| US-GSD-AC-10 | Contracts and access control. | Check binding, invalid ranges, sorts, and offset overflow through HTTP. |
| US-GSD-AC-11 | List response and totals. | Interleave writes between count and item reads and between pages. Do not require snapshot behavior. |
| US-GSD-AC-12 | Catalog query fields; access and failures. | Reject NUL and undefined enum values, including when `SortBy` is blank. Check that rejection occurs before query execution. |

### Account discovery

Source: [SDD 0006](0006-user-discovery.md#requirements-coverage-and-verification).

| PRD criterion | Design section | Target check |
|---|---|---|
| US-0005-AC-01 | Directory contract. | Exercise both contracts with anonymous, invalid-token, roleless, User, Moderator, and Admin requests. |
| US-0005-AC-02 | Target query separation. | Check exact ordinary JSON keys and types. Check private fields only appear in the staff contract. |
| US-0005-AC-03–04 | Matching and ban status. | Check ordinary username-only and staff email matching. Check blanks, case, Unicode, spaces, exact role matching, unknown roles, combinations, and totals. |
| US-0005-AC-05 | Matching and ban status. | Use a fixed clock for active, expired, lifted, permanent, and exact-end cases. Check one evaluation time. |
| US-0005-AC-06 | Deleted entries and attribution; protected-input gate. | Check ordinary 403 and staff deleted-only, false, and default filters. Check deleted users never affect ordinary totals. |
| US-0005-AC-07–08 | Ordering and pagination. | Check permitted sorts, equal keys, default direction, ordinary email-sort denial, page bounds, empty pages, and totals during concurrent writes. |
| US-0005-AC-09 | Validation, errors, and logs. | Check 256/257-character input, NUL, enums, sorts, page bounds, and overflow through HTTP. |
| US-0005-AC-10 | Protected-input gate. | Check protected keys with varied case, empty, whitespace, false, repeated, and malformed values. Check 403 without reads. |
| US-0005-AC-11 | Deleted entries and attribution. | Check that the account keeps its ID in storage. Check the same ID and replacement username in staff deleted-only results. Search by the replacement and verify that former profile details cannot affect results or totals. |

### Account deletion

Source: [SDD 0007](0007-user-deletion.md#requirements-coverage-and-verification).

| PRD criterion | Design section | Target check |
|---|---|---|
| US-0006-AC-01–02 | Deletion endpoint; deletion flow. | Exercise the caller and target role matrix. Reject Admin targets, forged identities, and target substitution. Check authenticated self-deletion for every role. |
| US-0006-AC-03–04 | Deletion inventory and invariants; failures and transaction limits. | Check missing and repeated deletion. Seed personal fields and references. Verify the original ID and retained foreign keys stay unchanged. Check the `deleted-user-` prefix, eight random lowercase letters or digits, and normalized uniqueness. Verify removal of other account PII, normalized copies, and external logins. |
| US-0006-AC-05 | Deletion inventory and invariants; deletion flow. | Check removal of usable passwords, roles, claims, logins, Identity tokens, authenticator and recovery data, and historical refresh credentials. |
| US-0006-AC-06 | Refresh tokens and access limits. | Check HTTP login, refresh, and bearer rejection after commit. Race issuance and distinguish requests that were already running. |
| US-0006-AC-07–08 | Attribution across retained histories. | Check stored resource and participant keys, counts, content, and access. Compare participant IDs before and after deletion. Verify replacement usernames where applicable and no former profile details. Reviews must return the original `authorId` without a username. |
| US-0006-AC-09–10 | Last working Admin coordination; shared account-write coordination. | Race Admin self-deletions and other eligibility changes. Cover unusable or locked Admins. Check bounded retries, safe 409, and valid serial outcomes. |
| US-0006-AC-11 | Deletion flow; deletion inventory and invariants. | Inject failures during Identity updates, personal data cleanup, and credential changes. Force a normalized username collision, then verify a fresh suffix. Force three collisions and verify 409 with full rollback. Check null email fields and false email confirmation after success. |
| US-0006-AC-12 | Deletion flow; refresh tokens and access limits. | Check that ban, lift, reset, or expiry cannot restore a deleted account. Check unchanged state after denial. |

### Moderation

Source: [SDD 0008](0008-user-moderation.md#requirements-coverage-and-verification).

| PRD criterion | Design section | Target check |
|---|---|---|
| US-0007-AC-01–02 | Endpoints and target hierarchy; failures. | Check all role and rank pairs for ban, lift, and history. Check self-target rejection, missing actors and targets, and unchanged persisted state. |
| US-0007-AC-03 | Request validation. | Check required and blank values, 500/501-character limits, NUL, identifier limits, enum, page, and exact-end validation through HTTP. |
| US-0007-AC-04–05 | Coordinated ban creation and replacement; shared concurrency and atomicity. | Check real Identity permanent and temporary bans and persisted fields. Inject multiwrite failures and race ban/ban and ban/lift. Check replacement attribution, bounded retries, and 409. |
| US-0007-AC-06 | Access invalidation and login feedback. | Check login, refresh, and bearer rejection after commit, issuance races, and already-running requests. Check lift or expiry does not revive old credentials. |
| US-0007-AC-07–08 | Coordinated lifting and independent restrictions; active status and natural expiry. | Check lift metadata, counter reset, missing active ban, and retained independent restrictions. Check exact-end and neighboring times without lift metadata. |
| US-0007-AC-09–10 | History mapping and deletion privacy; history query and order. | Check target, issuer, and active filters. Check current details, stable identifiers, and no old-email snapshots. Check sorts, equal keys, null ends, numeric ID order, and pages. |
| US-0007-AC-11 | Access invalidation and login feedback. | Check real Identity feedback with correct and wrong passwords. Check the HTTP ten-per-minute IP limit, trusted forwarding, no queue, and 429 Problem Details. |
| US-0007-AC-12–13 | Coordinated lifting and independent restrictions; failures; history mapping and deletion privacy. | Deny writes to deleted targets during deletion races. Verify stored target, issuer, and lift actor IDs remain unchanged. Verify the same IDs in history. Check that target and issuer filters still return the matching entries and totals after deletion. |
| US-0007-AC-14–15 | Shared concurrency and atomicity; active status and natural expiry; history query and order. | Race shared account writes and check rollback, independent restrictions, and Admin access. Check one evaluation time and provider-specific expiry, Unicode, null, and numeric ID behavior. |

Access and privacy checks span these features.
Check denial without leaks in items, totals, sort order, validation, or alternate routes. Check preserved resource content and moderation text after deletion.
These checks do not add profile, ratings, appeal, catalog UI, or external-login features.

### Shared list queries

Source: [SDD 0009](0009-shared-list-queries.md#requirements-coverage-and-verification).

- Check HTTP envelope serialization, default page 1 and size 20, sizes 1–100, and empty and beyond-last pages.
- Check invalid binding, sorts, NUL, enums, and offset overflow.
- Check default sorts, both directions, blank fields, PostgreSQL numeric ID ties, Unicode case behavior, retained spaces, and nullable `BannedUntil`.
- Check separate count and item reads with interleaved writes. Do not require frozen totals or page membership.
- Check one ban-evaluation time for filtering and display, including exact expiry.
- Check ordinary-user protected filters and sorts return 403 without changing totals or items.
- Check mapped-field boundaries through HTTP and stored rows. Do not require silent truncation or address-format validation for cover images.

### API infrastructure

Source: [SDD 0010](0010-api-infrastructure.md#requirements-coverage-and-verification).

- Verify old JWTs fail after each terminating operation. Race renewal against termination with real Identity and PostgreSQL.
- Check binding, validation, 401, 403, 404, 409, 429, and 500 through HTTP. Check `application/problem+json`, status, `traceId`, and no internal details.
- Check protected directory inputs return 403 without count or item disclosure.
- Check environment-specific console formatting and default log levels. Check named password, token, and email fields in messages, state, and scopes.
- Check account-access output paths for password and recovery credential secrecy separately from formatter behavior.
- Check the eleventh request per IP in a window returns 429 without a queue. Check trusted forwarding, untrusted header rejection, and independent client IP partitions.
- Check HTTPS and protected signing material in an isolated, single-instance host. Check reset-token validity across restart with persistent DataProtection keys.
- Check rejected credential lifetimes and signing keys, including byte and multibyte boundaries, missing keys, and the development marker. Length does not establish entropy.
- Check empty-database API startup and completed migrations through the shared smoke test. Check unchanged seeds across restart in `Auth`.
- Use the shared migrated template for current-schema feature checks. Do not maintain historical migration frontiers.
- Register the intended initial Admin before public access; no seeded password-change step applies.
- Check Brevo startup inputs and recovery delivery with disposable data and a controlled transport or local SMTP endpoint. Do not send real email.
- Distinguish source configuration from actual runtime enforcement. Report blocked cases, source observations, results, and unverified deployment requirements separately.

## Open questions and risks

- Cross-request account-write coordination and atomic reset remain product gaps. The logout and replay tests cover sequential cutoff.
- Role audit, directory privacy, self-deletion, removal of account PII other than the retained ID, and independent moderation restrictions remain incomplete.
- Barriers, database failure injection, real expiry, migrations, and host restart have tests. They do not establish the missing product guarantees.
- Exact `BannedUntil == now` validation at the private ban-write clock instant is unverified. Query-time equality and neighboring expiry cases have tests.
- Abrupt process termination, live HTTPS, trusted proxy configuration, and delivery through Brevo remain separate from the automated checks.

## Implementation sequence

1. Enter the project devenv shell. The fixture starts its own PostgreSQL instance; `devenv up` is not required.
2. Run `dotnet test tests/Unrolld.IntegrationTests/Unrolld.IntegrationTests.csproj` for integration tests.
3. Run `dotnet test Unrolld.sln` for all tests.
