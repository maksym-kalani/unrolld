# Role administration — SDD 0003

- Feature: `role-administration`
- Status: Approved baseline and account ID revisions; logging revision in draft.
- Approved visible account ID revision: Draft Git blob `646fc663194ab06f08239758e2b9f6e8ec6132ac`, approved by the user.
- Approved internal account ID revision: Draft Git blob `fbf0eda22b52290d0f91f98c6e4809ffea1aaaa1`, approved by the user.
- Approved baseline: Draft Git blob `dff416bee528a5b48cdb63c4f96954b16c002f7e`, approved by the user under REVIEW-01.
- PRD: [Role administration](../prd/0002-role-administration.md)
- PRD source revision: Current PRD Git blob `4d3e1218e9895ba6a1a489b161f129c3ccce24f5`.
- Codebase inspected at: `4e76979` (baseline), `a5ae178` (internal account IDs).
- Related PRDs/SDDs: [Project standards](0001-project-standards.md); [Account access](0002-account-access.md); [User deletion](0007-user-deletion.md); [User moderation](0008-user-moderation.md); [API infrastructure](0010-api-infrastructure.md).

## Context and constraints

This SDD defines the target for US-0002 from the [confirmed register](../specification-review.md).
It replaces retrospective permissions that conflict with ROLE-01–ROLE-06.
The user approved the question-free PRD and SDD under REVIEW-01. Approval does not establish implementation completion.
This revision authorizes documentation and future task descriptions, not application changes or test execution.

