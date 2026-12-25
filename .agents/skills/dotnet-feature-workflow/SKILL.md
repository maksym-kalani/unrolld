---
name: dotnet-feature-workflow
description: Guides .NET feature development from approved product and design docs through implementation and live API verification. Use for docs-first .NET features, PRD or SDD alignment, or requests to implement with Luna and verify a running API.
---

# .NET feature workflow

The main agent owns the docs, user decisions, scenario list, and test environment. Follow the repository's conventions without imposing a solution layout, framework, database, or test stack.

## 1. Align the docs and get the go-ahead

- Read the feature request, repository instructions, related code, and existing product and design docs. Identify gaps, contradictions, and existing decisions that already cover the feature.
- Keep product requirements (PRD) about observable behavior and acceptance criteria. Keep the software design (SDD) about architecture, contracts, and technical decisions. Use the repo's equivalent docs if it uses other names; reference existing decisions instead of restating them.
- Ask the user about unresolved product, architectural, and technical choices. Show the viable options, trade-offs, and a recommendation; don't turn a recommendation into a decision. Update the docs with the user's answers and get approval. If requirements change later, realign the docs, implementation brief, and cases before accepting the result.
- Wait for an explicit implementation go-ahead after the docs and decisions are aligned. That go-ahead does not by itself authorize delegation, Git publication, or unrelated work.

## 2. Assign implementation and QA

- Before the first edit, establish who will implement and who will run live QA, if live QA is in scope. Honor a request for direct implementation. Work directly unless delegation is authorized. If the requested workflow leaves delegation unclear, ask once before editing.
- When delegation is authorized, load the `pi-subagents` skill. Resolve Luna from the available models. If Luna is unavailable or ambiguous, ask instead of selecting another model.
- For delegated implementation, launch one asynchronous Luna subagent. Provide the working directory and ref, approved docs, scope, edit and Git permissions, expected checks, and what to report. Give it ownership of implementation and test edits. Ask it to stop for unresolved decisions and report changed files, checks, and blockers.
- For live QA, list scenarios from the approved acceptance criteria. Cover the main success path, relevant failures and boundaries, and regressions. If QA is delegated, leave requests, setup, and assertions to the QA subagent.

## 3. Verify the finished build

- Start final checks only after code, migrations, fixtures, and tests are ready and no worker is editing them. Keep mandatory automatic checks enabled. Do not report an intermediate or superseded result as current.
- When live QA is in scope, start a separate .NET API process and its required dependencies using the repository workflow. Use a local, isolated environment with disposable data and test credentials, never production or shared development data. Confirm readiness and verify that the API runs the intended build. If the feature has no live API surface, agree on an alternative.
- Run `curl` checks against the standalone API. For delegated QA, launch a fresh Luna subagent with the scenarios, approved docs, ref, base URL, and test-data boundaries. Use the approved docs to set the expected status, response, or state change. Ask about gaps instead of taking the live response as the expected result.
- Report pass, fail, or blocked per live scenario. Redact evidence and include reproducible requests for failures. The QA subagent must not edit implementation or docs. Keep QA scripts outside the worktree unless the user asks to keep them in the repository.

## 4. Fix, retest, and report

- Separate implementation failures from environment blockers and unclear requirements. Give the implementation owner the failed case and evidence. Ask about unclear contracts instead of weakening a check. After a fix, rebuild and restart the API, reset test data as needed, and rerun the failed and affected cases.
- Report automated checks, including in-process integration tests, separately from standalone live HTTP checks. Say explicitly when live checks did not run. Call the feature verified only when the required checks passed on the final code. Stop the services and remove the disposable resources created for verification. Stage, commit, push, or open a PR only as authorized.
