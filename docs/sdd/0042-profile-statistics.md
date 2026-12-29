# Profile statistics — SDD 0042

- Feature: `profile-statistics`
- Status: Approved
- Approved design: The user approved draft Git blob `61fc97fcf11c5f74d018e2552919b53ea686df2c` and authorized implementation.
- Task: [Unrolld #63 (Vikunja 289)](https://todo.laufin.xyz/tasks/289).
- PRD: [Profile statistics](../prd/0031-profile-statistics.md).
- PRD source revision: Working Git blob `2b3ef8e8e8add3d5f2d968a638b63c8dc015e725`. It records approval of draft blob `d7a8bd4ad02aec6f70ab10046b478d4a305ee29a`.
- Codebase inspected at: `e2089445ad1a2d5103a8d7a3a72bbf6d9b68160a`.
- Related SDDs: [Project standards](0001-project-standards.md), [user profiles](0021-user-profiles.md#persistence-and-reads), [HTTP caching](0023-http-response-caching.md#current-unrolld-route-policies), [instance time zone](0029-instance-time-zone.md), [campaign sessions](0037-campaign-sessions.md#reads-session-status-and-master-attribution), [session accounting](0039-automatic-campaign-session-accounting.md#corrections-attendance-and-deletion), and [session cancellation](0041-campaign-session-cancellation.md#components-and-data).

## Context and constraints

`UsersController.GetProfile` and `UsersService.GetProfileAsync` are the access and error precedents. Reuse `RequireUser`, numeric ID validation, and the `VisibleDirectoryUsers` filter. Put the result on a separate route without loading the profile fields.

`CampaignService.SessionProjection` is the closest accounting read. It already calculates status, covered accounts without absences, and session-date master attribution. Reuse that projection. Aggregate for one profile owner across campaigns instead of paging one campaign's session list.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use a separate `GET /api/users/{id:long}/statistics` action. | Ordinary profile reads do not calculate the counters. Clients make a separate request for statistics. | The user selected the separate route instead of adding to the existing profile response. |
| Keep access checks in `UsersService` and accounting in `CampaignService`. | `UsersService` already uses `ICampaignService` for account deletion. The statistics read uses the same dependency and does not need a new service. | Proposed reuse of `UsersService.GetProfileAsync` and `UsersService.DeleteAsync`. |
| Aggregate current records in PostgreSQL. | Corrections appear on the next read without cache invalidation or a refresh job. Read cost increases with the user's session history. | Proposed reuse of the computed accounting in SDD 0039. No stored counters or cache. |
| Count the campaign's stored `GameId`. | A join to the visible catalog can omit soft-deleted games. The statistics return counts, not game details. | PRD 0031 and the retained game reference in [SDD 0031](0031-campaign-creation-and-discovery.md). |

## Components and data

### Profile access

Add a statistics read to `IUsersService` and `UsersService`. Require `RequireUser` and call `RequestValidationHelper.ValidateId` before database access. Use `VisibleDirectoryUsers` with the profile's UTC ban-evaluation time source. Check the target ID with `AnyAsync`. Do not load links, roles, favorites, or other profile fields.

Return no result if the target profile is unavailable. Otherwise, call the aggregate operation on the existing `ICampaignService` dependency with the target ID. The aggregate operation is not a controller action. Only the profile service decides if a caller can read these counters.

### Campaign aggregate

Capture the instance date once through `TimeProvider` and `InstanceCalendarHelper`, as for the session list. Start from the user's recorded campaign participation, including closed periods. Do not require current membership or filter by current campaign status or mode.

Use the existing `SessionProjection` rules. Keep only `Held` sessions that include the target in `CoveredUserIds`. Select one row per session, even when more than one period covers its date. Do not read the session list or materialize its attendance arrays. Keep status, credit, and attribution rules shared with the session list.

In one no-tracking EF Core aggregate, count sessions where `MasterUserId` equals the target and sessions where it does not. No attribution counts as a player session for an otherwise credited participant. Count distinct `CampaignId` and distinct `Campaign.GameId` from the same rows. Do not join the game catalog or bypass its filters. Return zero for each counter when no row qualifies. Use `long` for the counts.

The statistics statement has one database snapshot for all four counters. The visibility check runs first in a separate statement, as in profile reads that use separate queries. Do not add a read transaction, lock, or stronger guarantee for overlapping profile restrictions.

## Contracts and access control

`GET /api/users/{id:long}/statistics` uses `UsersController`, `RequireUser`, and `Cache-Control: no-store`. A `200` returns a `UserProfileStatisticsResponse` with exactly these integer fields:

| Field | Meaning |
|---|---|
| `masterSessionCount` | Credited sessions as the historical master. |
| `playerSessionCount` | Credited sessions not as the historical master. |
| `gameCount` | Distinct catalog games with credit. |
| `campaignCount` | Distinct campaigns with credit. |

There is no combined session count, query filter, or paging. The existing profile and both user directories stay unchanged.

Use shared Problem Details and the existing profile results: `400` for a nonpositive numeric ID, `401` without authentication, and `403` without the required role. Return the same `404` for a missing, deleted, or currently banned target. Keep the existing routing behavior for an invalid `long` path segment.

## Migration and rollout

This is an additive read. No migration, index, backfill, or job is planned. No stored state changes. Existing routes and clients do not need to change.

## Requirements coverage and verification

Follow [SDD 0013](0013-unit-test-policy.md) and [SDD 0014](0014-integration-test-policy.md). Reuse the PostgreSQL fixture, fixed clock, and existing campaign accounting checks. Keep the statistics endpoint checks in `Users`. Add only checks that detect a change in the new route or shared projection.

| PRD criterion | Design section | Planned verification |
|---|---|---|
| US-0031-AC-01, US-0031-AC-02 | Profile access; Contracts and access control. | Check owner and reader results, anonymous rejection, and equal missing, banned, and deleted responses. Check `no-store`, all four zero values, and no change to the ordinary profile. |
| US-0031-AC-03 | Campaign aggregate. | Count distinct campaigns for one game, including a converted campaign. Verify that soft deletion of the game leaves the counts unchanged. |
| US-0031-AC-04 | Campaign aggregate; Contracts and access control. | Check both roles before and after a master transfer. Check exact field names and absence of a combined total. |
| US-0031-AC-05, US-0031-AC-06 | Campaign aggregate. | Check an instance date boundary, a lifecycle exclusion, and a participation gap with credited dates on both sides. Reuse existing session tests for the complete boundary rules. |
| US-0031-AC-07 | Campaign aggregate. | Change an absence and cancel or restore a past session. Read again and check that affected counts change, including when the last credited session stops counting. |

Verify aggregate translation with PostgreSQL. Check that the query returns only counts, not session rows. Run the applicable repository checks in devenv. Verify the route on a separate local API with disposable data. These checks are planned, not executed.

## Open questions and risks

No design choice remains open for the draft. Historical reads can become more expensive as the number of recorded sessions grows. Measure the query before adding an index or stored counts.

## Implementation sequence

1. Add the response model and campaign aggregate. Keep shared accounting behavior unchanged.
2. Add the profile visibility check and statistics action.
3. Add focused tests. Run the solution checks and standalone API verification.
