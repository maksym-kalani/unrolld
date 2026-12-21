# User deletion — PRD 0006

- Feature: `user-deletion`
- Status: Approved
- Approved visible ID and username revision: Draft Git blob `0a09d156450de901981f0558873d57ec7b4b0951`, approved by the user.
- Approved baseline: Draft Git blob `10bf524015d634ac508622e48b12524c19d08ede`, approved by the user under REVIEW-01.
- Approved internal account ID revision: Draft Git blob `5172c8ee94909a801f9f5776fb6345071cadf13d`, approved by the user.
- Approved revision for all retained records: Draft Git blob `5662cfdf3f5a975cb10b1500cf54e8e547c360e7`, approved by the user.
- Related PRDs/SDDs: [User deletion SDD](../sdd/0007-user-deletion.md); [User discovery PRD](0005-user-discovery.md#business-rules); [User moderation PRD](0007-user-moderation.md#business-rules).

## Problem and desired outcome

Account owners need irreversible account deletion without losing resources that other users still need.
Admins need administrative deletion of User and Moderator accounts under the same privacy guarantees.

## Users and scenarios

**US-0006**

As an account owner or permitted Admin, I want to remove personal account details without losing resources or changing their account IDs.

- An Admin administratively deletes a User or Moderator account.
- A User, Moderator, or Admin deletes their own account.
- An Admin receives a rejection when self-deletion would remove the last working administrative access.
- Readers keep access to retained resources under their existing visibility rules.

## Scope

- Administrative deletion and authenticated self-service deletion.
- Retention of the original account ID in storage and in existing account ID fields for authorized readers.
- Removal of all other personal information from account data.
- Removal of credentials, permissions, and subsequent account access.
- Preservation of reviews and all created or associated resources.
- A unique replacement username for each deleted account.
- Safe outcomes under conflicting account changes and concurrent Admin self-deletions.

## Non-goals

- Account restoration.
- Inspection or editing of retained content for embedded PII.
- Log or backup cleanup and invented retention periods.
- A legal compliance claim.
- Cancellation of requests already executing.
- New resource visibility rights or moderation powers.

## Business rules

1. Only Admin can administratively delete another account.
2. Administrative deletion can target User or Moderator accounts, but never an account with any Admin membership.
3. All recognized roles, including Admin, can delete their own accounts through authenticated self-service deletion.
4. Self-service deletion uses the authenticated account identity. A caller cannot substitute another target.
5. Admin self-deletion must preserve another working Admin, including under concurrent deletions across different accounts.
6. A remaining Admin role alone is insufficient. The remaining account must have usable administrative access, without a current restriction preventing sign-in.
7. Missing accounts and already-deleted accounts receive distinct failures. Deletion does not run twice or restore an account.
8. The product keeps the original account ID. Deletion removes all other account PII, including the former username, email addresses, phone numbers, and external identity links.
9. The deleted account loses passwords, roles, two-factor credentials, recovery material, and other usable credentials.
10. Deletion blocks subsequent login, renewal, and authentication after completion. Requests already executing are not cancelled.
11. Conflicting account changes cannot restore removed personal information, credentials, permissions, or access after deletion.
12. Reviews and all other retained resources keep their original account references. Existing visibility rules still apply.
13. Account ID fields continue to show the original ID to authorized readers. Username fields show the same unique replacement username wherever they appear.
14. Rule 13 applies to every participant in bans, moderation history, and administrative audit records. Existing participant ID filters still match deleted accounts.
15. Non-deleted history actors retain stable identifiers and current display details. History stores no old-email snapshots for attribution.
16. Deletion does not inspect or change retained review or resource content for PII. Embedded personal text can remain.
17. Logs and backups require separate treatment. No retention period is selected by this story.
18. Deletion does not create, lift, or erase a moderation ban. Deleted accounts cannot receive ban or lift actions.
19. Ordinary discovery excludes deleted accounts. The staff view for deleted accounts shows the original ID and replacement username without former profile details.
20. Related deletion changes succeed together or leave the prior state unchanged. Expected conflicts produce safe errors.
21. The product assigns a unique username in the form `deleted-user-<8 random characters>`. The suffix does not encode the account ID or former profile details.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0006-AC-01 | A caller requests administrative deletion. | Only Admin can delete User or Moderator accounts. Any Admin target is forbidden, including accounts with additional lower roles. |
| US-0006-AC-02 | A recognized authenticated role requests self-service deletion. | User, Moderator, and Admin can delete their own accounts. The authenticated identity determines the target; another target cannot be substituted. |
| US-0006-AC-03 | A permitted caller selects a missing or already-deleted account. | The product distinguishes missing from already deleted. It does not repeat deletion or restore the account. |
| US-0006-AC-04 | Deletion completes. | The account keeps its ID. Its unique username starts with `deleted-user-` followed by exactly eight random characters. No other original account PII or external identity link remains. |
| US-0006-AC-05 | Deletion completes for an account with credentials and roles. | No password, role membership, two-factor key, recovery material, or other usable account credential remains. |
| US-0006-AC-06 | A deleted account attempts login, renewal, or another authentication after completion. | The product rejects access, including after concurrent issuance attempts. Requests already executing need not be cancelled. |
| US-0006-AC-07 | An account with reviews or created or associated resources is deleted. | Access and account links stay unchanged. Readers see the original ID in account ID fields and the replacement username in username fields. Reviews show the author ID without a username. |
| US-0006-AC-08 | Deletion affects retained content, moderation history, or administrative audit. | Content remains unchanged, including embedded PII. Participant IDs remain visible and existing ID filters still work. Username fields show the replacement for deleted participants. Other participants keep their current details. |
| US-0006-AC-09 | Admin self-deletion leaves no other working Admin, including during concurrent deletions. | The product rejects that deletion without partial changes. Concurrent attempts cannot both remove the remaining working administrative access. |
| US-0006-AC-10 | Deletion overlaps role, ban, lift, password, lockout, recovery, or credential changes. | Changes have a defined order or conflict result. No completed deletion is reversed; no independent restriction is bypassed. |
| US-0006-AC-11 | A deletion write fails or replacement data conflicts with another account. | No partial deletion commits. If a replacement username is taken, the product tries another random suffix. If it cannot assign a unique username, deletion fails without exposing internal details. |
| US-0006-AC-12 | A caller attempts restoration or ban/lift on a deleted account. | Restoration is unavailable. Both ban and lift are rejected without changing the deleted account. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Keep IDs visible and replace usernames. | The user confirmed that original IDs remain visible in existing fields. The user selected `deleted-user-<8 random characters>` instead of a shared label. |
| Exclude content inspection; treat logs and backups separately without selected retention periods. | [USER-02](../specification-review.md#user-02--which-retention-periods-or-additional-removals-are-required). |
| Forbid administrative deletion of any Admin; add all-role self-deletion without restoration. | [USER-03](../specification-review.md#user-03--may-an-admin-delete-another-admin) and USER-04. |
| Preserve working Admin access during concurrent self-deletions. | [USER-04](../specification-review.md#user-04--are-self-service-deletion-or-restoration-included) and TECH-04. |
| Reject deleted-account moderation and enforce the next-authentication access boundary. | [MOD-01](../specification-review.md#mod-01--may-ban-or-lift-actions-target-deleted-accounts), MOD-02, and MOD-03. |
| Keep staff history filters and permissions. | The user confirmed that existing participant ID filters continue to work after deletion. |
| Require atomic changes and collision-safe replacement values. | [TECH-15](../specification-review.md#tech-15--which-atomicity-and-failure-guarantees-are-required). |

## Open questions

The original account ID can link retained records to each other and to copies of the ID outside the product.
Deletion does not guarantee anonymity.
The implementation inventory and storage design must establish the required privacy guarantees before release.
Log and backup treatment remains separate work, without an implied retention period.
