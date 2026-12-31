---
name: create-prd
description: Create or revise PRDs through a guided interview.
---

# Create or revise a PRD

## When to use

Use this skill for one business user story and its requirements.
Keep business behavior in the PRD. Put architecture and code details in its SDD.
Give each user story one PRD and one SDD.
Group shared technical topics in separate SDDs. Do not invent user stories for technical topics.
Do not write an SDD or application code with this skill.

## Writing rules

Use [ASD-STE100 Simplified Technical English](https://www.asd-ste100.org/assets/files/ASD-STE100_ISSUE9.pdf).
Use its approved words and meanings. Use active voice and consistent terms.
Use no more than 20 words in an instruction sentence.
Use no more than 25 words in a descriptive sentence.
Give one instruction per work step. Put conditions before actions when necessary.
Use technical names when the standard permits them. Keep identifiers, commands, and code unchanged.
Do not claim a complete STE check from sentence counts alone.

## Interview rules

- Confirm the scope and business decisions before you draft or change a PRD.
- Read sources first. Reuse explicit user decisions about the scope and applicable examples.
- Give two or three concrete answer options for each question. Explain their effects.
- Mark recommendations clearly. Never select an answer for the user.
- Use a structured question tool when available. Use headers of 16 characters or fewer. Use the tool's built-in free-text option.
- If the tool is unavailable or rejects the request, ask the same questions in plain text with labeled options. End the turn and wait for an answer.
- Ask no more than three independent questions per round. Ask dependent questions after you receive their prerequisite answers.
- Wait for actual answers. Silence, cancelled questions, and skipped questions do not give consent.
- Keep unanswered matters open. Offer deferral when useful. Do not invent meaningless answer options.
- Reuse explicit answers. Do not repeat settled questions. Ask about every new, missing, conflicting, or changed business decision.

## Procedure

1. Read AGENTS.md and related PRDs and SDDs. Search the repository, not only one folder.
2. Record the source paths and sections. Separate current documents from drafts, old documents, and implementation plans.
3. Confirm the goal, document scope, and closest examples. Ask about what is not yet settled.
4. Ask about unresolved choices to reuse or change existing business rules. Explain any conflict between examples.
5. Clarify users, scenarios, scope, non-goals, permissions, visibility, failures, and acceptance criteria.
6. Prefer consistent terms and behavior. Do not adopt or depart from an example without confirmation.
7. Summarize the decisions and their sources. Ask for confirmation only where it is missing.
8. Wait for confirmation before you draft. Save an incomplete draft only when the user requests it.
9. Use [the PRD template](templates/prd.md). Keep every required field and section.
10. Use `docs/prd/<NNNN>-<story-slug>.md`. Follow the existing numbers. Link the story's own SDD.
11. Write observable business requirements. Use stable, story-prefixed acceptance-criterion IDs. Keep unaffected requirements and IDs during revisions.
12. For a requested retrospective migration, describe observed business behavior as a Draft. Do not imply approved product intent.
13. Keep technical evidence in the SDD. Do not copy technical choices from old plans into business requirements.
14. Check every substantive statement against user answers or sources that the user accepted.
15. Ask about gaps with answer options. Wait for answers. Do not fill gaps yourself.
16. After you save the PRD, update its link and confirmed dependencies in the existing [Vikunja task](https://todo.laufin.xyz/projects/7/28). Keep implementation status unchanged. If no task exists, ask before you create one.
17. Present the exact draft or revision diff. Ask the user to approve it, change it, or keep it as Draft.
18. Record only actual human approval for identified content. Writing or merging does not give approval.
19. Identify the Git revision of a committed document. Later changes need review again.
20. Identify SDDs that a PRD change affects. Stop after the PRD and its task-link update.

## Verification and pitfalls

- Confirm that the interview occurred. Each decision needs an answer or an accepted source.
- Check related PRDs and SDDs. Cite accepted examples and confirmed departures.
- Keep only business requirements and observable acceptance criteria in the PRD.
- Keep unresolved matters visible. Draft, approved, and implemented are different states.
- Check the template, STE writing rules, links, and requirement IDs.
- Check the Vikunja task link and release dependencies. Do not make other board or specification changes unless the user requests them.
