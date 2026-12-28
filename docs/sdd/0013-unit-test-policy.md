# Unit test policy — SDD 0013

- Feature: `unit-test-policy`
- Status: Approved
- Approved design: Draft Git blob `1d5e9c3e64bca689652a60fadbb6cf2b6e4e5e7d`, approved by the user.
- Previous approved designs: Draft Git blobs `8607c156076e17c5877df0430efff1f1698c0e02` and `c264ae974936f63a8d2154fb671b8cde6609e384`.
- Current test-policy amendment: The user authorized branch and dependency-outcome review, test-value cleanup, and retained source-folder alignment. Historical approvals remain unchanged.
- PRD: Not applicable. This document defines a shared test policy, not product behavior.
- PRD source revision: Not applicable.
- Codebase inspected at: `ba231ebe266fe1ae5b4569989bc84a0c06337329`
- Related PRDs/SDDs: [Project standards](0001-project-standards.md#test-conventions), [API infrastructure](0010-api-infrastructure.md), [C# analysis and style policy](0012-csharp-analysis-and-style.md).

## Context and constraints

The unit test suite checks the behavior of one source file at a time.
A unit test calls C# methods directly with typed arguments. It asserts the result or exception.
Replace dependencies with mocks. Do not start application infrastructure.

This document is the only standard for unit tests in the solution.
[SDD 0014](0014-integration-test-policy.md) defines the separate integration suite.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Match each test file to one source file. | A separate file for each scenario makes tests for the same logic harder to find. | User confirmed `<SourceFile>Tests.cs`. |
| Call the subject directly and mock its dependencies. | This isolates method behavior. It does not prove that components work together. | User confirmed unit tests only, including direct API method calls. |
| Name the subject `sut`. | The name distinguishes the subject from its dependency mocks. | User confirmed the exact name `sut`. |
| Use `Method_OnCondition_DoesThat` for test methods. | The name identifies the method, condition, and expected result. | User confirmed the SDD 0001 convention. |
| Prefer `[InlineData]` and `[MemberData]` for parameterized tests. | One test body can check the same behavior for different inputs. | User confirmed when to use each attribute. |
| Cover reachable flows and handled dependency outcomes. | One code line can handle several meaningful dependency results. Equivalent inputs need no repeated cases. | The user defined all branches and handled dependency-result scenarios as useful unit coverage. |
| Require stage comments, NSubstitute, and xUnit assertions. | Shared test conventions make tests easier to read. | User confirmed these rules from `AGENTS.md` and SDD 0001. |
| Define integration tests in a separate SDD. | Those tests check real components and need different rules. | User confirmed separate integration test rules. |
| Enforce the policy in review. | A reviewer can check the scope of a test. This policy adds no CI tooling. | User selected review only. |

## Components and data

- Name the test file `<SourceFile>Tests.cs`. Replace `<SourceFile>` with the source file name without `.cs`.
- Use one test file for each source file under test. Keep the test folder aligned with the source folder.
- Put validation and other scenarios in the test file for the source logic they exercise.
- Name test methods `Method_OnCondition_DoesThat`. Example: `ToResponse_OnEntity_MapsAllFields`.
- Use explicit typed arguments. Do not use reflection to choose the method or set its arguments.
- For `[Theory]` tests, prefer `[InlineData]` for short cases with literal values.
- Prefer `[MemberData]` with typed `TheoryData` for cases with constructed or shared data.
- Inventory source subjects and test files during source-wide audits, including subjects without matching test files.
- Trace actual typed subject calls to source locations. Test names and nearby dependency calls are not coverage evidence.
- Check existing caller tests before adding direct tests solely because a subject has no matching test file.
- Map reachable flows, including every `if`, `else`, guard, `switch`, and short-circuit outcome.
- Map dependency results that the subject handles: success, null, false, empty results, result errors, and exceptions.
- Different dependency results can require separate cases on the same syntactic line.
- Identify the subject behavior and concrete failure that each case detects.
- Keep important numeric boundaries and cases with different downstream handling.
- Remove equivalent inputs only when they add no distinct branch, dependency outcome, or important boundary.
- Isolate independent branches. Do not create a Cartesian product of unrelated inputs.
- Use empty, single, and multiple loop inputs when they change the result or required interaction.
- Choose the smallest boundary that can detect the failure. Parameterize equivalent test mechanics.
- Do not invent impossible dependency results or add speculative behavior that the subject does not handle.
- Record uncovered flows separately. Add coverage only within the authorized scope; removal work does not itself authorize new cases.
- Branch coverage percentages do not prove complete semantic coverage.
- Use available branch execution reports to corroborate the source map. Group async and compiler-generated classes by source file.
- Reconcile reported misses with source. Record source-backed unreachable edges, compiler-only markers, and integration-owned behavior separately.
- Do not change source or invent invalid dependency results to increase a coverage percentage.
- Do not assert only mock setup, framework behavior, or values assigned by the test itself.
- Keep dependency-call assertions when they verify required delegation, validation order, or forbidden side effects.
- When a branch selects a delegated operation, field, or direction, assert that selection.
- Predetermined result rows verify mapping after dependency completion. They do not distinguish all delegated query-choice branches.
- Repeat a unit assertion in integration tests only when the integration case checks a different boundary.
- Remove unused test helpers and data after case removal. Update affected coverage links.
- Name the local variable or private field that holds the subject `sut`. Do not rename dependency mocks to `sut`.
- Call static methods directly. Do not add a `sut` variable for a static method.
- Mark test stages with `// Arrange`, `// Act`, and `// Assert`. Separate the stages with blank lines.
- Combine stage labels when one step serves more than one stage, for example `// Act & Assert`.
- Use NSubstitute for dependency mocks.
- Use xUnit `Assert.*` for assertions. Do not use FluentAssertions.

[`GameMapperTests.cs`](../../tests/Unrolld.Business.Tests/Mappers/GameMapperTests.cs) calls the mapper directly with an entity and checks the result.

## Contracts and access control

- Do not use HTTP requests, an application host, or a running HTTP pipeline in unit tests.
- Do not use EF InMemory, PostgreSQL, real Identity services, or other running infrastructure in unit tests.
- To test API-layer logic, call the method directly with mocked dependencies. Assert its return value or exception.
- Passive mock setup may control dependency results, async enumeration, and required interactions.
- Reuse `IAsyncQueryProvider` interface substitutes for controlled lookup, count, and selected-row outcomes.
- A passive row wrapper may enumerate supplied results. It must not evaluate query expressions or implement provider behavior.
- Configure virtual context, entry, and transaction dependencies when the subject handles their results.
- Do not add a fake EF query engine, expression interpreter, tracking system, or SQL and transaction implementation.
- Assert subject mapping, denial, mutation, cleanup, and required interactions after controlled results.
- Do not claim that supplied rows prove query predicates, filtering, sorting, or projection translation.
- Mocked dependency outcomes do not prove provider translation, filtering, constraints, isolation, or durable commits.
- Keep those checks in the existing integration suite. Record blocked unit paths and obtain approval before changing the test mechanism.

[`AuthControllerTests.cs`](../../tests/Unrolld.Api.Tests/Controllers/AuthControllerTests.cs) calls the controller directly with a mocked `IAuthService`.
It does not test routing, model binding, or authorization enforcement. Its subject field needs the name `sut`.
This policy does not change runtime contracts or access control.

## Migration and rollout

Move valid unit cases to the matching test files. Remove non-unit cases from the unit test suite.
Rename test subjects to `sut`. Do not rename source types or change their public contracts for this policy.
No database migration or deployment change applies.

## Requirements coverage and verification

| PRD criterion | Design section | Planned verification |
|---|---|---|
| Not applicable: test names and scope. | Components and data. | Match each test file to its source file. Check the scope and method names. |
| Not applicable: parameterized test data. | Components and data. | Check the use of `[InlineData]` for literal cases and `[MemberData]` with typed `TheoryData` for constructed or shared cases. |
| Not applicable: test value. | Components and data. | Inventory source subjects and tests. Trace actual calls to source branches and dependency outcomes. Reconcile available execution reports with source, including generated and unreachable edges. Check delegated operation, field, and direction assertions, distinct outcomes, and recorded gaps. Reject equivalent repeats and framework-only or setup-only assertions. No coverage threshold or new CI tooling applies. |
| Not applicable: subject naming. | Components and data. | Check that each subject variable or field is named `sut`. |
| Not applicable: isolation. | Contracts and access control. | Check that tests call C# methods directly, mock dependencies, and do not start infrastructure. |
| Not applicable: test style. | Components and data. | Check the stage comments, NSubstitute mocks, and xUnit assertions. Reject FluentAssertions. |
| Not applicable: suite behavior. | Migration and rollout. | Run the existing solution build and unit test commands after cleanup. |

## Open questions and risks

Unit tests do not prove database query translation, transactions, real Identity behavior, or the HTTP pipeline.
Record those gaps until integration evidence is available. This draft does not change any product guarantee.
Some existing suite names and dependencies do not meet the draft policy. This document does not change those tests.

## Implementation sequence

1. Align the unit test files, subjects, scenarios, and dependencies with this policy.
2. Run the existing build and unit test commands.
