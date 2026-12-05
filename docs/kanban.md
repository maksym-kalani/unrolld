# Kanban

The table records current coverage and remaining product gaps.
Question-free specifications are Approved. PRD 0001, SDD 0002, and SDD 0010 remain Draft for SMTP details.
[SDD 0013](sdd/0013-unit-test-policy.md) defines unit tests; [SDD 0014](sdd/0014-integration-test-policy.md) defines integration tests.
The integration suite covers implemented behavior. Missing product contracts remain outside that coverage.
[Specification review](specification-review.md) records confirmed decisions.

## Features

| Story | Product requirements | Technical design | Remaining scope |
|---|---|---|---|
| Account access and email recovery. | [PRD 0001](prd/0001-account-access.md). | [SDD 0002](sdd/0002-account-access.md). | Atomicity, revocation, recovery eligibility, and SMTP. |
| Additive role administration. | [PRD 0002](prd/0002-role-administration.md). | [SDD 0003](sdd/0003-role-administration.md). | Actor guards, durable audit, and account-write races. |
| Staff manage catalog entries. | [PRD 0003](prd/0003-game-system-management.md). | [SDD 0004](sdd/0004-game-system-management.md). | Implemented behavior has integration coverage. Content review remains manual. |
| Signed-in catalog discovery. | [PRD 0004](prd/0004-game-system-discovery.md). | [SDD 0005](sdd/0005-game-system-discovery.md). | Implemented query and access behavior has integration coverage. |
| Ordinary and staff account discovery. | [PRD 0005](prd/0005-user-discovery.md). | [SDD 0006](sdd/0006-user-discovery.md). | Separate public and staff contracts and privacy checks. |
| Administrative and self-service account deletion. | [PRD 0006](prd/0006-user-deletion.md). | [SDD 0007](sdd/0007-user-deletion.md). | Self-deletion, full identity cleanup, attribution privacy, and races. |
| Moderation actions and history. | [PRD 0007](prd/0007-user-moderation.md). | [SDD 0008](sdd/0008-user-moderation.md). | Independent restrictions, deletion privacy, and shared account-write races. |

## Technical foundations

| Topic | Technical design | Status |
|---|---|---|
| Project standards and coordinated account writes. | [SDD 0001](sdd/0001-project-standards.md). | Existing conventions; target alignment remains pending. |
| Shared lists and provider semantics. | [SDD 0009](sdd/0009-shared-list-queries.md). | Implemented provider behavior has integration coverage. Remaining contracts are in the feature SDDs. |
| API errors, logging, authentication, and deployment prerequisites. | [SDD 0010](sdd/0010-api-infrastructure.md). | Existing components do not yet satisfy all revised contracts. |
| C# code style checks. | [SDD 0011](sdd/0011-stylecop-enforcement.md). | Implemented upstream. Selected rules cover handwritten application and test code, not generated files. |

## Target alignment tasks

[Alignment tickets](docs-alignment-tasks/) contain the detailed work, acceptance checks, evidence, and dependencies.
Dependencies name prerequisite work, not completed work. Acceptance checks are future requirements, not executed results.
Operational tasks require separate authorization before production access or changes.
The existing limiter and stamp validator must be retained and completed, not recreated as absent features.

## Backlog

| Story or capability | Notes |
|---|---|
| As a user, I want to log in via Google, Discord, or Telegram so that I don't need a separate password. | External-provider sign-in is not implemented. |
| As a user, I want to set up a public profile with a nickname, avatar, and links so that others can learn about me. | Profile editing and file upload are not implemented. |
| As a user, I want to attach photos to a session so that I can share memories from the game. | Session photo attachment is not implemented. |
| As a user, I want to leave a rating and review for a game system so that others can see my opinion. | Not implemented. [PRD 0008](prd/0008-game-system-ratings-and-reviews.md). Game system soft deletion must ship first. |
| As a GM, I want to create a campaign so that I can organize a series of sessions. | Not implemented. |
| As a user, I want to create a oneshot session so that I can find players for a one-time game. | Not implemented. |
| As a GM, I want to schedule recurring sessions for a campaign so that players know when we meet. | Not implemented. |
| As a player, I want to apply to join a campaign or oneshot so that the GM can review my request. | Not implemented. |
| As a GM, I want to review and resolve player applications so that I control who joins my game. | Not implemented. |
| As a GM, I want to invite a specific player to my game so that I can recruit players directly. | Not implemented. |
| As a user, I want to receive in-app notifications so that I know when something requires my attention. | Not implemented. |
| As a user, I want to see free slots in my calendar so that I can plan when I am available to play. | Not implemented. |
| As a user, I want to see my favorite games on my profile so that others know what I enjoy playing. | Not implemented. |
| As a user, I want to send a friend request to another user so that we can connect on the platform. | Not implemented. |
| As a user, I want to accept or decline a friend request so that I control who I'm connected with. | Not implemented. |
| As a user, I want to see my list of friends so that I can keep track of people I play with. | Not implemented. |
| As a user, I want to leave a comment on a game so that I can share thoughts beyond a formal review. | Not implemented. |
| As a user, I want to leave a comment on a session so that I can share notes or impressions after playing. | Not implemented. |
| As a user, I want to see stats about my sessions and games played on my profile so that I can track my activity. | Not implemented. |
| As a user, I want to mark a session as cancelled so that participants know it's not happening. | Not implemented. |
| As a user, I want to create or attend an event (meetup, festival, kickstarter) so that I can discover and join real-world TTRPG events. | Not implemented. |
| As a user, I want a feed of friend activity so that I stay up to date. The feed includes played sessions, planned sessions, added games, and created campaigns. | Not implemented. |
| Game system soft delete / restore. | Current catalog deletion is physical and requires the Admin role. Restore is not implemented. |
| Look up a user by ID. | Add a separate endpoint after game system soft deletion. This endpoint is not part of ratings and reviews. |
