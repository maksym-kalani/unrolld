# File uploads — PRD 0011

- Feature: `file-uploads`
- Status: Approved
- Approved file API revision: Draft Git blob `28e2e48755185a5bffc902e28543bc1cd7795609`, approved by the user.
- Approved requirements: Draft Git blob `2d3ca5584e3f4fac062edbd1271283b37469eb8f`, approved by the user.
- Related PRDs/SDDs: [File uploads SDD](../sdd/0018-file-uploads.md); [Game system management](0003-game-system-management.md); [Game system discovery](0004-game-system-discovery.md); [User discovery](0005-user-discovery.md); [User deletion](0006-user-deletion.md); [User moderation](0007-user-moderation.md); [Soft delete and restore](0009-soft-delete-and-restore.md).

## Problem and desired outcome

Users need images and files to prepare and share game materials.
The product permits sheets and playbooks but prohibits full-book uploads.

## Users and scenarios

Story ID: `US-0011`.

As a user, I want images and supporting files for my games so that I can prepare and share game materials.

- An account owner uploads or changes their profile picture.
- Staff add a logo, official artwork, and character sheets to a game system.
- A signed-in user views an image or downloads a playbook.
- Staff remove a file that violates the full-book rule.
- In phase 2, users add images and files to campaigns and one-shots.

## Scope

| Phase | Resource | Optional attachments |
|---|---|---|
| 1 | Account | One profile picture. |
| 1 | Game system | One logo, one artwork image for a book cover or official artwork, and up to ten sheets or playbooks. |
| 2 | Campaign | One image and multiple additional files. |
| 2 | One-shot | One image and multiple additional files. |

Phase 1 provides upload and download through the API. It does not require the public profile feature.
Phase 2 depends on the approved campaign and one-shot requirements. It is not part of phase 1 implementation or acceptance.
Task #48 depends on profile picture uploads. Task #70 depends on game-system artwork uploads.
Task #49 depends on upload support. Session photos have separate requirements.

## Non-goals

- Anonymous downloads in phase 1.
- Public profile pages, session photo galleries, or automatic content classification.
- A new reporting, preapproval, or ban workflow.
- Preservation or conversion of saved game-system cover references.

## Business rules

