# File uploads — SDD 0018

- Feature: `file-uploads`
- Status: Approved StoredFile API design with explicit parent-service write orchestration.
- Download error header revision: The user approved draft Git blob `3ea91089bcf75be78b35c9c1afd5ad39a7e4d410`.
- File ID and metadata header revision: The user directed use of `no-store` without `private`.
- Approved redesign: Draft Git blob `a6114a10613e6ed181dbce99cf5a3788c3481714`, approved by the user.
- Upload binding revision: The user directed removal of the upload filter and the custom 413 mapping.
- Service revision: The user approved parent-owned transactions and callback-free byte staging through `IStoredFileService`.
- Approved baseline: Draft Git blob `d22b6ec3d76047ddebcc2e01237546e81652aa46`, approved by the user before the redesign.
- PRD: [File uploads](../prd/0011-file-uploads.md).
- PRD source revision: Git blob `3096047081ce418d6f92ce1f5e3d19117ec4c1de`; approved file API draft blob `28e2e48755185a5bffc902e28543bc1cd7795609`.
- Codebase inspected at: `86f946dce58c48c3dc178699db2cd85854334f17` and the unreleased upload changes in the working tree.
- Related SDDs: [Project standards](0001-project-standards.md), [Game system discovery](0005-game-system-discovery.md#file-fields), [User discovery](0006-user-discovery.md#query-separation), [User deletion](0007-user-deletion.md), [API infrastructure](0010-api-infrastructure.md), [Shared soft delete](0015-shared-soft-delete.md), and [Game system reviews](0016-game-system-ratings-and-reviews.md).

- Numeric key revision: [SDD 0038](0038-numeric-entity-identifiers.md) applies to entity identifiers.

## Context and constraints

Phase 1 adds file operations for accounts and game systems. Phase 2 covers campaigns and one-shots after approval of their requirements.
Use one API instance, PostgreSQL for metadata, and a local persistent volume for bytes.
Do not use object storage, presigned URLs, anonymous downloads, or static file middleware for uploads.
The parent-scoped download routes in the unreleased implementation are not part of this revision.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Put all file actions in `StoredFileController`. Read by file ID; write through the parent and slot. | One download route serves all current file kinds. Parent visibility still controls downloads. | User selected one controller, downloads by ID, direct picture write routes, and the `StoredFile` type name. |
| Use one `StoredFile` table with `Picture` and `Attachment` kinds. | Parent rows point to picture files. PDFs point to their game system. No generic owner ID is necessary. | User selected this schema. |
| Issue a new ID for each picture write. Keep the ID for a PDF replacement. | An old picture link stops working. A PDF link stays valid when its bytes change. | [File uploads PRD](../prd/0011-file-uploads.md#business-rules). |
| Include picture IDs in discovery and PDF metadata in catalog detail only. | Clients can find current IDs without a separate attachment list. Only staff get the current PDF uploader ID. | Approved discovery PRDs; user selected explicit `null` for empty picture slots. |
| Allow one hour of private caching for successful downloads. | Clients can reuse pictures and PDFs without a new request. Access changes and file replacements do not update fresh cache entries. | The user selected one hour for all file types. |
| Use standard MVC multipart binding and errors. | MVC can buffer files to temporary disk. It can report a request-limit failure as a form error. | User directed removal of the upload filter and the custom 413 mapping. |
| Count PDFs in a serializable transaction. | Concurrent adds cannot exceed ten. A serialization failure returns a conflict. | Approved baseline. |
| Give each parent service its file transactions and metadata writes. | Explicit operations replace EF property callbacks and implicit transaction ownership. | User approved the write-orchestration simplification. |
| Use a shared file system interface. | Startup and file storage can use the same implementation or a test substitute. | User selected `IFileSystem` with a local `FileSystemHelper`. |
| Publish bytes before the database reference. | Failed writes preserve the current file. A crash can leave unreferenced bytes. | Approved baseline: staged writes, best-effort removal, and offline cleanup. |
| Require a valid `FileStorage__RootPath`. | An explicit path prevents a fallback to temporary storage. | Approved baseline. |
| Replace the unreleased upload migration. | New databases do not need the superseded schema. Databases that applied it need a separate plan. | User selected replacement of the first upload migration. |

## Components and data

Use the existing controller, business service, and EF Core layers. Keep request and response models separate from entities.
Use `StoredFile` in all type names specific to stored files. Keep names of shared infrastructure types unchanged.

| Layer | Type names |
|---|---|
| API | `StoredFileController` owns all file actions. |
| Business | `UsersService` owns profile picture transactions. `GameService` owns catalog file transactions. Both update metadata through EF Core. |
| Storage | `StoredFileService` validates and stages bytes, opens downloads, and removes blobs. `IFileSystem` supplies file and directory access. |
| Staged content | `StoredFileContent` contains the new blob key, verified name, media type, and size. It has no parent or tracked entity. |
| Responses | `StoredFilePictureResponse` returns a picture ID. `StoredFileAttachmentResponse` supplies PDF metadata. |
| Data | `StoredFile`, `StoredFileKind`, and `StoredFileConfiguration` define stored metadata. |

Apply the same prefix to stored-file mappers, settings, helpers, limits, and tests. Reuse the existing logic where applicable.
Keep the HTTP routes, JSON fields, and `FileStorage__RootPath` configuration key unchanged.

### Metadata and ownership

| Field | Rule |
|---|---|
| `StoredFile.Id` | Database-generated `bigint` identity key. Each picture upload creates a row with a new ID. A PDF replacement keeps its row and ID. |
| `Kind` | `Picture` or `Attachment`. Store bounded text. Phase 1 uses `Attachment` only for PDFs. |
| `GameId` | Required foreign key for an `Attachment`. Null for a `Picture`. Enforce this combination in PostgreSQL. |
| `UploaderId` | Account foreign key for the current bytes. The stable account ID remains after account deletion. |
| `BlobKey` | New server-generated UUID for each write. Use a unique index and use the key as the file row concurrency token. Never return it. |
| `FileName`, `MediaType`, `Size` | Safe base name up to 255 characters, verified media type, and byte count. |
| `CreatedAt` | UTC time of first upload. A PDF replacement preserves it. |

Add nullable `bigint` foreign keys `User.ProfilePictureId`, `Game.LogoId`, and `Game.ArtworkId` to `StoredFile.Id`.
Use restrictive foreign keys for file ownership and references. Index the picture references and the PDF parent key for lookups and counts.
Only new `Picture` rows can fill picture slots. A picture ID belongs to one slot; the application never accepts an existing ID for assignment.
Create or retire the picture row in the same transaction as the parent reference change. Do not remove a file row that a slot still references.
Use no-tracking projections for reads and tracked writes for changes. Never add storage keys to discovery projections.

### Storage and writes

`FileStorage__RootPath` maps to the required `FileStorage:RootPath` option. Validate it before startup migrations.
Require an absolute, existing, writable path outside the web root. Mount it as a private persistent volume.
Use a separate temporary directory for multipart buffering. Do not serve either directory directly.
Use `IFileSystem` for startup directory checks and all application file access. `FileSystemHelper` uses the local volume.

1. Validate the file.
2. Write and flush bytes to a staging file on the upload volume.
3. Rename the staging file to a new blob key on the same volume.
4. In the database transaction, verify the parent and target, then save the metadata and any parent reference.
5. Commit before sending success.
6. Remove obsolete bytes after commit.

Never use client text in filesystem paths. Log cleanup failures with resource identifiers, not filenames or contents.
Remove incomplete staging files after failure or cancellation. Remove new blobs after confirmed rollback.
If the commit result is unknown, keep the new and old blobs for offline reconciliation. Never delete bytes still referenced by the database.

Call `StoredFileService.StageAsync` before starting the database transaction. Staging does not read or change database rows.
Return verified metadata as immutable `StoredFileContent`. Staging removes its incomplete files when it fails.
After staging succeeds, the parent operation owns the new blob outcome.
Keep transaction creation, parent checks, metadata writes, commit, and cleanup decisions explicit in each parent service.
Do not pass callbacks or EF Core `PropertyEntry` values through `IStoredFileService`.
Use a serializable transaction for PDF adds. `GameService` checks the count before it inserts the new row.
Keep PDF creation and replacement as separate internal paths. Preserve the existing public service and HTTP contracts.
Reuse narrow content-mapping and failed-write cleanup helpers. Do not add a transaction coordinator or unit-of-work wrapper.
Return 409 at the cap or on a serialization conflict. Replacement does not change the count. Use the blob key to reject stale PDF writes and removals.
For catalog writes, reuse `GameTrackingHelper` and its `DeletedAt` concurrency check. Include the current slot ID in picture change checks.
Use the Identity account concurrency stamp for profile picture writes. Do not change the security stamp for picture operations.
Account deletion clears the slot and removes the picture row in its own transaction after it locks the account row. Remove the blob after commit.
Account deletion does not remove PDF rows or change their uploader IDs. Game-system soft delete and restore do not change file rows or bytes.

If a download cannot open the selected blob, resolve the same file ID again and recheck access.
If a PDF reference changed, retry once with the new blob key. If the ID is retired or hidden, return 404.
If the current reference still has no file, return a safe server error. Log the file ID without its path.
A response that opened its file before replacement or removal can finish.

## Contracts and access control

All actions require `RequireUser`. Catalog writes also require `RequireModerator`.
Use the authenticated account ID for profile picture writes. Do not accept a target account ID from the caller.
For a PDF write, match its ID, `Attachment` kind, and the selected game system ID. Require an active game system for every catalog write.

| Method and route | Result |
|---|---|
| `GET /api/files/{fileId:long}` | Download the visible file. This is the only download route. |
| `POST /api/users/me/profile-picture` | Set or replace the caller's profile picture. |
| `DELETE /api/users/me/profile-picture` | Remove the caller's profile picture. |
| `POST /api/games/{id:long}/logo` | Set or replace the logo. |
| `DELETE /api/games/{id:long}/logo` | Remove the logo. |
| `POST /api/games/{id:long}/artwork` | Set or replace the artwork. |
| `DELETE /api/games/{id:long}/artwork` | Remove the artwork. |
| `POST /api/games/{id:long}/attachments` | Add one PDF. |
| `PUT /api/games/{id:long}/attachments/{fileId:long}` | Replace a PDF at the same ID. |
| `DELETE /api/games/{id:long}/attachments/{fileId:long}` | Remove a PDF. |

The first upload to a picture slot and each PDF add return 201 with `Location: /api/files/{fileId}`. Replacement returns 200.
Each picture write returns the new ID in `id`. Each PDF write returns the same metadata shape as a staff catalog detail item.
Removal returns 204. A missing target returns 404. There is no standalone attachment list.

Clients use `/api/users/me/profile-picture` for profile picture writes.
The former `/api/users/me/pfp` route is removed without an alias or redirect.
This route change preserves HTTP methods, form binding, permissions, file IDs, and response bodies.
It requires no storage or database migration.

### Download authorization

For a `Picture`, resolve the current slot by its file ID. A file row with no current owner does not give access.
For an account slot, apply ordinary discovery visibility, even for staff callers. Use one evaluation time for the current-ban check.
For a game-system picture or PDF, require an active system. Keep the soft-delete filter for normal catalog reads.
Return 404 for an unknown or retired ID, a missing owner, or a hidden parent. Do not authorize by uploader ID or knowledge of a file ID.

### Discovery responses

Ordinary user discovery returns `profilePictureId`. Staff discovery includes this property only for a picture visible in [ordinary discovery](0006-user-discovery.md#query-separation).
Catalog list items and detail return `logoId` and `artworkId`. A missing picture ID is serialized as `null` in all three fields.
Catalog detail also returns `attachments`, an array that is empty when there are no PDFs. Sort by `CreatedAt` descending, then `Id` ascending.
Each PDF item contains `id`, `fileName`, `size` in bytes, and `extension`. Use the lowercase extension from the validated name, including the leading period.
Only staff receive `uploaderId`. Omit the property for other callers, including from the JSON serializer output.
Catalog list items do not include `attachments`. Catalog create and edit do not accept or change file references.

### Transfer and errors

Accept `multipart/form-data` with exactly one part: a file named `file`. These limits apply to the file bytes:

| Kind | Allowed media | Maximum bytes |
|---|---|---:|
| Profile picture | JPEG, PNG, WebP | 5,242,880 |
| Logo or artwork | JPEG, PNG, WebP | 10,485,760 |
| PDF attachment | PDF | 33,554,432 |

Use standard MVC binding: bind `file` from the form and resource IDs from the route.
Set MVC's multipart section count limit to one. Check the exact field name before opening the file.
Do not add a separate multipart parser or an upload filter. MVC can reject an unsupported request media type before authorization.
Set the request limit to the file maximum plus 1 MiB. Set the multipart section size limit to the same value.
Keep other endpoints' limits unchanged. A file above its category maximum, within the request limit, must reach file validation.
Keep the standard MVC error response when form binding fails. Do not map its errors to 413.
A request over the limit can get 400 from MVC or 413 from the HTTP server or proxy.

Reject empty files. Check the file extension, declared media type, and recognized format structure. Do not trust the declared type alone.
Do not decode images, render previews, classify books, or claim to detect malware.
Use ASP.NET Core to stream verified image types inline and emit a safe `Content-Disposition` for PDF downloads.
Set `X-Content-Type-Options: nosniff` on downloads.
For successful downloads of pictures and PDFs, set `Cache-Control: private, max-age=3600, must-revalidate` and `Vary: Authorization`.
A private cache can reuse a fresh response only for the same `Authorization` header. It must contact the API before it reuses a stale response.
The API checks access on each new request. A fresh cached response can still contain old bytes for up to one hour after a replacement, removal, or access change.
Set `Cache-Control: no-store` on successful responses with file IDs or metadata.
Use the [shared API error policy](0023-http-response-caching.md#contracts-and-access-control) to set `no-store` on all failed downloads, including `404` responses.

| Condition | HTTP status |
|---|---:|
| Missing or invalid authentication | 401 |
| Insufficient role | 403 |
| Unknown, retired, or hidden file; missing or hidden parent; empty removal slot; PDF belongs to a different system | 404 |
| Missing, empty, oversized, malformed, or unsupported file part | 400 |
| Unsupported request media type | 415 |
| Request exceeds the request size limit | 400 if MVC reports a form error; 413 if the HTTP server or proxy returns a size error |
| PDF cap or expected concurrent write conflict | 409 |
| Unexpected database or storage failure | 500 |

Use shared Problem Details for application errors. A proxy can reject a request before the application writes its response.
Keep binary-safe logging. Skip upload-body logging and download-response buffering.
Skip request body logging for routing rejections. Skip multipart body logging even when no upload route matches.
Keep timing, status, and exception logging.

## Migration and rollout

Use the [numeric baseline](0038-numeric-entity-identifiers.md#migration-and-rollout) for new databases. It includes the current stored-file schema.
Create the file table and picture foreign keys. Drop `Games.CoverImageUrl` without backfill. Do not convert old references into uploads.
Remove the old field from request and response models, mapping, and service assignments. Unknown JSON fields keep existing binding behavior.
A reverse migration can recreate the column but cannot recover discarded values. Do not roll back a live upload store by dropping metadata.

Do not apply the replacement to a database that already records the superseded migration.
Such a database needs a separate upgrade plan or an explicitly authorized local reset. Do not change shared data as part of this redesign.
Review the generated operations for the discarded cover field and new file relationships.
Use the shared migrated template and empty-database startup smoke under [SDD 0014](0014-integration-test-policy.md#migration-and-rollout).
Do not maintain a historical cover-reference model or repeat empty-table checks.
Use `dotnet tool restore` for the local EF CLI.

Keep `FileStorage__RootPath` for local development, CI, integration fixtures, and deployments. Reuse the local `devenv` upload directory.
Mount the same volume before each API start. Check permissions and free space for both file storage and multipart buffering.
Back up the volume and database together. For offline reconciliation, stop the API and compare blob keys with the database.
Remove only confirmed unreferenced files and stale staging files. Investigate missing referenced files before reopening the API.

## Requirements coverage and verification

Follow [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Use disposable PostgreSQL data and an isolated volume.
Verify the final build on a live API. Results from the parent-scoped implementation do not verify this design.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0011-AC-01 | [Discovery responses](#discovery-responses). | Create an account and a system without uploads. Check null picture IDs and an empty detail array. |
| US-0011-AC-02–03 | [Storage and writes](#storage-and-writes). | Set, replace, and remove each picture. Check new IDs, old-ID 404s, and independent slots. |
| US-0011-AC-04 | [Storage and writes](#storage-and-writes). | Add ten PDFs. Race two adds for the last slot. Check 409 at the cap, replacement at the cap, a stable link, and a freed slot after removal. |
| US-0011-AC-05–06 | [Download authorization](#download-authorization). | Check anonymous, unrecognized, ordinary, and staff roles. Check wrong-parent writes, unknown IDs, ban expiry, and hidden accounts, including staff downloads. |
| US-0011-AC-07 | [Transfer and errors](#transfer-and-errors). | Exercise accepted formats and exact category sizes. Check one byte over, extra fields, duplicate files, invalid forms, and oversized requests with and without a declared length. Verify the old file survives rejection. |
| US-0011-AC-08 | [Migration and rollout](#migration-and-rollout). | Restart with the same database and volume. Compare bytes from the same file IDs. |
| US-0011-AC-09 | [Download authorization](#download-authorization). | Soft-delete and restore a system. Check that reads and writes are unavailable while deleted and that restored IDs work. |
| US-0011-AC-10 | [Storage and writes](#storage-and-writes). | Race account deletion with picture replacement. Check that the slot and picture are gone and that catalog uploads keep their attribution. |
| US-0011-AC-11 | [Discovery responses](#discovery-responses). | Use a disposable policy fixture. Check that staff see the current uploader, can remove the PDF, and can apply an existing permitted ban. |
| US-0011-AC-12–13 | [Migration and rollout](#migration-and-rollout). | Review removal of the old field without backfill. Use shared startup coverage. Check that catalog edits leave current file IDs and bytes unchanged. |
| US-0011-AC-14 | [Context and constraints](#context-and-constraints). | Deferred to the campaign and one-shot designs. |
| US-0011-AC-15 | [Discovery responses](#discovery-responses). | Check ordinary discovery with and without a picture. Check the same ID in staff discovery and its omission during a ban. |
| US-0011-AC-16–17 | [Discovery responses](#discovery-responses). | Check picture IDs in list and detail. Check that only detail has PDF metadata and that only staff see the current uploader ID. |
| US-0011-AC-18 | [Transfer and errors](#transfer-and-errors). | Check one-hour private caching and `Vary: Authorization` on picture and PDF downloads. Check `no-store` on file IDs, metadata, and failed downloads. |

Also test that a failure before commit preserves the prior file and that a cleanup failure after commit does not undo success.
Inject commit failures before and after database commit for profile pictures, catalog pictures, and PDF replacement.
Verify the persisted outcome through a fresh context and retain both blobs when the commit result is unknown.
Check that failed removals preserve metadata and bytes. Check that confirmed rollback removes the new blob.
Use a file system substitute to check that a delete failure does not escape file cleanup.
Check startup with an invalid storage root and check that Debug logs omit upload and download bodies.
Keep file scenarios in [StoredFiles](../../tests/Unrolld.IntegrationTests/StoredFiles/), including storage startup and binary-safe logging.
Run applicable catalog, account, moderation, shared startup, and API infrastructure regressions.

## Open questions and risks

- Phase 2 permissions, limits, and owner relationships remain open. Phase 1 does not implement session photos.
- Do not rely on 413 for every oversized request. MVC can report the size failure as 400.
- A crash or storage error can leave unreferenced bytes. Database and volume backups must match.
- Format checks do not make files safe or enforce the full-book rule. Staff enforce that rule manually.
- Clients must use the new discovery fields and download route. The replacement migration does not upgrade the superseded upload schema.

## Implementation sequence

1. Add the file entity, parent references, constraints, and replacement migration.
2. Adapt file writes, owner checks, and account deletion to the new references.
3. Use `StoredFileController` with standard MVC binding and errors. Remove the custom upload filter and 413 mapping.
4. Update discovery projections, response models, and test fixtures.
5. Run repository checks and independent live verification on the finished build.
