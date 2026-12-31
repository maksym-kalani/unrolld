# Soft delete and restore — PRD 0009

- Feature: `soft-delete-and-restore`
- Status: Approved
- Approved requirements: Draft Git blob `97552c833549c65ca139d8a754421f4cd3891d1c`, approved by the user.
- Related PRDs/SDDs: [Shared soft delete SDD](../sdd/0015-shared-soft-delete.md).

## Problem and desired outcome

Permanent deletion removes data that a user can need again.
Soft deletion hides a record from normal use without removing it.
An authorized user can restore the same record after an incorrect deletion.

## Users and scenarios

Story ID: `US-0009`.

As an authorized user, I want to delete and restore records so that I can correct an incorrect deletion.

- A user with delete permission hides an active record.
- A user with restore permission restores a deleted record.
- Users do not see deleted records during normal use.

## Scope

Soft delete and restore apply to these entities:

- Game system.

## Non-goals

- Permanent deletion or automatic expiry.
- Recovery of records that the product permanently removed.

## Business rules

1. The product permits soft delete and restore only when the user has permission for the operation.
2. Soft deletion changes an active record to deleted and records the deletion time. It keeps the record, its ID, and its original details.
3. Normal lists, totals, and detail views exclude deleted records. Users cannot edit a deleted record through the normal edit operation.
4. Restoration makes a deleted record active again and clears the deletion time. It preserves the ID, creation time, and details.
5. A delete request does not change a record that is already deleted. A restore request does not change a record that is already active.
6. Only entities listed in Scope use this behavior.

## Acceptance criteria

| ID | Given / when | Expected observable result |
|---|---|---|
| US-0009-AC-01 | A user with delete permission deletes an active record in scope. | The record becomes deleted. The product keeps the same record and records the deletion time. |
| US-0009-AC-02 | A user with restore permission restores a deleted record in scope. | The record becomes active. It has the same ID, creation time, and details. The deletion time is absent. |
| US-0009-AC-03 | A user without the required permission requests deletion or restoration. | The product denies the request. The record does not change. |
| US-0009-AC-04 | A user requests deletion of an already-deleted record or restoration of an already-active record. | The record and its deletion time do not change. |
| US-0009-AC-05 | A user requests normal detail access or editing for a deleted record. | The product does not return its details or permit the edit. |
| US-0009-AC-06 | A user requests a normal list that would otherwise include a deleted record. | The list does not return or count the deleted record. |

## Confirmed decisions and precedents

| Decision | User-confirmed answer or explicitly adopted source section |
|---|---|
| Keep the product behavior independent of the entity. | The user requested a common behavior and named game system as the first entity in scope. |
| Keep deletion reversible without changing the record's identity or details. | The user selected reversible deletion without expiry and confirmed that restoration preserves the ID, creation time, and details. |
| Keep deleted records out of normal use. | The user confirmed exclusion from normal lists, detail access, and editing. |

## Open questions

None for the shared product behavior. This PRD does not assign permissions or define special access for individual entities.
