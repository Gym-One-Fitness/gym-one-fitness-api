# Engineering handoff

Use the [delivery workflow](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/main/docs/git-workflow.md) and the applicable repository instructions. One issue, one branch, one PR to dev. Never push directly to dev, test or main.

- Claim an open milestone issue, record its audit ID as a cross-reference in the body and post a start update. Keep prompts and register details out of public issues and PRs. Use a dedicated worktree if another agent is busy here.
- Start from origin/dev. Use feature, fix, refactor, docs, testing, chore or authorised hotfix followed by a slash, issue number, hyphen and short description.
- Use AI-Audit and AI-Agent trailers. Record progress, blockers, actual tests and PR links in the issue. Keep the issue open through release validation.
- Open a draft PR with the supplied template. Run the repository checks and the metadata tests. Hand off the exact head to a fresh independent reviewer in a separate thread, chat or agent. Any model may review under the current owner review policy; record the actual provider and model. Self-review does not count, and the reviewer must not be the implementation session.
- To enable the local pre-push guard, inspect .githooks/pre-push and install a copy in the active Git hooks directory. Preserve any existing hook. Local hooks and CI do not replace server protection.

The optional Engineering evidence workflow checks pull request metadata only. Draft pull requests report a separate `Draft metadata (not review evidence)` check; only non-draft runs validate the linked review comment against the current pull request state. It is not a required status check, an independent review gate or a merge approval, and editing or withdrawing a linked comment does not retrigger it. Verify the current review comment, independence and branch protection separately before merging. Reviewer identity and same-account sessions remain typed declarations accepted as residual risk ([docs #44](https://github.com/Gym-One-Fitness/gym-one-fitness-docs/issues/44)); record the actual provider and model or report the evidence as unavailable.
