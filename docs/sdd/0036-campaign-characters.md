# Campaign characters — SDD 0036

- Feature: `campaign-characters`
- Status: Approved
- Approved design: Draft Git blob `8210dc104371bf875d5d6e80292d4e636b02b9b5`, approved by the user.
- Task: [Unrolld #86](https://todo.laufin.xyz/tasks/315)
- PRD: [Campaign characters](../prd/0026-campaign-characters.md).
- PRD source revision: Git blob `ae072b4ab1cc0d5b643eede790c4f2f4737ff79f`. It includes the user-directed activity period and hard delete revisions.
- Codebase inspected at: `e941c8ecd91119b58763ab90859a1370856e3a46`.
- Related SDDs: [Project standards](0001-project-standards.md), [list queries](0009-shared-list-queries.md), [file uploads](0018-file-uploads.md), [campaign creation](0031-campaign-creation-and-discovery.md), [participation](0033-campaign-participation-and-master-transfer.md), and [campaign status](0035-campaign-status.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

`CampaignService.LeaveAsync` and `RemoveParticipantAsync` are the closest writes. Reuse active membership, account eligibility, and campaign version checks. Character writes require the owner to be active and not the current master. They send no notification.

`GameService.SetCatalogPictureAsync` and `RemoveCatalogPictureAsync` are the file precedents. Reuse the upload limits, staging service, metadata mapping, transaction order, and cleanup. The character owner takes the place of the catalog staff check.

`CampaignParticipationPeriod` is the precedent for activity dates and open-period uniqueness. Reuse the separate instance calendar dates and UTC times. Character periods do not need the participation history actor or cause fields.

`ReviewService.DeleteAsync` is the precedent for permanent deletion of an owned record. Character deletion also removes activity periods and picture metadata. Clean up the blob after commit.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Add character list and item routes under the campaign. | Clients can page results without changes to campaign or history responses. | The user selected separate campaign character routes. |
| Use one PUT for name and active state. Use separate picture writes. | PUT replaces the character's writable JSON fields. Picture operations do not resend those fields. | The user selected one PUT and separate file operations. |
| Store character activity periods. Derive `isActive` from the open period. | The period records preserve past activity without a second current-state value that can disagree with them. | The user requested dated activity. The draft follows `CampaignParticipationPeriod`. |
| Permanently delete the selected character, its picture, and its activity periods. | A deleted character cannot appear in later usage reports. Deactivation retains its periods. | The user confirmed hard delete without retaining usage data. |
| Use the stable participant as the owner. Reuse campaign and account coordination. | A return does not replace the owner. A conflicting write uses the existing conflict response. | Task #86 and [SDD 0033](0033-campaign-participation-and-master-transfer.md#group-writes-and-coordination). |
| Use the existing picture transfer and download contracts. | File writes have their own validation and cleanup. A download requires a current picture reference. | Task #86 and [SDD 0018](0018-file-uploads.md). |

## Components and data

### Character records and reads

Add `CampaignCharacter` with an database-generated `bigint` identity key, a required `CampaignParticipantId`, `Name`, and nullable `PictureId`. The owner and picture use restrictive foreign keys. Index the owner and the picture reference. The service does not accept a picture ID or owner ID from the caller. Do not apply a unique name rule; the character ID identifies the record.

Add `CampaignCharacterActivityPeriod` with an database-generated `bigint` identity key, a required `CharacterId`, `StartedOn`, `StartedAt`, nullable `EndedOn`, and nullable `EndedAt`. Store effective dates as `DateOnly` in the instance time zone and recording times as UTC `DateTime`. Both end fields are null while the period is open. Use a unique filtered index on `CharacterId` where `EndedAt` is null, as for `CampaignParticipationPeriod`. Configure cascading deletion from the character to its periods.

An open period is the only source of `isActive`. Project it with an existence check. Do not store a separate active flag. Do not expose activity periods in the character or unified history API. Later session tasks can use the stored dates and times without a character history endpoint. This design does not choose a session matching rule.

Use `CampaignService`, the existing campaign controller, and explicit DTO mapping. Read with no tracking. Scope all reads to the specified campaign through the stable owner. Do not join account profile details or filter by membership period, the character's active state, or the campaign's current status. Use ordinary campaign read visibility.

Use the shared page envelope and range validation. Like campaign history, the list accepts only `page` and `pageSize`. Order by `Name` ascending, then `Id` ascending. Use a projection to return the owner account ID. Do not load participation history or picture metadata for these reads.

### Character writes and participation changes

1. Validate the DTO with DataAnnotations and `RequestValidationHelper.Validate` before database access. Use `[Required]`, `[MaxLength(200)]`, and `[NoNullByte]` as in `CreateCampaignRequest`. This counts UTF-16 code units and keeps valid text unchanged.
2. Start the write transaction and reuse `LoadGroupAsync`. Require active membership, reject the current master, and use `RequireNotEndedCampaign`. For an existing character, require a match in the campaign and check its owner.
3. Coordinate the actor account and advance the campaign version with the existing methods before any character mutation. Do not coordinate other accounts or add a new lock mechanism. Use `SaveChangesAsync` and commit. Use the existing `409` path for concurrency or PostgreSQL deadlock. Do not retry.
4. After the version check, open a period on creation in the active state or on a change from inactive to active. Close the open period on a change to inactive. Get one operation instant from `TimeProvider` and convert it with the existing instance time zone. Keep earlier periods. Name and picture edits or unchanged active states do not write a period.
5. Extend departure, removal, and account deletion to close only the affected owner's open character periods. Use the same end date and time as the participation period. Save the changes in the same transaction. Keep the join, master transfer, and status paths unchanged. Do not add character notifications, unified history items, or participant count changes.

This order protects the eligibility check against a concurrent departure, removal, role transfer, or status change. Account deletion retains its existing transaction owner, notification flow, and account coordination.

### Picture operations

Use `StoredFileController` for picture writes and the existing download route. Reuse the catalog picture size and format limits. Stage bytes before the database transaction as in [SDD 0018](0018-file-uploads.md#storage-and-writes).

- Upload: after the campaign checks, create new `StoredFile` picture metadata and set the new character picture ID. Remove the old metadata in the same transaction. Return a new file ID for each upload.
- Remove picture: clear the character's picture ID and remove the metadata in the same transaction. Do not change the character's name or state.
- Delete character: delete only the selected character, its picture metadata, and all its activity periods in the same transaction. No restore route or tombstone applies.
- Cleanup: remove old bytes only after successful commit. Use `StoredFileWriteHelper` to remove staged bytes after confirmed rollback. Keep both blobs if the commit outcome is unknown. Apply the existing best-effort cleanup and offline reconciliation rules.

Extend `StoredFileService.OpenAsync` to resolve a picture ID from a current character in a visible campaign. Current campaign reads are available to signed-in users. Do not use profile visibility, the uploader ID, or current participation as a download condition. Preserve existing download cache headers and failed-download behavior.

## Contracts and access control

All routes use `RequireUser`. Use `no-store` for character JSON and picture write responses. In this table, `C` is `/api/campaigns/{id:long}/characters`, and `I` is `C/{characterId:long}`.

| Method and route | Request | Success |
|---|---|---|
| `GET C` | `page`, `pageSize`. | `200` with `PagedResponse<CampaignCharacterResponse>`. |
| `GET I` | No body. | `200` with `CampaignCharacterResponse`. |
| `POST C` | `{ "name": "…", "isActive": true }`. `isActive` defaults to true. | `201` with the character and `Location` set to its item route. |
| `PUT I` | `{ "name": "…", "isActive": false }`. Both fields are required. | `200` with the updated character. |
| `DELETE I` | No body. | `204`. |
| `POST I/picture` | One `multipart/form-data` part named `file`. | `201` and a file `Location` on first upload. `200` on replacement. Both return `StoredFilePictureResponse`. |
| `DELETE I/picture` | No body. | `204`. |
| `GET /api/files/{fileId:long}` | Existing route. | The current visible picture, with the existing cache contract. |

`CampaignCharacterResponse` returns `id`, `userId`, `name`, `isActive`, and `pictureId`. `pictureId` is null without a picture. `userId` is the stable owner account ID. No profile fields, storage keys, role overrides, or effective dates are part of the contract.

Use shared Problem Details. Return `400` for invalid input, `401` for missing or invalid authentication, and `403` for insufficient character write authority. Return `404` for an unavailable campaign, character, file, or empty picture removal slot. Return `409` for Ended campaigns or concurrent write conflicts. Multipart errors keep the existing file API status rules.

## Migration and rollout

Add one EF Core migration and update the model snapshot. Add the character and activity period tables, their indexes, and their foreign keys. Do not backfill or change existing campaign, participation, or stored file rows. Keep the same storage root and transfer limits.

A schema rollback that drops these tables loses characters and their activity periods. It can leave picture metadata without an owner. Do not apply a destructive rollback to a database with character data without a separate data plan.

## Requirements coverage and verification

Follow [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Reuse the campaign tests, the PostgreSQL fixture, the save probe, and the stored file fixture. Run the applicable repository checks in devenv. Verify the new API routes on a separate local API with disposable data.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0026-AC-01, US-0026-AC-02 | Character records; contracts. | Create several characters across both modes. Check default state, independent edits, and unchanged participation and counts. Verify hard delete removes all periods for only that character. |
| US-0026-AC-03, US-0026-AC-07 | Character writes. | Exercise owner and non-owner access, master transfer both ways, and departure followed by return. Check that staff have no override. |
| US-0026-AC-04, US-0026-AC-05 | Character writes; picture operations. | Test the name boundary, blank and NUL text, picture validation, first upload, replacement, removal, and failed-write cleanup. Check that a deleted character's picture cannot be downloaded. |
| US-0026-AC-06, US-0026-AC-10 | Participation changes. | Verify matching end dates and times after departure, removal, and account deletion. Inject a failure and verify both changes roll back. Check unchanged notification kinds and recipients. |
| US-0026-AC-08, US-0026-AC-09 | Character reads and contracts. | Check list paging and scope, anonymous denial, former participant reads, Paused writes, Ended rejection, and reactivation. |
| US-0026-AC-11, US-0026-AC-12 | Character records and writes. | Use the fixed clock to check dates and times across midnight and for repeated toggles on one date. Check returned `isActive`, unchanged periods after ordinary edits, and at most one open period per character. |

## Open questions and risks

- Fresh private caches may retain previous picture bytes for up to one hour. New requests to the API use the current reference.
- A process failure can leave unreferenced bytes. Reuse the existing file reconciliation procedure.
- Campaign coordination can return `409` even when simultaneous writes target different characters in one campaign. Reload before retrying.

## Implementation sequence

1. Add the character and activity period entities, mappings, and migration. Add the request and response types and read routes.
2. Add coordinated character and activity period writes. Close open periods at participation end and update the account-deletion inventory.
3. Add picture writes and current-reference download access.
4. Add focused coverage and run automated and standalone HTTP checks.