1. Attachments are optional. An account or game system can exist without any uploads.
2. An account owner can upload, replace, and remove their own profile picture. They cannot change another account's picture.
3. Moderators and Admins can add, replace, and remove files for active game systems. Ordinary Users cannot change them.
4. Recognized signed-in callers can use a picture ID to download a profile picture for an account visible in ordinary discovery.
5. Recognized signed-in callers can use a file ID to download a picture or PDF from an active game system. A file ID does not give extra access.
6. Profile pictures accept JPEG, PNG, and WebP files up to 5 MiB. Logos and artwork accept the same formats up to 10 MiB per picture.
7. Character sheets and playbooks accept PDF files up to 32 MiB per file. A game system can hold up to ten of these files in total.
8. Each successful picture upload returns a new picture ID. Replacement makes the former ID unavailable. Removing a picture also makes its ID unavailable.
9. A rejected upload does not replace an existing file or add a new attachment.
10. Completed uploads and their references remain available after an API restart, subject to the same access rules.
11. Soft deletion hides game-system attachments and prevents changes to them. Restoration makes the same attachments available again.
12. Account deletion removes the profile picture under the account privacy rules. It does not remove game-system files that the account uploaded.
13. Users must not upload full books. Staff can remove those files and issue bans under the existing moderation rules. The product does not identify full books automatically.
14. Phase 1 removes the old cover reference from game-system create, edit, and read operations. The product discards saved references and does not convert them into uploads.
15. Editing game-system details does not add, replace, or remove files. Clients use the file operations for those changes.
16. Replacing a sheet or playbook keeps its file ID and download link. Replacement does not use an extra slot.
17. Ordinary user discovery includes each visible account's profile picture ID, if present. Staff discovery includes the same ID only for visible accounts with a picture.
18. Catalog lists and detail include the logo and artwork IDs, if present. Only game-system detail lists PDFs.
19. Game-system detail includes each PDF's file ID, file name, size, and extension. Only Moderators and Admins get the PDF uploader's account ID.
20. A private client cache can reuse a successful picture or PDF download for up to one hour with the same credentials. Shared caches must not store downloads. The API checks access on each new download request. A fresh cached copy can still show old content after a file changes or access ends.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0011-AC-01 | An account or game system has no uploads. | Normal account or catalog operations do not require any attachments. |
| US-0011-AC-02 | An account owner uploads, replaces, or removes their profile picture. | The account has at most one picture. The owner gets a new ID after each successful upload. Replaced or removed IDs cannot download a picture. |
| US-0011-AC-03 | Staff upload, replace, or remove a logo or artwork for an active system. | Each picture has its own slot. A successful upload returns a new ID without changing the other slot. Replaced or removed IDs cannot download a picture. |
| US-0011-AC-04 | Staff add sheets or playbooks, then make another change at the limit. | The first ten valid PDFs are available. Adding an eleventh fails. Replacing a PDF at the limit keeps its link and count. Removal frees one slot. |
| US-0011-AC-05 | A caller requests an upload operation or download by ID. | Anonymous callers cannot use these operations. Recognized roles can download visible files. Only owners can change their profile pictures. Only staff can change game-system files. |
| US-0011-AC-06 | A caller uses a picture ID for a deleted or currently banned account, or uses an unknown ID. | The product does not return a picture. A ban ending allows access again if the account is visible and still uses that picture. |
| US-0011-AC-07 | A permitted uploader sends a valid file at its category limit, or sends an empty, oversized, or unsupported file. | The valid file at the limit succeeds. Invalid files are rejected without changing stored attachments. |
| US-0011-AC-08 | The API restarts after completing uploads. | The same attachment references still return the uploaded files to permitted callers. |
| US-0011-AC-09 | Staff soft-delete and restore a game system. | Downloads and changes are unavailable while it is deleted. Restoration makes its prior attachments available again. |
| US-0011-AC-10 | A permitted actor deletes an account with a profile picture and game-system uploads. | The former picture is no longer available. Game-system uploads keep their previous availability. |
| US-0011-AC-11 | Staff identify an uploaded full book. | Staff can remove the file. An actor can ban the uploader when the existing moderation rules permit the ban. |
| US-0011-AC-12 | An existing game system has a saved cover reference when phase 1 ships. | The old reference is no longer available or editable. No upload is created from it. Clients can use the new artwork slot. |
| US-0011-AC-13 | Staff edit catalog details for a system with attachments. | The detail changes do not replace or remove the uploaded files. |
| US-0011-AC-14 | Phase 2 adds uploads to a campaign or one-shot. | Either resource can have one optional image and multiple optional files. Clients upload and download them through the API. |
| US-0011-AC-15 | A caller uses ordinary or staff discovery. | Each visible account with a profile picture supplies its current picture ID. Staff results omit the ID for missing pictures, current bans and deleted accounts. |
| US-0011-AC-16 | A caller browses the catalog or views game-system detail. | Both supply current logo and artwork IDs where present. Only detail lists the PDFs. Each PDF includes its ID, file name, size, and extension. |
| US-0011-AC-17 | Staff and ordinary Users view a game system with PDFs. | Only Moderators and Admins receive the uploader ID for the current PDF. |
| US-0011-AC-18 | A permitted caller downloads a picture or PDF, or a download request fails. | A successful download permits one hour of private caching for the same credentials. Failed requests do not get this cache policy. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Deliver account and catalog attachments first. | The user selected two phases. Campaign and one-shot uploads follow their parent features. |
| Match existing product permissions. | The user selected profile picture owner writes, staff catalog writes, and signed-in downloads. [User discovery](0005-user-discovery.md#business-rules) and [catalog discovery](0004-game-system-discovery.md#business-rules) define the reader precedents. |
| Use category limits and a ten-PDF cap. | The user selected JPEG, PNG, WebP, and PDF; file limits of 5, 10, and 32 MiB; and up to ten PDFs per system. |
| Keep PDF links on replacement. | The user selected replacement without a new file ID, download link, or count change. |
| Assign a new ID on a picture replacement. | The user selected a new ID for each profile picture, logo, or artwork upload. |
| Show picture IDs and nest PDF details. | The user selected picture IDs in ordinary user discovery and catalog results. The user selected PDF metadata on game-system detail only. |
| Retain attachments through reversible deletion. | The user selected hiding and restoration for game systems. [User deletion](0006-user-deletion.md#business-rules) separately removes former profile information and keeps other resources. |
| Enforce the full-book rule through staff action. | The user selected removal and existing [moderation rules](0007-user-moderation.md#business-rules), without automatic classification or preapproval. |
| Remove the old cover field and discard saved values. | The user selected this breaking change. It supersedes the initial compatibility criterion. It also replaces the cover-specific requirements in [PRD 0003](0003-game-system-management.md) and [PRD 0004](0004-game-system-discovery.md) for this release. |

## Open questions

- Phase 2 formats, size and count limits, permissions, and visibility depend on campaign and one-shot requirements.
- The phase 1 API contract, storage design, and migration procedure belong in the SDD.
