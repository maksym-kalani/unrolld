# Scheduled jobs — SDD 0028

- Feature: `scheduled-jobs`
- Status: Approved
- Approved design: The user approved draft Git blob `e9216947d894efabb05d232bd3165410618fc71b`.
- Recovery email clarification: Draft for [task #32](https://todo.laufin.xyz/tasks/193).
- PRD: Not applicable. This document defines a shared technical standard.
- PRD source revision: Not applicable.
- Codebase inspected at: `8a3c8aaab2a52cbc3f57a09625b1d2849e32f6be`.
- Related SDDs: [Project standards](0001-project-standards.md), [API infrastructure](0010-api-infrastructure.md), [Unit test policy](0013-unit-test-policy.md), [Integration test policy](0014-integration-test-policy.md), and [NixOS deployment](0026-nixos-deployment.md).

## Context and constraints

Scheduled jobs do work that does not need an HTTP request. This standard applies to recurring jobs in the Unrolld API process.
The repository has no recurring job runner. [API startup](../../src/Unrolld.Api/Program.cs) applies migrations before it starts the host.
Deployments run one API instance. This standard does not support multiple instances, durable job delivery, or jobs that must run while the application is stopped.
Notification cleanup is the first planned job. Its feature SDD owns its retention period and schedule.
The notification cleanup job does not retry failed attempts. After a failure, it waits for the next regular run.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Run .NET `BackgroundService` classes from `Unrolld.Jobs` in the API host. | Jobs have their own project, but the deployment still has one process and one entry point. | The user selected a built-in background service, a separate project, and one background service per file. [SDD 0026](0026-nixos-deployment.md#context-and-constraints) keeps the current entry points. |
| Wait one interval after the run finishes. | Runs cannot overlap in one process. Long runs shift the next start, and the job does not replay missed intervals. | The user selected delay after each run instead of fixed cadence. |
| Use the next regular run after a failure by default. | A feature SDD can require bounded retries when it needs faster recovery. | The user accepted feature-owned retries after the design review. |
| Run one API instance. | The host does not need cross-instance locks, leader election, or a scheduler database. | The user confirmed that Unrolld will run only one instance. |

## Components and data

- Put background services in the `Unrolld.Jobs` project. Put each background service class in its own file.
- Expose `AddJobs()` from `Unrolld.Jobs` and register each background service with `AddHostedService`. `Unrolld.Api` calls `AddJobs()` during service registration.
- `Unrolld.Jobs` is a hosting component, not a new business layer. It can reference `Unrolld.Business` and reuse its services. It does not reference `Unrolld.Api`.
- Keep business rules and database operations in the business layer. Use the existing data access rules in [SDD 0001](0001-project-standards.md#components-and-data).
- Create and dispose a dependency injection scope for each attempt. Resolve scoped business services through that scope. Do not keep the scope between attempts.
- Keep the schedule in memory. Do not add a scheduler table, scheduler package, or shared job framework.
  The [recovery delivery design](0002-account-access.md#background-delivery) stores pending emails as feature data, not durable schedules.
- Let each feature SDD specify the first run, interval, operation time limit, and data rules.
  Specify retry limits and delays only when the feature requires retries.
  Use UTC for business time and an elapsed delay for scheduling.

## Contracts and access control

### Execution and shutdown

1. Apply database migrations before the host starts scheduled jobs. Keep the existing migration failure behavior.
2. Start the first attempt at the time specified by the feature SDD. A job that runs at startup does not block HTTP startup.
3. Await the complete attempt before another attempt or the regular delay. Do not overlap attempts of the same job.
4. Pass cancellation to delays and to business and database operations. Stop scheduling new attempts when the host stops.
5. After the run finishes, wait the full interval. Include any feature-defined retries before that delay. Do not replay missed runs after downtime.

### Attempt time limits

- Link the attempt's cancellation token to host shutdown and its configured operation time limit.
- When the time limit expires, request cancellation. Handle this outcome under the feature's failure policy.
- Await the operation before disposing its scope or starting another attempt. A time limit does not force termination.
- Host shutdown cancellation stops the loop. Do not record it as a failed attempt.

### Failure and data safety

- Handle failed attempts inside the job loop, including scope creation, service resolution, and scope disposal.
  Log the job name and exception under the existing logging rules.
- After a failure, wait the regular interval by default. Retry only when the feature SDD defines a bounded retry policy.
- Use a fresh scope for each retry. After retries finish, return to the regular schedule.
- Keep attempt failures from leaving the job loop or stopping HTTP service.
  Do not replace local handling with `BackgroundServiceExceptionBehavior.Ignore`.
- A repeat attempt must be safe after a partial or uncertain result. Use current persisted state to select eligible data again. Keep atomic operations within their feature boundaries.
- A schedule does not enforce an exact business deadline. If access or visibility depends on a deadline, the feature must enforce it in the affected operation.
- A job has no HTTP route or interactive identity. Limit its data access to the operation specified in its feature SDD. Do not log personal notification content, credentials, or secrets.

## Migration and rollout

This standard adds no schema migration or deployment step. Jobs use the existing API host and database connection.
The first feature that needs a job adds `Unrolld.Jobs`, its host registration, and any feature data changes. Do not move existing request-time cleanup into scheduled jobs under this standard.
If a deployment cannot keep one API instance, review the scheduler design before enabling another instance.

## Requirements coverage and verification

No PRD criteria apply to this shared topic. Feature SDDs map their own behavior to concrete tests.
Use the existing test policies. Verify these controls with the first job and its disposable test data. Do not wait for a production interval in a test.

| Technical check | Design section | Planned verification |
|---|---|---|
| Project and file boundaries. | Components and data. | Check the project references and verify that each background service has its own file in `Unrolld.Jobs`. |
| Migration precedes execution. | Execution and shutdown. | Start notification cleanup with an empty isolated database. Verify the first attempt uses the migrated schema. Do not pin a previous migration ID. |
| Runs do not overlap. | Execution and shutdown. | Control the attempt duration and time. Verify that the next run starts only after the full delay. |
| The first job has no retries and keeps HTTP available. | Failure and data safety. | Make notification cleanup fail. Verify no retry, continued HTTP responses, and a new run after the full interval. |
| Feature-defined retries stay bounded. | Failure and data safety. | For later jobs that require retries, fail an attempt. Verify its attempt limit, delay, and fresh scope. |
| A time limit does not cause overlap or early scope disposal. | Attempt time limits. | Expire the time limit while the operation still runs. Verify cancellation, no new attempt, and an active scope until completion. |
| Shutdown stops further work. | Execution and shutdown; Attempt time limits. | Cancel during a wait or attempt. Verify that the job starts no new attempt and logs no failure. |
| Work remains safe after failure and restart. | Failure and data safety. | Rerun against the same committed state. Verify that the job does not repeat completed effects and does not replay missed ticks. |

## Open questions and risks

- This design does not guarantee completion at a specific time. Downtime, long runs, and failed attempts can delay work.
- Jobs share resources with the API. Each feature must bound the cost of one attempt and specify its data scope.
- An operation that does not observe cancellation can exceed its time limit and delay later runs.
- This standard provides no cross-instance protection. It must not be used for an operation that requires durable or exact-time scheduling.

## Implementation sequence

1. Define the first job's schedule, time limit, and data scope in its feature SDD.
2. After feature design approval, add the required operation in `Unrolld.Business`.
3. Add the background service in `Unrolld.Jobs`.
4. Register `AddJobs()` in the API host.
5. Verify execution, failure handling, timeout, shutdown, and data safety with the feature's tests.
