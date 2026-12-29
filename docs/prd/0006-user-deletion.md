# User deletion — PRD 0006

- Feature: `user-deletion`
- Status: Approved, including the task #41 revision and the decision not to migrate existing accounts.
- Approved task #41 revision: Git blob `52f96ccfe5fdee189e0d1f5a7c7ea240a0859d60`, approved by the user before the migration exclusion.
- Scope source: [Unrolld task #41](https://todo.laufin.xyz/tasks/267).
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
- A User or Moderator without Admin membership deletes their own account.
- The product rejects self-deletion for any account with Admin membership.
- Readers keep access to retained resources under their existing visibility rules.

## Scope

- Administrative deletion and authenticated self-service deletion.
- Retention of the original account ID in storage and in existing account ID fields for authorized readers.
- Removal of all other personal information from account data.
- Removal of credentials, permissions, and subsequent account access.
- Preservation of reviews and all created or associated resources.
- A unique replacement username for each deleted account.
- All deletion changes succeed together or leave the prior state unchanged.
- Schedule this work after the first release.

## Non-goals

- Account restoration.
- Inspection or editing of retained content for embedded PII.
- Log or backup cleanup and invented retention periods.
- A legal compliance claim.
- Cancellation of requests already executing.
- New resource visibility rights, moderation powers, or deletion audit requirements.
- Cleanup of accounts deleted before this change. There is no production database that needs a migration.
- Admin account deletion and coordination to preserve a working Admin.
- Automatic deletion retries and stronger ordering across overlapping requests, including requests that use the same refresh token.

## Business rules

1. Only a current Admin can administratively delete another account.
2. Administrative deletion can target User or Moderator accounts, but never an account with any Admin membership.
3. An authenticated User or Moderator can delete their own account only if they do not have Admin membership.
4. Self-service deletion uses the authenticated account identity. A caller cannot substitute another target.
5. The product rejects Admin self-deletion without changes, including for an account with other roles.
6. Existing authentication restrictions also apply to self-service deletion.
7. Missing accounts and already-deleted accounts receive distinct failures. Deletion does not run twice or restore an account.
8. The product keeps the original account ID. Deletion removes all other account PII, including the former username, email addresses, phone numbers, and external identity links.
9. The deleted account loses passwords, roles, two-factor credentials, recovery material, and other usable credentials.
10. After deletion completes, the product rejects subsequent login, renewal, recovery, and bearer authentication for the account. Requests already executing can continue.
11. Later moderation or recovery actions cannot restore credentials, permissions, or access for a deleted account.
12. Retained resources keep their account references, ownership, content, and visibility. Approved campaign participation and succession rules still apply.
13. Account ID fields continue to show the original ID to authorized readers. Username fields show the same unique replacement username wherever they appear.
14. Rule 13 applies to every participant in bans, moderation history, and administrative audit records. Existing participant ID filters still match deleted accounts.
15. Non-deleted history actors retain stable identifiers and current display details. History stores no old-email snapshots for attribution.
16. Deletion does not inspect or change retained review or resource content for PII. Embedded personal text can remain.
17. Logs and backups require separate treatment. No retention period is selected by this story.
18. Deletion does not create, lift, or erase a moderation ban. Deleted accounts cannot receive ban or lift actions.
19. Ordinary discovery excludes deleted accounts. The staff view for deleted accounts shows the original ID and replacement username without former profile details.
20. Related deletion changes succeed together or leave the prior state unchanged. Expected conflicts do not disclose internal details.
21. The product assigns and keeps a unique username in the form `deleted-user-<8 random characters>`. The suffix does not encode the account ID or former profile details.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0006-AC-01 | A caller requests administrative deletion. | Only a current Admin can delete another User or Moderator. The product rejects all targets with Admin membership. |
| US-0006-AC-02 | An account owner requests self-service deletion. | An authenticated User or Moderator without Admin membership can delete their account. The request cannot select another account or bypass authentication restrictions. |
| US-0006-AC-03 | A permitted caller selects a missing or already-deleted account. | The product distinguishes missing from already deleted. It does not repeat deletion or restore the account. |
| US-0006-AC-04 | Deletion completes. | The account keeps its ID. Its unique username starts with `deleted-user-` followed by exactly eight random characters. No other original account PII or external identity link remains. |
| US-0006-AC-05 | Deletion completes for an account with credentials and roles. | No usable account credential or role membership remains. This includes password, two-factor, and recovery credentials. |
| US-0006-AC-06 | After deletion completes, a caller attempts login, renewal, recovery, or bearer authentication for that account. | The product rejects access. Requests already executing can continue. |
| US-0006-AC-07 | An account with reviews or other retained resources is deleted. | Ownership, author links, content, and visibility stay unchanged. Reviews show the original author ID without a username. Existing campaign participation rules still apply. |
| US-0006-AC-08 | An authorized reader views retained moderation history or audit records. | Participant IDs and filters still work. Username fields show the stored replacement for each deleted participant. The product shows no former profile details or historical email snapshots. |
| US-0006-AC-09 | An authenticated account with Admin membership requests self-deletion. | The product returns HTTP 403 without changes, even if the account also has another role. |
| US-0006-AC-10 | A ban expires or a later recovery or moderation action targets a deleted account. | Deletion remains in effect. No action restores credentials, permissions, or access. |
| US-0006-AC-11 | A required deletion write fails or the replacement username conflicts with another account. | No partial deletion commits. An expected conflict does not disclose internal details. |
| US-0006-AC-12 | A permitted caller deletes an account, or later attempts to ban or lift a ban on the deleted account. | Deletion preserves the existing ban state and history. The product rejects later ban and lift requests without changes. |
| US-0006-AC-14 | A reader searches for a deleted account. | Ordinary discovery excludes it. A permitted staff view shows its original ID and replacement username without former profile details. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Keep IDs visible and replace usernames. | The user confirmed that original IDs remain visible in existing fields. The user selected `deleted-user-<8 random characters>` instead of a shared label. |
| Exclude content inspection; treat logs and backups separately without selected retention periods. | USER-02 and the exclusions in task #41. |
| Forbid deletion of any Admin. Limit self-deletion to User and Moderator accounts without Admin membership. | Task #41 replaces the earlier Admin self-deletion and last-working-Admin decisions in USER-04. |
| Do not migrate accounts deleted before this change. | The user excluded migration because there is no production database. This replaces the historical-data criterion in task #41. |
| Reject deleted-account moderation and enforce the next-authentication access boundary. | MOD-01, MOD-02, and MOD-03. See [user moderation](0007-user-moderation.md#business-rules) and task #41. |
| Keep staff history filters and permissions. | The user confirmed that existing participant ID filters continue to work after deletion. |
| Require atomic changes and collision-safe replacement values. Defer stronger ordering and automatic retries. | TECH-15 and the narrower scope in task #41. |
| Keep existing campaign participation and succession rules. | [PRD 0023](0023-campaign-participation-and-master-transfer.md#account-deletion). |

## Open questions

The original account ID can link retained records to each other and to copies of the ID outside the product.
Deletion does not guarantee anonymity.
The implementation inventory and storage design must establish the required privacy guarantees before release.
Log and backup treatment remains separate work, without an implied retention period.
