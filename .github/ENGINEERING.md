# Engineering handoff

Use the [delivery workflow](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/dev/docs/git-workflow.md) and the applicable repository instructions. One issue, one branch, one PR to dev. Never push directly to dev, test or main.

- Claim an open milestone issue, record its private audit ID in the body and post a start update. Use a dedicated worktree if another agent is busy here.
- Start from origin/dev. Use feature, fix, refactor, docs, testing, chore or authorised hotfix followed by a slash, issue number, hyphen and short description.
- Use AI-Audit and AI-Agent trailers. Record progress, blockers, actual tests and PR links in the issue. Keep the issue open through release validation.
- Open a draft PR with the supplied template. Run the repository checks and the metadata tests. Hand off the exact head to a fresh reviewer. Workflow and policy changes require independent OpenAI review.
- To enable the local pre-push guard, inspect .githooks/pre-push and install a copy in the active Git hooks directory. Preserve any existing hook. Local hooks and CI do not replace server protection.
