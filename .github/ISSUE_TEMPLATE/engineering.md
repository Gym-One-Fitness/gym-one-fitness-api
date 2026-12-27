---
name: Engineering ticket
about: Plan a testable change and record implementation and review evidence
title: "[Ticket] v0.1 — "
---

<!-- Replace the version and describe one outcome. Use fictional data and sanitised evidence only. -->

## Scope

- AI audit ID and related handoff IDs where applicable, used only as cross-references. Keep prompts, register details and sensitive material out of this public repository.

- Parent epic or story, milestone and affected repositories
- Starting branch and base commit for each repository
- Requirement IDs, approved decisions, contract revision and wireframe references
- Intended user, outcome and explicit exclusions
- Dependencies, assumptions and decisions still needed

## Acceptance checks

- [ ] AC1 — Given the starting state, when the actor performs the action, the expected change is observable.
- [ ] AC2 — Given a denied or invalid request, the actor receives the expected response and protected state remains unchanged.
- [ ] AC3 — Describe the applicable boundary, retry, interruption or accessibility case and expected result.

Replace examples with the complete ticket criteria. Preserve existing labels and append new checks without renumbering. Include expected side effects and forbidden changes.

## Test plan and implementation evidence

| ID | Fixture and test name or manual steps | Expected result | Observed result and evidence | Status |
| --- | --- | --- | --- | --- |
| AC1 | | | | Unverified |
| AC2 | | | | Unverified |
| AC3 | | | | Unverified |

Use passed, failed, blocked or unverified. Add a row per check. Record exact commands, platform, environment, baseline failures and sanitised evidence. Distinguish simulated, integration and device results.

## Engineering progress

- Assigned agent, risk, owner, starting revision and issue branch
- Update this issue on start, significant progress, blockers, checks, PR, rework, integration and release validation.
- Link the exact reviewed revision, independent review, integration commit and release evidence. Keep the issue open until validated.

## Handoff

- Delivered commit per repository and changed files
- CI results for those commits and checks still outstanding
- Security, privacy, compatibility and recovery impact where applicable
- Remaining risks, blockers and next action
- [Independent review](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/docs/templates/independent-review.md) and revision reviewed
