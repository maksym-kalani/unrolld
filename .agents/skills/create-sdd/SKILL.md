---
name: create-sdd
description: Create or revise SDDs through a guided interview.
---

# Create or revise an SDD

## When to use

Use this skill for a user story's technical design or a shared technical topic.
Give each business story its own SDD and PRD.
Group related technical topics. Do not create one SDD for each helper.
A technical-only SDD has no artificial PRD. Mark its PRD fields Not applicable and explain the technical scope.
Do not add product requirements or application code with this skill.

## Writing rules

Use [ASD-STE100 Simplified Technical English](https://www.asd-ste100.org/assets/files/ASD-STE100_ISSUE9.pdf).
Use its approved words and meanings. Use active voice and consistent terms.
Use no more than 20 words in an instruction sentence.
Use no more than 25 words in a descriptive sentence.
Give one instruction per work step. Put conditions before actions when necessary.
Use technical names when the standard permits them. Keep identifiers, commands, and code unchanged.
Do not claim a complete STE check from sentence counts alone.

## Interview rules

- Confirm the scope and technical decisions before you draft or change an SDD.
- Read sources first. Reuse explicit user decisions about the scope and applicable examples.
- Give two or three concrete answer options for each question. Explain their effects.
- Mark recommendations clearly. Never select an answer for the user.
- Use a structured question tool when available. Use headers of 16 characters or fewer. Use the tool's built-in free-text option.
- If the tool is unavailable or rejects the request, ask the same questions in plain text with labeled options. End the turn and wait for an answer.
- Ask no more than three independent questions per round. Wait before you ask questions that depend on an unanswered choice.
- Wait for actual answers. Silence, cancelled questions, and skipped questions do not give consent.
- Keep unanswered matters open. Offer deferral when useful. Do not invent meaningless answer options.
- Reuse explicit answers. Ask about every new, missing, conflicting, or changed technical decision.
- Do not invent requirements, contracts, defaults, limits, or approval. Existing code and familiar patterns do not give consent.

## Procedure

1. Read AGENTS.md and the [project standards SDD](../../../docs/sdd/0001-project-standards.md).
2. Read the story PRD when applicable. Read related PRDs and SDDs across the repository.
3. Inspect related code and tests. Separate implementation evidence from drafts and old plans.
4. Confirm the story PRD or technical scope and the examples to reuse. Ask about what is not yet settled.
5. Establish PRD approval before you treat a story design as approved.
6. If approval is absent, ask to review the PRD, pause, or prepare a retrospective Draft.
7. A requested retrospective Draft can reference a Draft PRD. Do not imply product approval.
8. For technical-only topics, confirm their scope without inventing a PRD.
9. Present existing solutions first. Cite their source sections. Explain their fit with the code and product requirements.
10. Prefer compatible existing solutions over parallel designs or new dependencies. Reuse confirmed examples.
11. Explain necessary departures and conflicting examples. Give answer options for unresolved choices and wait for a decision.
12. Keep shared engineering constraints binding. Do not silently override the project standards SDD or AGENTS.md.
13. If a technical choice changes business behavior, ask about it and return to the PRD skill.
14. Do not change the PRD here. Resume after the user confirms the product decision and PRD.
15. Summarize the design decisions, their sources, trade-offs, and open questions.
16. Ask for confirmation only where it is missing. Wait for the answer before you draft.
17. Save an incomplete draft only when the user requests it. Keep unresolved choices open.
18. Use [the SDD template](templates/sdd.md), including for project standards. Keep every required field and section.
19. Use `docs/sdd/<NNNN>-<topic-slug>.md`. Continue the existing numbers.
20. Link the story's own PRD. For technical-only scope, mark PRD fields Not applicable.
21. Record the actual inspected code revision and PRD commit or Git blob. Compute draft blob references; never invent a SHA.
22. Map each applicable PRD criterion to a design section and a concrete check.
23. For technical-only topics, give technical checks without fake business criteria. Explain non-applicable sections.
24. Include an ordered implementation sequence. Do not paste a full implementation.
25. Review boundaries, data, contracts, access, failures, concurrent requests, migration, compatibility, and tests where applicable.
26. Ask about every new gap with answer options. Wait for the answer.
27. After you save the story SDD, update its link and confirmed dependencies in the existing [Vikunja task](https://todo.laufin.xyz/projects/7/28). Keep implementation status unchanged. If no task exists, ask before you create one.
28. Present the exact draft or revision diff. Ask the user to approve it, change it, or keep it as Draft.
29. Record only actual human approval for identified content. Never approve your own work.
30. Identify the Git revision of a committed document. Later changes need review again.
31. Review the SDD again when its PRD changes. Stop before coding.

## Verification and pitfalls

- Confirm that the interview occurred. Do not promote an unanswered proposal to an approved decision.
- Cite accepted examples and confirmed departures. Resolve conflicts with the user.
- Cover every applicable PRD criterion. Do not add business requirements or contradict shared standards.
- Report planned tests as planned. Do not report them as executed tests.
- Check the template, STE writing rules, links, source revisions, and requirement IDs.
- Keep process instructions in this skill. Do not add them to README, the board, or feature specifications.
- For a story SDD, check the Vikunja task link and release dependencies.
- Do not make other board or documentation changes unless the user requests them.
