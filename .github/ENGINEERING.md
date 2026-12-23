# Engineering handoff

Use the [delivery workflow](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/docs/git-workflow.md) and the applicable repository instructions. One issue, one branch, one PR to dev. Never push directly to dev, test or main.

- Claim an open milestone issue, record its audit ID as a cross-reference in the body and post a start update. Keep prompts and register details out of public issues and PRs. Use a dedicated worktree if another agent is busy here.
- Start from origin/dev. Use feature, fix, refactor, docs, testing, chore or authorised hotfix followed by a slash, issue number, hyphen and short description.
- Use AI-Audit and AI-Agent trailers. Record progress, blockers, actual tests and PR links in the issue. Keep the issue open through release validation.
- Open a draft PR with the supplied template. Run the repository checks and the metadata tests. Hand off the exact head to a fresh independent reviewer from an approved OpenCode or OpenAI model, as set by the current owner review policy. Record the actual provider and model. Self-review does not count.
- To enable the local pre-push guard, inspect .githooks/pre-push and install a copy in the active Git hooks directory. Preserve any existing hook. Local hooks and CI do not replace server protection.
