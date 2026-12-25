# StyleCop enforcement — SDD 0011

- Feature: `stylecop-enforcement`
- Status: Approved
- Approved design: Draft Git blob `508a07443e63331a037fb80af6a6a8279e65a79f`, approved by the user.
- PRD: Not applicable. This design specifies C# build checks, not product behavior.
- PRD source revision: Not applicable.
- Codebase inspected at: `dbf91dc5362c773dc949973d34cbd5185e90e68a`
- Related PRDs/SDDs: [Project standards: Naming](0001-project-standards.md#naming).

## Context and constraints

The [solution](../../Unrolld.sln) has three application projects and two test projects. All five target .NET 10.
The C# code uses [C# 14 extension blocks](../../src/Unrolld.Api/Extensions/WebApplicationExtensions.cs).
[AGENTS.md](../../AGENTS.md#git-conventions) requires `dotnet format Unrolld.sln` before each commit.
The inspected revision has no shared analyzer configuration and no CI workflow.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use StyleCop and built-in .NET analyzers for selected [Microsoft C# conventions](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/coding-conventions). Keep existing project conventions. | StyleCop does not cover every convention. Some StyleCop defaults differ from project conventions. | Option 1A and confirmed design. |
| Apply the same rules to handwritten application and test code. Exclude generated code. | Tests follow the same style. Generated files do not need manual changes after regeneration. | Option 2A and confirmed design. |
| Fix existing violations and make selected diagnostics errors in the same change. | The first build with the new rules can pass without a warning-only phase. | Option 3A and confirmed design. |
| Keep the existing format step. Do not add a separate CI workflow. | The solution build applies the rules without a separate command. | Confirmed design and `AGENTS.md`. |

## Components and data

- Use one root `.editorconfig` for shared style options and rule severities.
- Set the style for file-scoped namespaces and `using` directives before the namespace. Follow the [project naming rules](0001-project-standards.md#naming).
- Use `StyleCop.Analyzers` only at build time. Use [built-in .NET style rules](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/style-rules/) where StyleCop does not cover a selected convention.
- Exclude generated files, including EF Core migration designer files and model snapshots. Keep handwritten migration code in scope.

## Contracts and access control

A violation of a selected rule in handwritten C# code makes `dotnet build Unrolld.sln` fail.
Set the selected diagnostics to error. Do not make all warnings errors.
There are no changes to API contracts, access control, or runtime data.

## Migration and rollout

Ship the analyzer configuration, style corrections, and error severities in one change.
Do not change application behavior, test assertions, or database migration operations during cleanup.
No database migration or deployment step is necessary.

## Requirements coverage and verification

There is no business PRD. These checks apply to the build configuration.

| Technical criterion | Design section | Planned verification |
|---|---|---|
| The analyzers support the solution's C# syntax. | Components and data. | Build the solution in the project devenv shell. Check that the analyzers do not report errors on valid C# 14 extension blocks. |
| Selected rules fail the build in application and test code. | Contracts and access control. | Add a temporary violation for each analyzer in an application project and a test project. Check the diagnostic IDs and the failed builds. Remove the temporary changes. |
| Generated files remain out of scope. | Components and data. | In temporary copies, add the same violations to a migration designer and a model snapshot. Check that the build reports no selected diagnostics for those files. |
| The cleanup preserves behavior. | Migration and rollout. | Review the cleanup diff. Run `dotnet build Unrolld.sln` and `dotnet test Unrolld.sln` after removing all temporary changes. |

## Open questions and risks

No design questions remain open.
Builds enforce only the rules in the [implementation record](#implementation-record), not all Microsoft C# conventions.

## Implementation sequence

1. Check StyleCop compatibility with the solution's C# 14 syntax.
2. Record the compatible package version and selected rule IDs for review.
3. Configure StyleCop and the built-in style analyzers for all five projects.
4. Add the shared rule settings and generated-file exclusions to `.editorconfig`.
5. Correct existing violations in handwritten code without changing behavior.
6. Set the selected diagnostics to error.
7. Run the planned verification checks.

## Implementation record

The current policy is recorded in [C# analysis and style policy](0012-csharp-analysis-and-style.md).
Its build and formatter contracts replace the earlier build-only contract and warning policy above.
