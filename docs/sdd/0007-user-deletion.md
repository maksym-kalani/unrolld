# User deletion — SDD 0007

- Feature: `user-deletion`
- Status: Approved baseline, account ID, and task #41 revisions. The logging revision remains in draft.
- Approved task #41 revision: Git blob `73f2b5032f5b8d432fb98025f2b8d616978da8bf`, approved by the user before the migration exclusion.
- Scope source: [Unrolld task #41](https://todo.laufin.xyz/tasks/267).
- Approved visible account ID revision: Draft Git blob `32919035b114d8181e5b5b82825871001fff663a`, approved by the user.
- Approved internal account ID revision: Draft Git blob `33b080f6590d464e89ab9ecfb85497f8c321444e`, approved by the user.
- Approved baseline: Draft Git blob `388711045fd81aaf78493443634b3a0220df1b93`, approved by the user under REVIEW-01.
- PRD: [User deletion PRD](../prd/0006-user-deletion.md)
- PRD source revision: Git blob `87029a0a4ce5351d481727f5b1c8200f0a823a8f` for task #41 with the approved migration exclusion.
- Codebase inspected at: `31b9bc7beecceed80fe14afaac8ce8ebb5b6f8e8` (`origin/develop`).
- Related PRDs/SDDs: [Project standards](0001-project-standards.md); [Account access](0002-account-access.md); [Role administration](0003-role-administration.md); [API infrastructure](0010-api-infrastructure.md); [User discovery](0006-user-discovery.md); [User moderation](0008-user-moderation.md).

## Context and constraints

Administrative deletion and self-service deletion keep the original account ID and all account references in retained records.
Deletion removes all other account PII and prevents further access.
Authorized readers see the original account ID. Username fields show the stored replacement.
Deletion does not inspect retained content for PII or define log or backup retention.

### Baseline code evidence

[UsersController](../../src/Unrolld.Api/Controllers/UsersController.cs) exposes only `DELETE /api/users/{id}` under `RequireAdmin` for account deletion.
[UsersService](../../src/Unrolld.Business/Services/UsersService.cs) rejects self-targets. It does not check current Admin authority or deny targets with Admin membership.
It distinguishes missing targets from deleted targets. Its transaction checks Identity results and keeps the account row.
It removes the password and roles, clears selected profile fields, and disables two-factor authentication.
It sets permanent Identity lockout and `DeletedAt`, revokes active refresh records, and applies private-data and campaign cleanup.

Local HTTP and PostgreSQL checks returned 404 for `DELETE /api/users/me` as User and as Moderator.
Administrative deletion of an eligible account returned 204 and kept the account ID.
The row kept the ID-derived username and email. A test claim, an external login, and an Identity token remained.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Keep `User.Id` and all account references in retained records. | Foreign keys stay valid. The ID can still link records. | [PRD 0006, rules 8 and 12–14](../prd/0006-user-deletion.md#business-rules). |
| Use eight random lowercase letters or digits. | The existing unique index prevents duplicate normalized usernames. A collision fails the request without partial changes. | Existing suffix decision and task #41. |
| Clear email after the last Identity operation. | Identity requires email during validation. Active account validation stays unchanged. | The user selected a final tracked write in the deletion transaction. |
| Keep content, logs, and backups outside account-field cleanup. | Do not inspect retained content for PII. This design sets no log or backup retention period. | USER-02. |
| Check current roles in the service. Do not delete accounts with Admin membership. | The controller policy alone cannot protect direct service callers. Any Admin membership prevents deletion. | Task #41. Reuse the persisted-role check in [BansService](../../src/Unrolld.Business/Services/BansService.cs), not the rank comparison. |
| Use `DELETE /api/users/me` for self-deletion. | The authenticated actor supplies the only target. The action accepts no target ID. | The user approved the route for task #41. |
| Reuse the existing deletion transaction. Use one attempt. | Account cleanup, access revocation, and the deletion marker must commit together. No new coordination or automatic retry is necessary. | TECH-15 and the narrower scope in task #41. |

## Components and data

### Deletion inventory and invariants

Keep the `User` row and its original `Id`. Set `DeletedAt` to the UTC deletion time.
Do not delete the row, reassign resources, or clear participant foreign keys.
A missing row identifies an unknown account. A non-null `DeletedAt` identifies an already-deleted account.

| Data class | Required result and inventory work |
|---|---|
| Account fields | Keep the original ID and permitted metadata, such as creation time. Replace the username. Remove former personal values, normalized copies, and copied personal data. |
| Profile links and picture | Remove profile links and retire current profile picture metadata in the transaction. Keep existing blob cleanup after commit. |
| Favorites and wishlist | Remove entries, including those for soft-deleted game systems. Disable only `SoftDelete` for this cleanup. See [SDD 0022](0022-profile-favorite-games.md#validation-and-writes) and [SDD 0043](0043-game-wishlists-and-selection-counts.md#wishlist-writes-and-account-deletion). |
| Notifications, recaps, and pending email | Remove private rows for the deleted recipient or owner. Keep rows for other accounts. See [SDD 0027](0027-notifications.md), [SDD 0045](0045-personal-yearly-play-recap.md#atomic-save-and-deletion), and [SDD 0002](0002-account-access.md#v01-recovery-delivery). |
| Campaign invitations and follows | Remove pending invitations to or from the deleted account. Keep final decisions. Remove follows in both directions. See [SDD 0034](0034-campaign-invitations.md#responding-and-account-deletion) and [SDD 0030](0030-user-follows.md#follow-and-unfollow-writes). |
| Campaigns and characters | Keep campaign and character records, pictures, participant IDs, and earlier history. Close active periods and apply existing master succession and completion rules. See [SDD 0033](0033-campaign-participation-and-master-transfer.md#account-deletion) and [SDD 0036](0036-campaign-characters.md#character-writes-and-participation-changes). |
| Identity roles and credentials | Remove role memberships, claims, external logins, and stored Identity tokens. Remove the password, authenticator keys, and recovery material. Disabling two-factor authentication alone does not remove its stored credentials. |
| Refresh records and security state | Revoke active refresh records. Check active, expired, rotated, and revoked records for usable credentials and copies of account PII. |
| Reviews and other retained resources | Keep author, owner, and uploader references. Keep resource content and visibility. Do not remove retained files that the account uploaded. |
| Bans, moderation history, and administrative audit | Keep participant IDs and ban state. Remove copied personal details, including historical email snapshots. Check each participant separately. |
| Logs and backups | No new cleanup or retention period applies. Follow shared credential-safe logging requirements. |

[User](../../src/Unrolld.Data/Entities/User.cs) inherits Identity fields.
[AppDbContext](../../src/Unrolld.Data/AppDbContext.cs) includes claims, logins, tokens, roles, refresh records, bans, reviews, and stored files.
These are inventory inputs, not evidence about the contents of a deployed database.

### Replacement username and email

Generate `deleted-user-` followed by eight random characters from `abcdefghijklmnopqrstuvwxyz0123456789`.
Do not derive the suffix from the account ID or former profile details.
Reject a candidate that matches the former normalized username. Use Identity to set and normalize the replacement.
Keep the stored replacement stable. The unique `UserNameIndex` covers active and deleted accounts.

Treat the Identity duplicate username result and a PostgreSQL unique violation on `UserNameIndex` as name collisions.
On a collision or a match with the former normalized username, roll back and return a safe 409.
Do not generate another candidate within the same request.
Do not classify unrelated failures as name collisions.

[Identity configuration](../../src/Unrolld.Data/Extensions/ServiceCollectionExtensions.cs) sets `RequireUniqueEmail` to true.
Keep that setting for active accounts. Complete the Identity writes before clearing the email.
In the same transaction, set `Email` and `NormalizedEmail` to null and `EmailConfirmed` to false on the tracked account.
Save the tracked account with its concurrency check. Do not call further Identity updates for that account after clearing email.

### Deletion flow

The administrative and self-service paths share one atomic cleanup operation after their separate authorization checks.

1. Resolve the actor through `IAuthContext`. Use that actor as the self-service target. For administrative deletion, validate the route ID and resolve the selected target.
2. Check the actor's current eligibility and persisted roles. Check the target's roles before the first write. Deny any Admin target. Distinguish missing and already-deleted targets for permitted callers.
3. In the existing transaction, remove role memberships, claims, external logins, and stored Identity tokens. Clear password, phone, and two-factor data. Assign the replacement username through Identity. Explicitly change the security stamp. Check each required Identity result.
4. Set `DeletedAt` and clear email after the last Identity write. Save the tracked account before removing related private data. Revoke active refresh records through [RefreshTokenHelper](../../src/Unrolld.Business/Helpers/RefreshTokenHelper.cs). Save campaign participation changes through `ICampaignService.EndParticipationForDeletedUserAsync` in the same transaction.
5. Commit before returning success. Retire profile-picture blob data after commit through the existing file cleanup path.

Deletion does not add, lift, or erase a ban. Ban and lift must reject a target with `DeletedAt` set before any change.
This also preserves the original issuer and lift actor references.

### Shared account-write coordination

For task #41, keep the ordinary EF Core transaction in `UsersService` and its current conflict handling.
Map expected Identity and EF write conflicts to a safe 409 without partial changes.
Do not add a shared account-write mechanism, cross-account Admin coordination, or automatic retries.
The design does not guarantee ordering across requests that overlap, including requests that use the same refresh token.
Task #41 replaces earlier requirements for those guarantees in this feature. It does not change existing transaction requirements of other operations.

### Refresh tokens and access limits

Commit the security stamp change, active refresh revocation, and `DeletedAt` together.
Apply the current-account checks from [SDD 0002](0002-account-access.md#jwt-validation). Subsequent login, refresh, recovery, and bearer authentication must fail for a deleted account.
Keep the deletion checks in login, refresh, bearer, and recovery requests. Check deletion before reset completion and role assignment.
Reject refresh requests for a deleted account before replay handling. Do not update security state for these requests.
Keep recovery responses generic for deleted accounts. Preserve existing ban and lockout rules.
Do not attempt to stop requests already executing. Ban expiry and lift do not reverse deletion or restore credentials.

### Attribution across retained histories

Keep the original account IDs in participant fields, authorized results, filters, and exports.
Use the stored replacement wherever the contract has a username field. Do not show former profile details or old email snapshots.
[Reviews](0016-game-system-ratings-and-reviews.md#contracts-and-access-control) keep `authorId` without a username.
In [UserBanMapper](../../src/Unrolld.Business/Mappers/UserBanMapper.cs), do not expose email for a deleted target, issuer, or lift actor.
Match participant filters against the retained IDs. Use the same predicates for items and totals.
Ordinary discovery excludes deleted accounts. Permitted staff views retain their existing access rules.

## Contracts and access control

### Deletion endpoint

| Route | Input and target | Access |
|---|---|---|
| `DELETE /api/users/{id}` | Route ID of another account. | `RequireAdmin` and a service check for current Admin membership. Only a User or Moderator without Admin membership is eligible. |
| `DELETE /api/users/me` | No request body or target ID. Use only the authenticated actor as the target. | Use the existing authenticated user policy. The service permits current User or Moderator membership and rejects any Admin membership. |

The controller calls `IUsersService`. The service does not use a client-supplied ID on the self-service path.
Both actions return 204 only after commit. No additional password confirmation or authentication exemption applies.

### Failures and transaction limits

| Condition | HTTP result |
|---|---|
| Success | 204 after atomic commit. |
| Invalid administrative ID | 400 for invalid mapped input. Existing route matching applies. |
| Invalid or restricted authentication | 401 under the existing authentication policy. |
| Caller lacks the required current role, or deletion targets an Admin | 403 without changes, including for Admin self-deletion. |
| Missing administrative target | 404. |
| Already-deleted target, replacement collision, or expected write conflict | 409 without partial changes. |
| Ban or lift targets a deleted account | 409 under the moderation contract. |
| Unexpected failure | 500 without internal details. |

Use existing typed exceptions and [Problem Details](0010-api-infrastructure.md#errors-and-validation), with `traceId` for error responses.
Do not return raw Identity errors or database constraint details for expected conflicts.
Deletion adds no audit event requirement.

## Migration and rollout

Task #41 is scheduled after the first release. The existing `DeletedAt` column and account key support the design.
No schema or data migration is in scope. The user excluded cleanup of previously deleted accounts because there is no production database.
This exclusion supersedes the historical-data criterion in task #41.

## Requirements coverage and verification

Follow [SDD 0014](0014-integration-test-policy.md) for the integration test method. The table below defines the revised task #41 scenarios.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0006-AC-01 | Deletion endpoint; deletion flow. | Check current Admin authority at the service boundary. Reject ineligible targets before writes. |
| US-0006-AC-02, US-0006-AC-09 | Deletion endpoint. | Check User and Moderator success. Check Admin and mixed-role denial and restricted authentication. Verify that request data cannot select a different account. |
| US-0006-AC-03 | Failures and transaction limits. | Check 404 for a missing target and 409 for a repeated permitted deletion. Verify that a repeat does not run cleanup. |
| US-0006-AC-04–05 | Deletion inventory and invariants; replacement username and email. | Compare original IDs and stored replacement names. Check cleared personal fields, normalized copies, roles, claims, external logins, and stored credentials. |
| US-0006-AC-06, US-0006-AC-10 | Refresh tokens and access limits. | Check subsequent login, refresh, recovery, and bearer denial. Include a retained rotated refresh record. Verify ban expiry does not restore access. |
| US-0006-AC-07–08, US-0006-AC-14 | Attribution across retained histories. | Verify retained content, ownership, visibility, and campaign history. Check participant IDs, filters, redacted staff results, and exclusion from ordinary discovery. |
| US-0006-AC-11 | Replacement username and email; shared account-write coordination. | Force a username collision and a late write failure. Verify rollback and a safe conflict response where applicable. |
| US-0006-AC-12 | Deletion flow; failures and transaction limits. | Check that deletion preserves bans and history. Check later ban and lift denial without changes. |

### Existing verification evidence

[DeletionTests](../../tests/Unrolld.IntegrationTests/Users/DeletionTests.cs) covers administrative deletion for User and Moderator with PostgreSQL.
The two focused eligible-target cases passed. They check the retained account row, selected cleanup, retained content, and denial of old credentials.
These cases do not prove complete PII cleanup. The local reproduction found gaps in self-deletion and stored Identity cleanup.

## Open questions and risks

- The retained ID can link records to external copies. Deletion does not guarantee anonymity.
- Historic refresh records contain hashes and token state, not account email or former profile fields. Deletion revokes active records and does not change retention rules.
- Logs, backups, and PII in retained content remain outside this change.

## Implementation sequence

1. Inventory stored personal data, credential material, and retained account references.
2. Add the self-service action and current-role checks. Reuse the existing administrative transaction for cleanup.
3. Complete account cleanup and the post-commit authentication and recovery checks. Keep existing moderation and campaign rules.
4. Run the focused HTTP, database, rollback, and retained-attribution checks.
