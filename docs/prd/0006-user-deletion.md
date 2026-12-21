# User deletion — PRD 0006

- Feature: `user-deletion`
- Status: Approved
- Approved baseline requirements: Draft Git blob `10bf524015d634ac508622e48b12524c19d08ede`, approved by the user under REVIEW-01.
- Current narrow revision: The user approved deferral of Admin self-deletion on 2026-12-21. Other baseline requirements remain unchanged.
- Related PRDs/SDDs: [User deletion SDD](../sdd/0007-user-deletion.md); [User discovery PRD](0005-user-discovery.md#business-rules); [User moderation PRD](0007-user-moderation.md#business-rules).

## Problem and desired outcome

Account owners need irreversible account deletion without losing resources that other users still need.
Admins need administrative deletion of User and Moderator accounts under the same privacy guarantees.

## Users and scenarios

**US-0006**

As an account owner or permitted Admin, I want to delete an account while preserving its resources without former-identity links.

- An Admin administratively deletes a User or Moderator account.
- A User or Moderator without Admin membership deletes their own account.
- An Admin receives HTTP 403 for self-deletion, including when the account also has lower roles.
- Readers keep access to retained resources under their existing visibility rules.

## Scope

- Administrative deletion and authenticated self-service deletion.
- Removal of all account PII and references to the former identity.
- Removal of credentials, permissions, and subsequent account access.
- Preservation of reviews and all created or associated resources.
- Non-identifying attribution in retained resources, moderation history, and administrative audit.
- Safe outcomes under conflicting account changes; concurrent Admin self-deletions are rejected.

## Non-goals

- Account restoration.
- Admin self-deletion is deferred. It is currently forbidden, not permanently removed from the product scope.
- Inspection or editing of retained content for embedded PII.
- Log or backup cleanup and invented retention periods.
- A legal compliance claim.
- Cancellation of requests already executing.
- New resource visibility rights or moderation powers.

## Business rules

1. Only Admin can administratively delete another account.
2. Administrative deletion can target User or Moderator accounts, but never an account with any Admin membership.
3. User and Moderator accounts without Admin membership can delete their own accounts through authenticated self-service deletion.
4. Self-service deletion uses the authenticated account identity. A caller cannot substitute another target.
5. Self-deletion of any account with Admin membership returns HTTP 403 without changing account data, roles, credentials, or retained histories.
6. While all Admin deletion is forbidden, deletion requires no cross-account guarantee for remaining working Admin access.
7. Missing accounts and already-deleted accounts receive distinct failures. Deletion does not run twice or restore an account.
8. Deletion removes all account PII and links to the former identity, not only username, email, and phone.
9. The deleted account loses passwords, roles, two-factor credentials, recovery material, and other usable credentials.
10. Deletion blocks subsequent login, renewal, and authentication after completion. Requests already executing are not cancelled.
11. Conflicting account changes cannot restore credentials, permissions, identifying links, or usable access after deletion commits.
12. Reviews and all resources created by or associated with the account remain under their existing visibility rules.
13. Retained account attribution is exactly `deleted user`, without a resolvable former identifier or identity link.
14. Retained moderation and administrative histories follow the same deleted-participant privacy rule.
15. Non-deleted history actors retain stable identifiers and current display details. History stores no old-email snapshots for attribution.
16. Deletion does not inspect or change retained review or resource content for PII. Embedded personal text can remain.
17. Logs and backups require separate treatment. No retention period is selected by this story.
18. Deletion does not create, lift, or erase a moderation ban. Deleted accounts cannot receive ban or lift actions.
19. Ordinary discovery excludes deleted accounts. Staff discovery must not reveal the former identity.
20. Related deletion changes succeed together or leave the prior state unchanged. Expected conflicts produce safe errors.
21. Replacement account values, if needed, must not collide with existing accounts or encode former identity.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0006-AC-01 | A caller requests administrative deletion. | Only Admin can delete User or Moderator accounts. Any Admin target is forbidden, including accounts with additional lower roles. |
| US-0006-AC-02 | A recognized authenticated role requests self-service deletion. | User and Moderator accounts without Admin membership can delete themselves. The authenticated identity determines the target; another target cannot be substituted. |
| US-0006-AC-03 | A permitted caller selects a missing or already-deleted account. | The product distinguishes missing from already deleted. It does not repeat deletion or restore the account. |
| US-0006-AC-04 | Deletion completes. | All account PII and former-identity links are removed. Selected-field replacement alone does not satisfy this criterion. |
| US-0006-AC-05 | Deletion completes for an account with credentials and roles. | No password, role membership, two-factor key, recovery material, or other usable account credential remains. |
| US-0006-AC-06 | A deleted account attempts login, renewal, or another authentication after completion. | The product rejects access, including after concurrent issuance attempts. Requests already executing need not be cancelled. |
| US-0006-AC-07 | An account with reviews or created or associated resources is deleted. | All such resources remain. Attribution is exactly `deleted user`, without former identifiers or resolvable identity links. Existing visibility rules still apply. |
| US-0006-AC-08 | Deletion affects retained content, moderation history, or administrative audit. | Content remains unchanged, including embedded PII. Deleted participants lose identity links; non-deleted actors retain stable IDs and current details. |
| US-0006-AC-09 | An account with any Admin membership requests self-deletion, alone or concurrently. | HTTP 403; account data, roles, credentials, and retained histories remain unchanged. Admin self-deletion is deferred, including Admin+User, Admin+Moderator, and all-three memberships. |
| US-0006-AC-10 | Deletion overlaps role, ban, lift, password, lockout, recovery, or credential changes. | Changes have a defined order or conflict result. No completed deletion is reversed; no independent restriction is bypassed. |
| US-0006-AC-11 | A deletion write fails or replacement data conflicts with another account. | No partial deletion commits. Replacement values cannot collide or reveal former identity. Expected conflicts disclose no internal details. |
| US-0006-AC-12 | A caller attempts restoration or ban/lift on a deleted account. | Restoration is unavailable. Both ban and lift are rejected without changing the deleted account. |

## Confirmed decisions and precedents

The following citations refer to the historical register at Git revision `99c01e2a62ade9531a572299a12469205bc7f36b`.
That register is historical evidence, not an active document.

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Remove account PII and identity links; retain all created or associated resources. | [USER-01](https://github.com/maksym-kalani/unrolld/blob/99c01e2a62ade9531a572299a12469205bc7f36b/docs/specification-review.md#user-01--is-deletion-an-access-disabling-scrub-or-a-broader-erasure-process), confirmed custom answer. |
| Exclude content inspection; treat logs and backups separately without selected retention periods. | [USER-02](https://github.com/maksym-kalani/unrolld/blob/99c01e2a62ade9531a572299a12469205bc7f36b/docs/specification-review.md#user-02--which-retention-periods-or-additional-removals-are-required). |
| Forbid administrative deletion of any Admin; retain User/Moderator self-deletion without restoration. | [USER-03](https://github.com/maksym-kalani/unrolld/blob/99c01e2a62ade9531a572299a12469205bc7f36b/docs/specification-review.md#user-03--may-an-admin-delete-another-admin) and USER-04. |
| Defer Admin self-deletion and reject every Admin membership with HTTP 403. | 2026-12-21 user-approved revision recorded in historical [USER-04](https://github.com/maksym-kalani/unrolld/blob/99c01e2a62ade9531a572299a12469205bc7f36b/docs/specification-review.md#user-04--are-self-service-deletion-or-restoration-included). The original working-Admin safeguard remains baseline provenance, not a current runtime requirement. |
| Reject deleted-account moderation and enforce the next-authentication access boundary. | [MOD-01](https://github.com/maksym-kalani/unrolld/blob/99c01e2a62ade9531a572299a12469205bc7f36b/docs/specification-review.md#mod-01--may-ban-or-lift-actions-target-deleted-accounts), MOD-02, and MOD-03. |
| Apply deleted-participant privacy to staff history. | [MOD-04](https://github.com/maksym-kalani/unrolld/blob/99c01e2a62ade9531a572299a12469205bc7f36b/docs/specification-review.md#mod-04--what-attribution-and-access-should-moderation-history-provide), USER-01, and USER-02. |
| Require atomic changes and collision-safe replacement values. | [TECH-15](https://github.com/maksym-kalani/unrolld/blob/99c01e2a62ade9531a572299a12469205bc7f36b/docs/specification-review.md#tech-15--which-atomicity-and-failure-guarantees-are-required). |

## Open questions

No deletion policy question remains open.
The implementation inventory and storage design must establish the required privacy guarantees before release.
Log and backup treatment remains separate work, without an implied retention period.
The user approved this question-free document under [historical REVIEW-01](https://github.com/maksym-kalani/unrolld/blob/99c01e2a62ade9531a572299a12469205bc7f36b/docs/specification-review.md#review-01--approve-the-identified-final-specification-revision). Document approval is separate from implementation completion.