[Project standards](0001-project-standards.md) remain binding.
Account access owns credential issuance and ordinary single-attempt account transactions.
Infrastructure owns JWT authentication, named policies, uniform errors, and [shared logging](0010-api-infrastructure.md#request-logging).
Deletion governs account PII removal, retention of original IDs, and the deferral of Admin self-deletion.
No role-removal, demotion, user-notification, or audit-query story is added.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Keep Admin-only additive assignment. | Existing roles remain. Removal and demotion require a separate story. | Confirmed story boundary; ROLE-01. |
| Identify targets by username. | Identity resolves names. No email or client-selected actor field is added. | Existing nonconflicting request contract; `AssignRoleAsync`. |
| Accept only exact role names. | No case folding or trimming applies to role input. | ROLE-05. |
| Reject all self-assignment and deleted targets. | Lower roles are also forbidden for self-assignment. Assignment cannot restore a deleted account. | ROLE-03 and ROLE-04. |
| Apply permissions through new login or refresh. | Issued role claims and existing sessions remain unchanged. Assignment does not rotate the security stamp. | ROLE-02. |
| Commit a durable audit with each membership addition. | Actor ID, target ID, role, and time are required. Operational logs do not replace this record. | ROLE-06; TECH-15. |
| Use one ordinary transaction per assignment. | Keep native Identity and database constraints; fail without automatic operation retries. | Current user-approved transactions-only revision. |
| Keep actor and target IDs visible after deletion. | Authorized readers can follow the audit history without copies of former profile details. | [PRD 0006, rules 13–14](../prd/0006-user-deletion.md#business-rules). |
| Defer provider and full HTTP verification. | These checks remain unexecuted. | [SDD 0014](0014-integration-test-policy.md#role-administration). |

## Components and data

### Service boundary

[AdminController](../../src/Unrolld.Api/Controllers/AdminController.cs) calls [IAuthService](../../src/Unrolld.Business/Interfaces/IAuthService.cs).
`AuthService.AssignRoleAsync` coordinates `UserManager<AppUser>`, authenticated actor context, and `AppDbContext`.
The target adds explicit actor resolution and self-target checks.
Never take the actor ID from `AssignRoleRequest`.
Only an authorized Admin boundary may call assignment.
Any future direct caller must supply equivalent authorization, not bypass the controller policy.

Keep cancellation support and safe structured operation logging under SDD 0001.
Do not log request bodies, headers, raw queries, or old identity details.
Membership and audit changes belong in business service logic, not controller code.

### Roles and membership

[AppRoles](../../src/Unrolld.Business/Models/Auth/AppRoles.cs) defines `Admin`, `Moderator`, and `User`.
Use the exact allowlist for assignment, not role rank or a case-insensitive comparison.
[AppUserRole](../../src/Unrolld.Data/Entities/AppUserRole.cs) remains the Identity string-key join entity.
Retain its composite account/role key and required relationships.
Successful assignment adds exactly one missing membership and removes none.
No role seed changes or custom roles are required.

### Durable administrative audit

Persist the successful addition in a separate administrative audit record.
Required values are actor account ID, target account ID, canonical added role, and UTC change time.
Use authenticated actor identity and the resolved target ID, not supplied display text.
Store no password, token, old email snapshot, or request body in the audit.
No user notification is sent.

The audit and membership addition commit in the same database transaction.
If audit persistence fails, roll back the role addition.
If membership persistence fails, create no successful-change audit record.
Do not replay the operation automatically or duplicate successful-change records.
Protect audit storage through the administrative access boundary; do not expose it through ordinary account discovery.
This story adds no audit-read endpoint or wider staff permission.

[Account deletion](0007-user-deletion.md#attribution-across-retained-histories) keeps both audit participant IDs unchanged in storage.
Check `DeletedAt` separately for the actor and the target.
Keep both original IDs in authorized audit output, exports, and existing filters.
Where output includes a deleted participant's username, use the stored replacement. Do not show former profile details.
Do not implement privacy by storing historical identity snapshots elsewhere.
No retention duration, log cleanup period, or backup policy is selected here.

### Concurrency and atomicity

Use the [account transaction contract](0002-account-access.md#account-concurrency-and-atomic-writes).
Begin one ordinary transaction. Check current actor validity, Admin membership, target deletion, self-targeting, and existing membership.
Check the direct Identity result. Commit related writes together or roll back on failure.
Native Identity concurrency and existing database constraints remain. Do not rotate the security stamp for additive assignment.
Do not use a custom revision, coordinator, synthetic actor write, or automatic retry.
The membership composite key prevents duplicate rows. Expected native conflicts expose no internal details.
Stronger role/access/moderation/deletion interleaving and proof revalidation guarantees are deferred, not claimed by ordinary transactions.

The [deletion SDD](0007-user-deletion.md) defers Admin self-deletion and rejects every Admin membership with HTTP 403 without persisted changes.
No cross-account working-Admin runtime guarantee applies while all Admin deletion is forbidden.
Keep shared `AdminAvailability` and custom account revisions out of runtime.
No process-local lock, CAS, Serializable isolation, or handwritten SQL replaces the removed protocol.

## Contracts and access control

### Request and result

| Contract | Target |
|---|---|
| Method and route | `POST api/admin/assign-role`. |
| Body | `AssignRoleRequest` with required `UserName` and `Role`. |
| Username validation | Maximum 256 characters, aligned with storage. Existing Identity normalization remains. |
| Role validation | Exactly `Admin`, `Moderator`, or `User`; no trimming or case normalization. |
| Text validation | Reject NUL and overlong mapped fields before persistence. No silently normalized invalid role is accepted. |
| Actor | Authenticated `sub`, never a request field. |
| Authorization | `AppPolicies.RequireAdmin`. |
| Success | 204 after membership and durable audit commit, without a response body. |

No auth rate-limit attribute currently covers `AdminController`.
The selected authentication limiter is not automatically a role-assignment limiter.
This target adds no new numeric assignment rate limit.

### Assignment and failure order

Keep current input-validation order. Validate the request and normalized identity values before database work.

1. Begin one ordinary transaction.
2. Resolve the authenticated actor. Check current stamp, eligibility, and Admin membership.
3. Resolve the target username. If missing, return 404.
4. Reject self-targeting for every role.
5. Reject a deleted target before membership persistence.
6. If membership already exists, return 409.
7. Add the missing membership and verify the direct Identity result.
8. Save related changes and commit before returning 204.

Durable audit storage remains a separate unfinished target; this simplification does not add it.

| Condition | Target HTTP result |
|---|---|
| Missing authentication, actor, or valid bearer | 401. |
| Caller lacks Admin access | 403. |
| Admin targets their own account | 403. |
| Target does not exist | 404. |
| Invalid model, role spelling, casing, surrounding spaces, NUL, or mapped length | 400. |
| Deleted target, existing membership, or native concurrency conflict | 409 without automatic retry. |
| Other expected Identity validation failure | Safe 400, without internal store details. |
| Unexpected persistence or audit failure | Generic 500 after rollback. |
| Successful atomic membership and audit addition | 204. |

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
Native Identity concurrency state is separate from security-stamp revocation.
After successful assignment, new login or refresh reads current memberships and includes the added role.
Stronger ordering of login/refresh already executing during assignment is deferred.
A later eligible issuance observes the committed role addition.
Independent logout, replay, password, ban, or deletion transitions can still terminate access under their own contracts.
There is no role-removal or demotion flow in this story.

## Migration and rollout

This documentation revision changes no schema, memberships, credentials, code, or production state.
Durable audit storage remains future work. This simplification adds no audit entity or shared coordination schema.
Use new migrations rather than rewriting deployed migrations.
Do not invent historical assignment actors or timestamps when initializing audit storage.
New successful assignments require complete audit records once this target ships.

Role names, role seeds, membership keys, and the route remain compatible.
Self-assignment and deleted-target requests now fail; clients must handle the defined failures.
Existing credentials need no replacement solely for additive-role assignment.
No `sid`, logical-session, count-cap, role-removal, or user-notification migration is selected.

Verify that deletion preserves both stored participant IDs and removes copied personal data.
Check audit output for each deleted participant.
No separate retention duration can be inferred from durability or current storage.
Admin self-deletion remains deferred; it requires separate design and verification before release.

## Requirements coverage and verification

The deferred checks for `US-0002-AC-01` through `US-0002-AC-12` are in [SDD 0014](0014-integration-test-policy.md#role-administration).

### Current implementation evidence

These facts describe source at the recorded revision. They do not override the target contract.

| Source | Observed implementation and target gap |
|---|---|
| [AdminController](../../src/Unrolld.Api/Controllers/AdminController.cs), lines 8–18. | Uses the Admin policy and returns 204. It has no auth-limiter attribute. |
| [AssignRoleRequest](../../src/Unrolld.Business/Models/Auth/AssignRoleRequest.cs). | Shared validation checks mapped input, NUL, and exact allowed roles before database work. |
| [AuthService](../../src/Unrolld.Business/Services/AuthService.cs). | Request validation precedes current actor and target lookup; duplicate checks precede Identity addition. |
| `AuthService.AssignRoleAsync` in the PR20 candidate. | Checks current actor, Admin role, self-targeting, deletion, existing membership, and direct Identity result within one ordinary transaction. No automatic retries or durable audit storage. |
| [AppUserRoleConfiguration](../../src/Unrolld.Data/Configurations/AppUserRoleConfiguration.cs); [model snapshot](../../src/Unrolld.Data/Migrations/AppDbContextModelSnapshot.cs). | Maps required relationships, composite membership key, and account concurrency stamp. This does not prove coordinated assignment races. |
| [AuthorizationExtensions](../../src/Unrolld.Api/Extensions/AuthorizationExtensions.cs), lines 9–15. | Defines the Admin/Moderator/User effective policy hierarchy. |
| `AuthService`, lines 249–265; [bearer events](../../src/Unrolld.Api/Auth/ProblemDetailsJwtBearerEvents.cs), lines 13–30. | Issuance reads current roles. Bearer validation checks the stored stamp without reloading roles into issued JWT claims. |
| [UsersService](../../src/Unrolld.Business/Services/UsersService.cs) in the PR20 candidate. | Retains the original ID and participant references, stores a random replacement, and removes other account PII and credentials. User/Moderator self-deletion is available; any Admin self-deletion is forbidden. |
| [Exception middleware](../../src/Unrolld.Api/Middleware/ExceptionHandlingMiddleware.cs); [ProblemDetailsHelper](../../src/Unrolld.Api/Errors/ProblemDetailsHelper.cs). | Maps business failures and adds trace IDs. Other HTTP error paths still need the selected uniform contract. |

### Existing test definitions and limits

[AuthServiceTests](../../tests/Unrolld.Business.Tests/Services/AuthServiceTests.cs) checks assignment validation, missing targets, existing membership, Identity calls, and direct failures.
[AssignmentTests](../../tests/Unrolld.IntegrationTests/Roles/AssignmentTests.cs) checks current role behavior through real HTTP and PostgreSQL.
[AccountWriteTests](../../tests/Unrolld.IntegrationTests/Auth/AccountWriteTests.cs) checks single-attempt rollback on injected native conflicts.
The current fixture mocks Identity, the database facade, and its query provider without running infrastructure.

[AdminControllerTests](../../tests/Unrolld.Api.Tests/Controllers/AdminControllerTests.cs) contains `AssignRole_OnSuccess_ReturnsNoContent`.
It calls the action directly with a substituted service.
It does not establish authorization, automatic model validation, middleware errors, or actual persistence.
`LoginAsync_OnSuccess_ReturnsTokensWithCorrectClaims` checks substituted role issuance, not assignment followed by real login or refresh.

These definitions do not prove PostgreSQL races, transaction rollback, persisted audit, real Identity stamps, old JWT behavior, or complete HTTP enforcement.
The register records an earlier unit-test run. This revision reports no fresh test results.

## Open questions and risks

### Decision state

No role-policy question remains unanswered.
The user approved the question-free documents under REVIEW-01.
TECH-12's deferred SMTP refinement belongs to account recovery and does not add role notifications.

### Known implementation gaps

Durable administrative audit and its atomic membership/audit contract remain unfinished. Actor, self-target, and deleted-target checks are implemented.
Stronger account interleaving guarantees are deferred. Current writes use one ordinary transaction without automatic retries.
Deletion-safe audit attribution remains a cross-feature dependency. Shared working-Admin coordination is deferred with Admin self-deletion.
Assignment checks current actor authorization in the service as well as the controller policy.
Cancellation and safe structured operation logging remain standards gaps, not approved exceptions.

### Verification limits

Existing unit fixtures do not prove live persistence, HTTP authorization, conflict mapping, or unchanged real Identity security stamps.
No production audit access, retention configuration, deleted-identity cleanup, or last-working-Admin behavior was verified.
These are engineering and verification gaps, not additional unanswered policy choices.

## Implementation sequence

The sequence records required future work and authorizes no implementation during this revision.

1. Use ordinary single-attempt account transactions without custom coordination; keep Admin self-deletion deferred.
2. Add durable audit storage and deletion-safe participant references through new migrations.
3. Add authenticated actor resolution, all-role self-target rejection, deleted-target rejection, and storage-aligned validation.
4. Commit related assignment writes together with checked direct Identity results, without automatic retries.
5. Preserve duplicate 409 behavior under races and map expected failures without provider details.
6. Preserve existing security stamps and credentials while including new roles after login or refresh.
7. Apply cancellation support, safe operation logging, and uniform Problem Details without adding user notifications.
8. Review deletion verification gaps before release; do not mark deferred Admin self-deletion as implemented.
