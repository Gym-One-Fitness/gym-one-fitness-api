import { test } from 'node:test';
import assert from 'node:assert/strict';
import { metadata, checkIssue, checkReview } from './check-pr.mjs';

const repo = 'Gym-One-Fitness/example';
const audit = 'AI-2026-0037';
const head = 'a'.repeat(40);
const body = [
  'Issue: #7', 'Audit: ' + audit, 'Risk: low', 'Review: pending',
  '## Scope', 'Test the example', '## Acceptance evidence', 'AC1 passed locally',
  '## Verification', 'Unit tests passed', '## Risk and rollback', 'Revert the example',
  '## Independent review', 'Awaiting a fresh session'
].join('\n');
const pr = { head: { ref: 'feature/7-example', sha: head, repo: { full_name: repo } }, base: { ref: 'dev' }, body };
const review = {author_association:'MEMBER', body:'Reviewer: Independent OpenCode\nRevision: ' + head + '\nVerdict: Ready'};

test('branch, destination and issue must agree', () => {
  assert.equal(metadata(pr, repo).issue, '7');
  for (const ref of ['dev', 'feature/8-example', 'test/7-example', 'feature/7-']) {
    assert.throws(() => metadata({...pr, head:{...pr.head,ref}}, repo));
  }
  assert.throws(() => metadata({...pr, body:body.replace('AC1 passed locally','')},repo));
  assert.throws(() => metadata({...pr, body:body + '\nAudit: ' + audit},repo));
});
test('require an open milestone issue with matching audit evidence', () => {
  const issue = {state:'open', milestone:{}, body:audit};
  checkIssue(issue, audit);
  const numbered = {...issue, body:audit + '\n- [ ] AC1 — first\n- [ ] AC2 — second'};
  assert.throws(() => checkIssue(numbered, audit, 'AC1 passed'));
  checkIssue(numbered, audit, 'AC1 passed and AC2 passed');
  for (const change of [{state:'closed'}, {pull_request:{}}, {milestone:null}, {body:''}]) {
    assert.throws(() => checkIssue({...issue,...change},audit));
  }
});
test('stale, untrusted or insufficient review fails', () => {
  checkReview(review,pr,'low',false);
  assert.throws(() => checkReview({...review,author_association:'NONE'},pr,'low',false));
  assert.throws(() => checkReview({...review,body:review.body.replace(head,'stale')},pr,'low',false));
  assert.throws(() => checkReview(review,pr,'critical',false));
  assert.throws(() => checkReview(review,pr,'low',true));
  checkReview({...review,body:review.body.replace('OpenCode','OpenAI')},pr,'critical',true);
});
test('promotions require sequential branches, pinned manifest and the correct reviewer', () => {
  for (const [from,to,who] of [['dev','test','GPT-6.3 Astra'],['test','main','Owner']]) {
    const release = {...pr,head:{...pr.head,ref:from},base:{ref:to}};
    assert.throws(() => metadata(release,repo));
    release.body += '\nRelease: v0.1.0\nManifest: https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/' + head + '/release.md';
    metadata(release,repo);
    assert.throws(() => metadata({...release,head:pr.head},repo));
    assert.throws(() => checkReview(review,release,'critical',true));
    checkReview({...review,body:review.body.replace('Independent OpenCode',who)},release,'critical',true);
  }
});
