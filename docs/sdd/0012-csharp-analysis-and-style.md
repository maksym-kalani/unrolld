# C# analysis and style policy — SDD 0012

- Feature: `csharp-analysis-and-style`
- Status: Draft
- PRD: Not applicable. This document describes shared developer checks, not product behavior.
- PRD source revision: Not applicable.
- Codebase inspected at: `58ad2c2e30a0fb9253692cc2f49e6daba2a07c80`
- Related PRDs/SDDs: [Project standards](0001-project-standards.md), [API infrastructure](0010-api-infrastructure.md), [Original StyleCop design](0011-stylecop-enforcement.md).

## Context and constraints

This document records the implemented C# analysis, style, and formatting policy for application and test projects.
It does not define business requirements or approve runtime logging behavior.
The runtime logging target remains in [API infrastructure](0010-api-infrastructure.md).
The current contracts replace the earlier build-only contract and warning policy in SDD 0011.

## Decisions and alternatives

| Decision | Rationale and trade-offs | User-confirmed answer or explicitly adopted source |
|---|---|---|
| Use Microsoft Recommended and Sonar default rules. | Shared quality checks cover different findings. Neither package defines the entire style policy. | [Shared build settings](../../Directory.Build.props). |
| Pin the dotnet/docs style source. | Native settings provide a Microsoft-compatible base without enabling conflicting StyleCop defaults. | [Shared rule settings](../../.editorconfig) and the source snapshot below. |
| Retain only StyleCop SA1300. | Native and installed Sonar rules leave an enum-member naming gap. | [Shared rule settings](../../.editorconfig) and the documented gate coverage below. |
| Use direct ILogger calls with CA1848 and CA1873 exceptions. | Logging does not require a separate generated method for each message. Other quality checks remain active. | [Shared rule settings](../../.editorconfig) and [exception logging](../../src/Unrolld.Api/Middleware/ExceptionHandlingMiddleware.cs). |

## Components and data

