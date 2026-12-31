# Role administration — SDD 0003

- Feature: `role-administration`
- Status: Approved baseline and account ID revisions; logging revision in draft.
- Approved visible account ID revision: Draft Git blob `646fc663194ab06f08239758e2b9f6e8ec6132ac`, approved by the user.
- Approved internal account ID revision: Draft Git blob `fbf0eda22b52290d0f91f98c6e4809ffea1aaaa1`, approved by the user.
- Approved baseline: Draft Git blob `dff416bee528a5b48cdb63c4f96954b16c002f7e`, approved by the user under REVIEW-01.
- PRD: [Role administration](../prd/0002-role-administration.md)
- PRD source revision: Approved PRD Git blob `3ad7e6f9edacfa35f1b0d1b00c2d3208152de7fc`.
- Codebase inspected at: `4e76979` (baseline), `a5ae178` (internal account IDs).
- Related PRDs/SDDs: [Project standards](0001-project-standards.md); [Account access](0002-account-access.md); [User deletion](0007-user-deletion.md); [User moderation](0008-user-moderation.md); [API infrastructure](0010-api-infrastructure.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

This SDD defines the target for US-0002 from the [confirmed register](../specification-review.md).
It replaces retrospective permissions that conflict with ROLE-01–ROLE-06.
The user approved the question-free PRD and SDD under REVIEW-01. Approval does not establish implementation completion.
The later assignment decision authorizes trusted actor guards and durable audit in one single-attempt transaction.
It replaces the shared coordination and retry design for this operation.

[Project standards](0001-project-standards.md) remain binding.
Account access owns credential issuance. This change does not alter its transaction boundaries.
Infrastructure owns JWT authentication, named policies, uniform errors, and [shared logging](0010-api-infrastructure.md#request-logging).
Deletion governs account PII removal and retention of internal IDs.
Last-working-Admin coordination is outside this change.
No role-removal, demotion, user-notification, or audit-query story is added.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Keep Admin-only additive assignment. | Existing roles remain. Removal and demotion require a separate story. | Confirmed story boundary; ROLE-01. |
| Identify targets by account ID. | Identity resolves the stable target ID. The route contains the ID and exact role name. | Approved resource-route revision. |
| Accept only exact role names. | No case folding or trimming applies to role input. | ROLE-05. |
| Reject all self-assignment and deleted targets. | Lower roles are also forbidden for self-assignment. Assignment cannot restore a deleted account. | ROLE-03 and ROLE-04. |
| Apply permissions through new login or refresh. | Issued role claims and existing sessions remain unchanged. Assignment does not rotate the security stamp. | ROLE-02. |
| Commit a durable audit with each membership addition. | Actor ID, target ID, role, and time are required. Operational logs do not replace this record. | ROLE-06; TECH-15. |
| Use one ordinary EF transaction without retries. | Identity and audit share `AppDbContext`. Native Identity concurrency and membership constraints protect writes; expected conflicts return safe 409. | Later transaction-only assignment decision. |
| Keep actor and target IDs visible after deletion. | Authorized readers can follow the audit history without copies of former profile details. | [PRD 0006, rules 13–14](../prd/0006-user-deletion.md#business-rules). |
| Use focused provider and HTTP checks for assignment. | Broader account ordering and deployed-system checks remain separate. | [SDD 0014](0014-integration-test-policy.md#role-administration). |

## Components and data

### Service boundary

[UserRolesController](../../src/Unrolld.Api/Controllers/UserRolesController.cs) calls [IAuthService](../../src/Unrolld.Business/Interfaces/IAuthService.cs).
`AuthService.AssignRoleAsync` coordinates `UserManager<User>`, authenticated actor context, and `AppDbContext`.
The target adds explicit actor resolution and self-target checks.
Never take the actor ID from `AssignRoleRequest`.
Require `AppPolicies.RequireAdmin` through `IAuthContext` at the service boundary.
Resolve the actor through `GetCurrentUserAsync`. Reject a deleted actor or an actor without current Admin membership.
Never rely only on the controller policy.

The controller forwards request cancellation through `IAuthService`.
The service checks cancellation before lookup, membership lookup, and the Identity membership write.
After the Identity write, persist the audit in the same transaction with the request token.
Check cancellation before commit. A cancelled operation must not leave a partial membership or audit.
Starts use Debug logs. Completed outcomes use Information logs with only operation and outcome fields.
An existing membership has the unchanged outcome. A new membership has the succeeded outcome.
Do not log request bodies, headers, raw queries, or old identity details.
Membership and audit changes belong in business service logic, not controller code.

### Roles and membership

[AppRoles](../../src/Unrolld.Business/Models/Auth/AppRoles.cs) defines `Admin`, `Moderator`, and `User`.
Use the exact allowlist for assignment, not role rank or a case-insensitive comparison.
[AppUserRole](../../src/Unrolld.Data/Entities/AppUserRole.cs) remains the Identity numeric-key join entity.
Retain its composite account/role key and required relationships.
Successful assignment adds exactly one missing membership and removes none.
No role seed changes or custom roles are required.

### Durable administrative audit

Persist each successful addition in `RoleAssignmentAudits` through `RoleAssignmentAudit`.
Use a database-generated `long` ID, actor account ID, target account ID, canonical role, and UTC assignment time.
Both account foreign keys use `DeleteBehavior.Restrict`. Soft deletion keeps the original IDs.
The record has no profile snapshots and no navigation into ordinary account responses.
Use authenticated actor identity and the resolved target ID, not supplied display text.
Store no password, token, old email snapshot, or request body in the audit.
No user notification is sent.

The audit and membership addition commit in the same database transaction.
If audit persistence fails, roll back the role addition.
If membership persistence fails, create no successful-change audit record.
Existing memberships produce no write or successful-change record. There is no automatic retry.
Protect audit storage through the administrative access boundary; do not expose it through ordinary account discovery.
This story adds no audit-read endpoint or wider staff permission.

[Account deletion](0007-user-deletion.md#attribution-across-retained-histories) keeps both audit participant IDs unchanged in storage.
Check `DeletedAt` separately for the actor and the target.
Keep both original IDs in authorized audit output, exports, and existing filters.
Where output includes a deleted participant's username, use the stored replacement. Do not show former profile details.
Do not implement privacy by storing historical identity snapshots elsewhere.
No retention duration, log cleanup period, or backup policy is selected here.

### Concurrency and atomicity

Begin one transaction before actor, target, and membership checks. Keep Identity and audit on the same scoped context.
Validate the complete request before database access. Check each Identity result.
`AddToRoleAsync` uses the native account concurrency stamp. Do not add a coordinator, custom SQL, or retry.
Do not rotate the security stamp.

An existing membership returns 204 without a write or audit. Concurrent requests can observe that membership and return 204.
If concurrent writes cannot complete safely, return 409 without partial membership or audit changes.
Identity `UserAlreadyInRole` observes an existing membership before a write and returns 204 without an audit.
Map Identity `ConcurrencyFailure`, EF concurrency failures, and the membership key's unique violation to the safe account conflict.
Map PostgreSQL serialization failures and deadlocks to the same conflict, including failures at commit.
Do not expose provider details. Keep the original exception and stack in structured server diagnostics before conflict translation.
For other Identity result failures, log error codes only. Do not log Identity descriptions or request values.
Unexpected persistence or audit failures remain generic 500 responses.

The composite membership key permits only one membership. Only a committed addition has a successful-change audit.
[Task #41](0007-user-deletion.md#shared-account-write-coordination) forbids deletion of Admin accounts. It does not add cross-account coordination for Admin access.
An Admin membership does not grant access to a deleted, banned, or otherwise ineligible account.
Broader cross-request ordering and last-working-Admin coordination are not part of this transaction-only change.

## Contracts and access control

### Request and result

| Contract | Target |
|---|---|
| Method and route | `PUT /api/users/{userId}/roles/{role}`. |
| Input | Bind required `UserId` and `Role` through `[FromRoute] AssignRoleRequest`. No body is required. |
| Account ID validation | Require a positive `long`. Use invariant decimal text with `FindByIdAsync`. |
| Role validation | Exactly `Admin`, `Moderator`, or `User`; no trimming or case normalization. |
| Text validation | Reject NUL and overlong mapped fields before persistence. No silently normalized invalid role is accepted. |
| Actor | Authenticated `sub`, never a request field. |
| Authorization | `AppPolicies.RequireAdmin`. |
| New membership | 201 with the membership URI in `Location`, without a response body. |
| Existing membership | 204 without a write, response body, or new successful-change audit record. |

No auth rate-limit attribute currently covers `UserRolesController`.
The selected authentication limiter is not automatically a role-assignment limiter.
This target adds no new numeric assignment rate limit.

### Assignment and failure order

The full HTTP pipeline validates required fields before service logic.
Validate the complete route request before Identity access. Resolve the target through `FindByIdAsync`.

1. Validate the complete route request, including the exact role name.
2. Resolve the authenticated actor and target account ID.
3. If the target is missing, return 404.
4. Reject self-targeting for every role.
5. Reject a deleted target before membership persistence.
6. Keep the actor, target, and membership checks inside the single-attempt transaction.
7. If membership already exists, return 204 without a write or successful-change audit.
8. Add the missing membership and verify the Identity result.
9. Persist the administrative audit in the same context and transaction.
10. Commit the new membership before returning 201 with its `Location`.

| Condition | Target HTTP result |
|---|---|
| Missing authentication, actor, or valid bearer | 401. |
| Caller lacks Admin access | 403. |
| Admin targets their own account | 403. |
| Target does not exist | 404. |
| Invalid model, role spelling, casing, surrounding spaces, NUL, or mapped length | 400. |
| Existing membership | 204 without another membership write. |
| Deleted target or unsafe concurrent write | 409. |
| Other expected Identity validation failure | Safe 400, without internal store details. |
| Unexpected persistence or audit failure | Generic 500 after rollback. |
| Successful atomic membership and audit addition | 201 with membership `Location`. |

Use shared Problem Details with `application/problem+json`, `status`, `title`, `type`, and `traceId`.
Authentication, authorization, validation, conflict, and unexpected-error paths must use that contract.
HTTP logs remain separate from the durable administrative audit.

### Authorization hierarchy

| Policy | Accepted roles |
|---|---|
| `RequireAdmin` | `Admin`. |
| `RequireModerator` | `Admin`, `Moderator`. |
| `RequireUser` | `Admin`, `Moderator`, `User`. |

Policies define inherited effective permissions without creating extra membership rows.
A Moderator cannot assign roles even when the target has lower rank.
The self-assignment prohibition applies to Admin, Moderator, and User additions equally.
No new target-rank restriction replaces the confirmed additive-assignment rules.

### Existing and new credentials

Assignment alone does not issue credentials, revoke refresh credentials, or rotate the security stamp.
Existing JWT role claims remain unchanged.
JWT stamp validation must not confuse account concurrency revisions with security-stamp revocation.
After successful assignment, new login or refresh reads current memberships and includes the added role.
Stronger ordering for login/refresh already executing during assignment remains deferred.
A later eligible issuance observes the committed role addition.
Independent logout, replay, password, ban, or deletion transitions can still terminate access under their own contracts.
There is no role-removal or demotion flow in this story.

## Migration and rollout

Add audit storage through one new migration. Do not change account concurrency schema.
Use new migrations rather than rewriting deployed migrations.
Do not invent historical assignment actors or timestamps when initializing audit storage.
New successful assignments require complete audit records once this target ships.

Clients replace `POST /api/admin/assign-role` and its JSON body with the bodyless resource PUT.
The former route has no alias or redirect. Clients supply the account ID instead of the username.
A new membership returns 201; an existing membership returns 204 instead of 409.
Role names, role seeds, membership keys, and existing credentials remain compatible.
This route and input change requires no database migration.
Self-assignment and deleted-target requests now fail; clients must handle the defined failures.
Existing credentials need no replacement solely for additive-role assignment.
No `sid`, logical-session, count-cap, role-removal, or user-notification migration is selected.

Verify that deletion preserves both stored participant IDs and removes copied personal data.
Check audit output for each deleted participant.
No separate retention duration can be inferred from durability or current storage.
This change does not establish shared last-working-Admin protection.

## Requirements coverage and verification

The deferred checks for `US-0002-AC-01` through `US-0002-AC-12` are in [SDD 0014](0014-integration-test-policy.md#role-administration).

### Current implementation evidence

These facts describe source at the recorded revision. They do not override the target contract.

| Source | Observed implementation and target gap |
|---|---|
| [UserRolesController](../../src/Unrolld.Api/Controllers/UserRolesController.cs), lines 8–18. | Uses the Admin policy. A new membership returns 201 with Location; a repeated assignment returns 204. |
| [AssignRoleRequest](../../src/Unrolld.Business/Models/Auth/AssignRoleRequest.cs). | Requires a positive numeric account ID and exact role from the route. The role rejects NUL and retains its storage-aligned maximum. |
| [AuthService](../../src/Unrolld.Business/Services/AuthService.cs). | Validates the request, resolves the account ID, and returns a creation flag. Existing membership causes no write. |
| `AuthService.AssignRoleAsync`. | Requires a trusted current Admin, rejects self/deleted targets, and commits membership and audit in one transaction. Expected write conflicts return safe 409 without a retry. |
| [AppUserRoleConfiguration](../../src/Unrolld.Data/Configurations/AppUserRoleConfiguration.cs); [model snapshot](../../src/Unrolld.Data/Migrations/AppDbContextModelSnapshot.cs). | Maps required relationships, composite membership key, and account concurrency stamp. This does not prove coordinated assignment races. |
| [AuthorizationExtensions](../../src/Unrolld.Api/Extensions/AuthorizationExtensions.cs), lines 9–15. | Defines the Admin/Moderator/User effective policy hierarchy. |
| `AuthService`, lines 249–265; [bearer events](../../src/Unrolld.Api/Auth/ProblemDetailsJwtBearerEvents.cs), lines 13–30. | Issuance reads current roles. Bearer validation checks the stored stamp without reloading roles into issued JWT claims. |
| [UsersService](../../src/Unrolld.Business/Services/UsersService.cs), lines 83–118. | Deletion removes roles but uses the account ID in replacement names and addresses. It lacks self-service and last-working-Admin coordination. |
| [Exception middleware](../../src/Unrolld.Api/Middleware/ExceptionHandlingMiddleware.cs); [ProblemDetailsHelper](../../src/Unrolld.Api/Helpers/ProblemDetailsHelper.cs). | Maps business failures and adds trace IDs. Other HTTP error paths still need the selected uniform contract. |

### Existing test definitions and limits

[AuthServiceTests](../../tests/Unrolld.Business.Tests/Services/AuthServiceTests.cs) covers assignment validation, normalization rejection, missing accounts, and membership outcomes.
It checks successful addition, existing membership without a write, and failed Identity addition with substitutes.
[AssignmentTests](../../tests/Unrolld.IntegrationTests/Roles/AssignmentTests.cs) checks persisted membership, access, credential behavior, and a persistence failure.

[UserRolesControllerTests](../../tests/Unrolld.Api.Tests/Controllers/UserRolesControllerTests.cs) checks new and existing membership results.
It calls the action directly with a substituted service.
It does not establish authorization, automatic model validation, middleware errors, or actual persistence.
The integration cases check assignment followed by real login or refresh and the behavior of existing JWTs.

Assignment tests cover persisted actor attribution, sequential duplicate deduplication, and rollback on membership, audit, and commit failure.
Focused concurrent-addition checks cover membership integrity and safe conflicts.
The duplicate-addition check also verifies the original provider exception in server logs and safe HTTP details.
These definitions do not prove broader account ordering. Execution results are reported separately.

## Open questions and risks

### Decision state

The ticket requests duplicate 409, but the approved PUT contract requires existing-membership 204.
Keep 204 without another write or audit pending an explicit answer.
An unsafe concurrent write can return 409 under the single-attempt decision.
The user approved the baseline documents under REVIEW-01.
TECH-12's deferred SMTP refinement belongs to account recovery and does not add role notifications.

### Known implementation gaps

The service checks trusted Admin authority and actor/target eligibility and writes a durable audit atomically.
Shared account ordering and last-working-Admin coordination remain outside this change.
No audit-read endpoint is added. Future administrative reads must use current replacement usernames.
Cancellation and safe structured operation logging are implemented. Identity methods have no request-token overload. Operational logs do not replace the durable audit.

### Verification limits

Unit fixtures do not prove live persistence or HTTP authorization.
Focused integration cases check durable attribution, rollback, membership conflicts, participant IDs after deletion, and unchanged security stamps and refresh records.
Production audit access, retention configuration, former-profile cleanup, and last-working-Admin behavior remain separate checks.
These limits do not establish stronger cross-request ordering.

## Implementation sequence

1. Establish the missing durable audit with a compiling, failing legitimate-assignment regression.
2. Add trusted actor guards, audit storage, and a new migration without changing migration history.
3. Commit membership and audit together in one single-attempt transaction with safe conflict mapping.
4. Preserve 204 for existing memberships and preserve security stamps and credentials.
5. Verify actor attribution, deduplication, rollback, and safe concurrent additions with isolated data.
6. Keep broader ordering, audit-read endpoints, and last-working-Admin coordination outside this change.
