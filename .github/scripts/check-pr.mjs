import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';

function field(text, name) {
  const lines = text.split(/\r?\n/).filter(line => line.startsWith(name + ':'));
  assert.equal(lines.length, 1, 'Expected one ' + name + ' field');
  return lines[0].slice(name.length + 1).trim();
}

export function metadata(pr, repo) {
  const body = pr.body || '';
  const issue = field(body, 'Issue');
  const audit = field(body, 'Audit');
  const risk = field(body, 'Risk');
  assert.equal(pr.head.repo?.full_name, repo, 'Use an issue branch in this repository');
  assert.match(issue, /^#[1-9]\d*$/);
  assert.match(audit, /^AI-\d{4}-\d{4}$/);
  assert.match(risk, /^(low|medium|high|critical)$/);
  for (const heading of ['Scope', 'Acceptance evidence', 'Verification', 'Risk and rollback', 'Independent review']) {
    const section = body.split('## ' + heading + '\n')[1]?.split('\n## ')[0]?.trim();
    assert.ok(section && !/^(Describe the outcome|AC1 — Expected behaviour|Commands, results|Describe security|Keep this PR)/.test(section), 'Complete ' + heading);
  }
  assert.match(body, /\bAC\d+\b/);
  const base = pr.base.ref;
  if (base === 'dev') {
    const match = /^(feature|fix|refactor|docs|testing|chore|hotfix)\/([1-9]\d*)-[a-z0-9]+(?:-[a-z0-9]+)*$/.exec(pr.head.ref);
    assert.equal(match?.[2], issue.slice(1), 'Branch must match the issue');
  } else {
    assert.ok(base === 'test' || base === 'main', 'Unexpected destination');
    assert.equal(pr.head.ref, base === 'test' ? 'dev' : 'test');
    assert.match(field(body, 'Release'), /^v\d+\.\d+\.\d+(?:-[\w.-]+)?$/);
    assert.match(field(body, 'Manifest'), /^https:\/\/github\.com\/Gym-One-Fitness\/gym-one-fitness-docs\/blob\/[0-9a-f]{40}\/.+$/);
  }
  return { issue: issue.slice(1), audit, risk, review: field(body, 'Review') };
}

export function checkIssue(issue, audit, evidence, final = false) {
  assert.equal(issue.state, 'open', 'Issue must remain open through validation');
  assert.ok(!issue.pull_request && issue.milestone, 'Expected a milestone issue');
  assert.ok((issue.body || '').match(/(?<![\w-])AI-\d{4}-\d{4}(?![\w-])/g)?.includes(audit), 'Record the audit ID on the issue');
  const criteria = [...issue.body.matchAll(/^\s*[-*] \[[ xX]\] (AC\d+)\b/gm)].map(([, id]) => id);
  assert.ok(criteria.length > 0, 'Issue must list acceptance criteria');
  const results = evidenceResults(evidence);
  for (const id of criteria) {
    assert.ok(results.has(id), 'Missing evidence for ' + id);
    if (final) assert.ok(/\bpassed\b/i.test(results.get(id)) && !/\b(failed|blocked|unverified)\b/i.test(results.get(id)), 'Only passed evidence supports a ready PR: ' + id);
  }
}

function evidenceResults(evidence) {
  const results = new Map();
  for (const line of (evidence || '').split(/\r?\n/).map(text => text.trim()).filter(Boolean)) {
    const ids = line.match(/\bAC\d+\b/g);
    if (!ids) continue;
    const id = ids[0];
    assert.ok(new Set(ids).size === 1, 'Map each result to one criterion: ' + line);
    assert.ok(new RegExp('^(?:[-*|]\\s*)?' + id + '\\b').test(line), 'Start each result with its criterion: ' + line);
    assert.match(line, /\b(passed|failed|blocked|unverified)\b/i, 'Record passed, failed, blocked or unverified for ' + id);
    assert.ok(line.split(/\s+/).length >= 4, 'Give substantive evidence for ' + id);
    assert.ok(!results.has(id), 'Duplicate evidence for ' + id);
    results.set(id, line);
  }
  return results;
}

export function checkCommit(message, audit) {
  const trailers = (message || '').trimEnd().split(/\n\s*\n/).pop().split('\n');
  const values = key => trailers.filter(line => line.startsWith(key + ': ')).map(line => line.slice(key.length + 2).trim());
  assert.deepEqual(values('AI-Audit'), [audit], 'Commit needs one AI-Audit trailer matching the branch');
  assert.ok(values('AI-Agent').length === 1 && values('AI-Agent')[0], 'Commit needs an AI-Agent trailer');
}

export function checkReview(comment, pr, risk, sensitive) {
  assert.ok(['OWNER','MEMBER','COLLABORATOR'].includes(comment.author_association), 'Review must be posted by a collaborator');
  assert.equal(field(comment.body, 'Revision'), pr.head.sha, 'Review is stale');
  assert.equal(field(comment.body, 'Verdict'), 'Ready');
  const reviewer = field(comment.body, 'Reviewer');
  if (pr.base.ref === 'main') assert.equal(reviewer, 'Owner');
  else if (pr.base.ref === 'test') assert.equal(reviewer, 'GPT-6.3 Astra');
  else if (sensitive || ['high','critical'].includes(risk)) assert.equal(reviewer, 'Independent OpenAI');
  else assert.match(reviewer, /^Independent (OpenCode|OpenAI)$/);
}

async function run() {
  const pr = JSON.parse(readFileSync(process.env.GITHUB_EVENT_PATH, 'utf8')).pull_request;
  pr.body = (pr.body || '').replaceAll('\r\n','\n');
  const repo = process.env.GITHUB_REPOSITORY;
  const { issue, audit, risk, review } = metadata(pr, repo);
  async function get(path) {
    const response = await fetch('https://api.github.com/repos/' + repo + '/' + path, {
      headers: { Authorization: 'Bearer ' + process.env.GITHUB_TOKEN }, redirect: 'error'
    });
    if (!response.ok) throw Error('GitHub read failed: ' + response.status);
    return response.json();
  }
  checkIssue(await get('issues/' + issue), audit, pr.body.split('## Acceptance evidence\n')[1].split('\n## ')[0], !pr.draft);
  if (pr.base.ref === 'dev') {
    const commit = await get('commits/' + pr.head.sha);
    checkCommit(commit.commit.message, audit);
  }
  if (pr.draft) {
    console.log('Draft metadata checked. Independent review is outstanding.');
    return;
  }
  const prefix = pr.html_url + '#issuecomment-';
  assert.ok(review.startsWith(prefix) && /^\d+$/.test(review.slice(prefix.length)), 'Link the review comment on this PR');
  const comment = await get('issues/comments/' + review.slice(prefix.length));
  assert.equal(comment.issue_url, pr.issue_url);
  let sensitive = pr.changed_files > 100;
  const files = await get('pulls/' + pr.number + '/files?per_page=100');
  sensitive ||= files.some(f => [f.filename, f.previous_filename].some(path =>
    /(^|\/)(\.github|\.githooks|AGENTS\.md|opencode\.jsonc?|auth\w*|identity\w*|security|payments?|migrations?|health|permissions?|encryption|audit)([./]|$)/i.test(path || '')));
  checkReview(comment, pr, risk, sensitive);
  console.log('Review reference checked. Verify independence, release evidence and approval authority before merging.');
}
if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) await run();