[.editorconfig](../../.editorconfig) defines style options, diagnostic levels, and scoped exceptions.
[Directory.Build.props](../../Directory.Build.props) configures analyzers for all five projects.
[The CI workflow](../../.github/workflows/ci.yml) runs the build, tests, and formatter.
[AGENTS.md](../../AGENTS.md#git-conventions) defines the pre-commit formatting requirement.

| Component | Inspected version |
|---|---|
| .NET SDK | `10.0.201` |
| StyleCop.Analyzers | `1.3.180` |
| SonarAnalyzer.CSharp | `10.38.0.16364` |

### Style policy

The style source is the [dotnet/docs `.editorconfig`](https://github.com/dotnet/docs/blob/657306b1f59a35e9bcf1d7905bd9ee02174075b6/.editorconfig)
(commit `657306b1f59a35e9bcf1d7905bd9ee02174075b6`, blob
`783b1c0ec29b86057ca5f5e86179d439bae4e30f`). This is an Unrolld profile,
not a universal Microsoft standard.

`.editorconfig` imports all C# settings and the shared .NET style and naming
settings from that snapshot. Shared whitespace settings apply to C# files.
Suggestion and refactoring levels stay unchanged except for required constant
naming, using placement, and namespace style. Encoding and legal policy
stay unchanged. Other language rules, analyzer category settings, diagnostic
exceptions, and the CA1802 API-surface setting are not imported. The shared
unused-parameter style setting is imported.

Unrolld requires spaces, Allman brace placement, outside-namespace usings,
and file-scoped namespaces. Native naming rules require PascalCase for
namespaces, types, methods, properties, events, and visible fields. Interface
names require `I` followed by PascalCase. These rules use standard Microsoft
naming configuration. PascalCase checks are stricter than initial-uppercase
checks. All constant fields require PascalCase, including nonpublic constants.
The installed SDK applies this requirement before the optional field-prefix
rules. Private nonconstant static and instance field prefixes remain suggestions.

StyleCop supplies only SA1300. Native naming checks do not check enum members,
and the installed Sonar analyzer does not reject a lowercase enum member.
SA1300 keeps this required coverage. It also checks other element names because
the rule has no enum-only scope. The category settings disable all other
StyleCop rules. SA0001 stays suppressed because XML file generation is not
required; interface documentation follows `AGENTS.md`.

Native formatting checks replace SA1027 and SA1500. Native naming checks
(IDE1006) check namespaces and members and replace SA1302 for interface names.
These native naming and whitespace rules use the CI formatter gate; editor
suggestions alone do not enforce this policy. SA1300 also fails builds.
IDE0055 is reported as `WHITESPACE` by `dotnet format`. Using placement
(IDE0065) and namespace style (IDE0161) also fail builds.

### Quality checks

`dotnet build Unrolld.sln` uses the Microsoft .NET Recommended preset and
SonarAnalyzer.CSharp default enabled rules.
`Directory.Build.props` sets `AnalysisMode=Recommended` and
`TreatWarningsAsErrors=true` for all projects. Compiler and analyzer warnings
fail ordinary local builds and CI Release builds. This includes null dereference
(CS8602), infinite recursion (S2190), and identical operands (S1764).
The Microsoft preset controls Microsoft analyzers, not Sonar rules.
The Sonar NuGet package is not the full SonarQube Sonar way profile.
No SonarQube server or token is required.

Before each commit, run `dotnet format Unrolld.sln --severity error`.
CI runs `dotnet format Unrolld.sln --verify-no-changes --no-restore --severity error`.
The format gate checks error-level rules, including all required style rules.
Build warnings promoted by `TreatWarningsAsErrors` do not become error-level
format diagnostics. This command does not apply unrelated warning-level fixes.

Exceptions in `.editorconfig` have these limits:

- `CA1848` is off for C# files. Logs use direct `ILogger` calls instead of
  separate source-generated methods for each message.
- `CA1873` is intentionally off for C# files. This policy avoids guards for cheap or already-computed values.
  Guard expensive log-only preparation as required by
  [AGENTS.md Logging](../../AGENTS.md#logging).
- `CA1707` is off only for test source files. Test names use
  the naming rule in [SDD 0013](0013-unit-test-policy.md#components-and-data).

Catalog name and username/email searches use parameterized Npgsql `ILike` with
an explicit escape character. Request text keeps its `CurrentCulture` lowercase
conversion. The pattern escapes backslash, `%`, and `_` to keep literal substring
matching. Null, empty, and whitespace-only filters add no predicate. Other spaces
stay unchanged. Unit tests check blank input, escape characters, spaces, and
Turkish casing in the search pattern.

`AddAppUserRoleNavigation.Up` and `Down` reject a null `MigrationBuilder` with
`ArgumentNullException`. Neither method adds database operations. The migration
ID, designer, and snapshot stay unchanged.

Body masking has a one-second regex timeout. A timeout throws; it does not
log an unmasked body.

### Generated code and migrations

Shared build settings enable SDK style analyzers with `EnforceCodeStyleInBuild=true`.
EF Core migration designer files and model snapshots are excluded from analyzer checks.
Handwritten migrations remain in scope.
Run the formatter on editable migration files after EF Core creates them.

## Contracts and access control

Build and formatter failures are developer checks, not HTTP errors.
These checks do not change API access control or runtime data.

## Migration and rollout

The search corrections require an application rollout, not a schema change.
The existing migration keeps zero operations in both directions.
Only invalid direct calls with a null builder change behavior: they now throw
`ArgumentNullException`. EF Core supplies a valid builder during migration execution.

## Requirements coverage and verification

No business PRD applies. These technical checks verify the shared policy.
The table describes verification methods, not a new execution report.

| Technical criterion | Design section | Planned verification |
|---|---|---|
| Imported style settings retain their source and documented severity changes. | Style policy. | Compare C# and shared .NET settings with the pinned snapshot. |
| Required naming and whitespace checks fail the formatter gate. | Style policy. | Add temporary violations; require IDE1006 or WHITESPACE and a nonzero result. Remove each fixture. |
| Enum-member names retain mandatory coverage. | Style policy. | Build a lowercase enum-member fixture; require SA1300. Remove the fixture. |
| Compiler and quality findings fail builds. | Quality checks. | Check Debug and Release builds with temporary CS8602, S2190, and S1764 violations. Remove the fixtures. |
| Exceptions preserve their documented limits. | Quality checks. | Compare the logging and test-name exceptions with their scopes. |
| Search patterns escape characters that have a special meaning in `ILike`. | Quality checks. | Run [PostgresLikePatternTests](../../tests/Unrolld.Business.Tests/Helpers/PostgresLikePatternTests.cs). |
| The empty migration rejects invalid builders without adding operations. | Quality checks. | Inspect `Up` and `Down` in [AddAppUserRoleNavigation](https://github.com/maksym-kalani/unrolld/blob/4a8b1528b2451d31e7623ad7da1e3df2e80f6592/src/Unrolld.Data/Migrations/20260713164247_AddAppUserRoleNavigation.cs). |
| Body masking keeps a finite timeout. | Quality checks. | Inspect `SensitiveBodyFieldsPattern` in [RequestLoggingMiddleware](../../src/Unrolld.Api/Middleware/RequestLoggingMiddleware.cs). |
| Direct logs retain structured exceptions. | Quality checks. | Run [InvokeAsync_OnException_WritesSafeProblemAndLogsOriginalException](../../tests/Unrolld.Api.Tests/Middleware/ExceptionHandlingMiddlewareTests.cs). |

## Open questions and risks

The unit tests do not run PostgreSQL. They do not verify SQL translation or how
PostgreSQL matches text under different collations.
Analyzer or SDK upgrades can change coverage. Repeat negative controls before replacing rules.
Body masking alone does not establish complete protection of secrets in logs.

## Implementation sequence

1. Update shared analyzer settings and necessary source corrections together.
2. Run the mandatory build, test, and formatter checks.
3. Confirm intended diagnostic IDs with temporary negative controls.
4. Remove temporary fixtures and repeat clean checks.
