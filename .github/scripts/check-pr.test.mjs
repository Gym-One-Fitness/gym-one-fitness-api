import { test } from 'node:test';
import assert from 'node:assert/strict';
import { metadata, checkIssue, checkReview, checkCommit, checkManifest } from './check-pr.mjs';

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
const review = {user:{id:55795965}, author_association:'CONTRIBUTOR', body:'Reviewer: Independent OpenCode\nRevision: ' + head + '\nVerdict: Ready'};

test('branch, destination and issue must agree', () => {
  assert.equal(metadata(pr, repo).issue, '7');
  for (const ref of ['dev', 'feature/8-example', 'test/7-example', 'feature/7-']) {
    assert.throws(() => metadata({...pr, head:{...pr.head,ref}}, repo));
  }
  assert.throws(() => metadata({...pr, body:body.replace('AC1 passed locally','')},repo));
  assert.throws(() => metadata({...pr, body:body + '\nAudit: ' + audit},repo));
});
test('require an open milestone issue with matching audit evidence', () => {
  const issue = {state:'open', milestone:{}, body:audit + '\n- [ ] AC1 — first\n- [ ] AC2 — second'};
  const evidence = 'AC1 passed on the fixture\nAC2 blocked by a missing fixture';
  checkIssue(issue, audit, evidence);
  for (const change of [{state:'closed'}, {pull_request:{}}, {milestone:null}, {body:''}]) {
    assert.throws(() => checkIssue({...issue,...change},audit, evidence));
  }
});
test('reject issues without criteria, longer audit IDs and missing or weak results', () => {
  const issue = {state:'open', milestone:{}, body:audit + '\n- [ ] AC1 — first\n- [ ] AC2 — second'};
  assert.throws(() => checkIssue({...issue, body: audit}, audit, 'AC1 passed on the fixture'));
  assert.throws(() => checkIssue({...issue, body: 'AI-2026-00370\n- [ ] AC1 — first'}, audit, 'AC1 passed on the fixture'));
  assert.throws(() => checkIssue(issue, audit, 'AC1 passed on the fixture'));
  assert.throws(() => checkIssue(issue, audit, 'AC1\nAC2 passed on the fixture'));
  assert.throws(() => checkIssue(issue, audit, 'AC1 passed\nAC2 passed on the fixture'));
  assert.throws(() => checkIssue(issue, audit, 'AC1 passed on the fixture\nAC1 failed on the fixture\nAC2 passed on the fixture'));
  assert.throws(() => checkIssue(issue, audit, 'AC1 AC2 passed on the fixture'));
  assert.throws(() => checkIssue(issue, audit, 'AC1 pending on the fixture\nAC2 passed on the fixture'));
  checkIssue(issue, audit, 'AC1 blocked by a missing fixture\nAC2 unverified until review');
  assert.throws(() => checkIssue({...issue, body: audit + '-extra\n- [ ] AC1 — first\n- [ ] AC2 — second'}, audit, 'AC1 passed on the fixture\nAC2 passed on the fixture'));
});
test('a ready PR accepts only passed evidence', () => {
  const issue = {state:'open', milestone:{}, body:audit + '\n- [ ] AC1 — first\n- [ ] AC2 — second'};
  checkIssue(issue, audit, 'AC1 passed on the fixture\nAC2 passed on the fixture', true);
  for (const weak of ['AC1 failed on the fixture', 'AC1 blocked by a missing fixture', 'AC1 unverified until review']) {
    assert.throws(() => checkIssue(issue, audit, weak + '\nAC2 passed on the fixture', true));
    checkIssue(issue, audit, weak + '\nAC2 passed on the fixture', false);
  }
});
test('the status must follow the criterion, not appear anywhere in the narrative', () => {
  const issue = {state:'open', milestone:{}, body:audit + '\n- [ ] AC1 — first'};
  for (const negated of ['AC1 not passed on the fixture', 'AC1 was passed by mistake on the fixture']) {
    assert.throws(() => checkIssue(issue, audit, negated, true));
    assert.throws(() => checkIssue(issue, audit, negated, false));
  }
  checkIssue(issue, audit, 'AC1 passed: blocked push was refused', true);
  checkIssue(issue, audit, 'AC1 passed: blocked push was refused', false);
});
test('commit audit and agent trailers must be exact and in the trailer block', () => {
  checkCommit('Reserve checks\n\nAI-Audit: ' + audit + '\nAI-Agent: OpenCode', audit);
  assert.throws(() => checkCommit('Reserve checks\n\nAI-Audit: ' + audit + ' prose\nAI-Agent: OpenCode', audit));
  assert.throws(() => checkCommit('Reserve checks\n\nAI-Audit: ' + audit, audit));
  assert.throws(() => checkCommit('AI-Audit: ' + audit + '\n\nReserve checks', audit));
  assert.throws(() => checkCommit('Reserve checks\n\nAI-Audit: AI-2026-0038\nAI-Agent: OpenCode', audit));
  assert.throws(() => checkCommit('Reserve checks\n\nAI-Audit: ' + audit + '\nAI-Audit: AI-2026-0038\nAI-Agent: OpenCode', audit));
});
test('review poster identity is independent of viewer author association', () => {
  for (const author_association of ['OWNER','MEMBER','COLLABORATOR','CONTRIBUTOR','NONE',undefined]) {
    checkReview({...review,author_association},pr,'critical',true);
  }
});
test('stale, untrusted or insufficient review fails', () => {
  checkReview(review,pr,'low',false);
  for (const author_association of ['OWNER','MEMBER','COLLABORATOR','CONTRIBUTOR','NONE']) {
    assert.throws(() => checkReview({...review,user:{id:1},author_association},pr,'low',false), /trusted repository maintainer/);
  }
  assert.throws(() => checkReview({...review,user:null},pr,'low',false), /trusted repository maintainer/);
  assert.throws(() => checkReview({...review,user:{}},pr,'low',false), /trusted repository maintainer/);
  assert.throws(() => checkReview({...review,body:review.body.replace(head,'stale')},pr,'low',false));
  assert.throws(() => checkReview({...review,body:review.body.replace('Verdict: Ready','Verdict: Changes needed')},pr,'low',false));
  checkReview(review,pr,'critical',false);
  checkReview(review,pr,'low',true);
  checkReview({...review,body:review.body.replace('OpenCode','OpenAI')},pr,'critical',true);
});
test('approved reviewers are accepted at every risk level and unapproved names are refused', () => {
  const named = name => ({...review, body: review.body.replace('Independent OpenCode', name)});
  for (const risk of ['low','medium','high','critical']) {
    for (const name of ['Independent OpenAI','Independent OpenCode','Independent OpenCode (Kimi K3.1 Pro)']) checkReview(named(name),pr,risk,true);
    for (const name of ['Independent Gemini 4 Argon','Independent OpenCode (Gemini 4 Argon)','Independent OpenCode (Kimi K3.1 Pro) extra','Owner']) {
      assert.throws(() => checkReview(named(name),pr,risk,true), name + ' at ' + risk);
    }
  }
});
const manifestUrl = 'https://github.com/Gym-One-Fitness/gym-one-fitness-docs/blob/' + head + '/releases/v0.1.0.json';
const bound = body => body + '\nRelease: v0.1.0\nManifest: ' + manifestUrl;
const boundReview = who => ({...review, body: review.body.replace('Independent OpenCode', who) + '\nRelease: v0.1.0\nManifest: ' + manifestUrl + '\nCandidate: ' + head});

test('promotions require sequential branches, pinned manifest and the correct reviewer', () => {
  for (const [from,to,who] of [['dev','test','GPT-6.3 Astra'],['test','main','Owner']]) {
    const release = {...pr,head:{...pr.head,ref:from},base:{ref:to},body:bound(pr.body)};
    assert.throws(() => metadata({...pr,base:{ref:to},head:{...pr.head,ref:from}},repo));
    metadata(release,repo);
    assert.throws(() => metadata({...release,head:pr.head},repo));
    assert.throws(() => checkReview(review,release,'critical',true));
    checkReview(boundReview(who),release,'critical',true);
  }
});
test('a promotion manifest must be pinned, match the release and freeze the candidate', () => {
  const release = {...pr,head:{...pr.head,ref:'dev'},base:{ref:'test'},body:bound(pr.body)};
  metadata(release,repo);
  assert.throws(() => metadata({...release,body:release.body.replace('releases/v0.1.0.json','release.md')},repo));
  assert.throws(() => metadata({...release,body:release.body.replace('Release: v0.1.0','Release: v0.1.0-x.y')},repo));
  const manifest = frozen => JSON.stringify({release:'v0.1.0', destination:'test', frozen});
  checkManifest(manifest({api: head, docs: 'b'.repeat(40)}), release, 'v0.1.0', 'test');
  assert.throws(() => checkManifest(manifest({docs: 'b'.repeat(40)}), release, 'v0.1.0', 'test'));
  assert.throws(() => checkManifest(manifest({api: head, docs: 'short'}), release, 'v0.1.0', 'test'));
  assert.throws(() => checkManifest(JSON.stringify({release:'v0.1.1', destination:'test', frozen:{api:head}}), release, 'v0.1.0', 'test'));
  assert.throws(() => checkManifest(JSON.stringify({release:'v0.1.0', destination:'main', frozen:{api:head}}), release, 'v0.1.0', 'test'));
  assert.throws(() => checkManifest('{ not json', release, 'v0.1.0', 'test'));
});
test('a promotion review must name the same release, manifest and candidate', () => {
  const release = {...pr,head:{...pr.head,ref:'dev'},base:{ref:'test'},body:bound(pr.body)};
  checkReview(boundReview('GPT-6.3 Astra'),release,'critical',true);
  assert.throws(() => checkReview({...boundReview('GPT-6.3 Astra'), body: boundReview('GPT-6.3 Astra').body.replace('Release: v0.1.0', 'Release: v0.1.1')},release,'critical',true));
  assert.throws(() => checkReview({...boundReview('GPT-6.3 Astra'), body: boundReview('GPT-6.3 Astra').body.replace(manifestUrl, manifestUrl.replace(head, 'c'.repeat(40)))},release,'critical',true));
  assert.throws(() => checkReview({...boundReview('GPT-6.3 Astra'), body: boundReview('GPT-6.3 Astra').body.replace('Candidate: ' + head, 'Candidate: ' + 'd'.repeat(40))},release,'critical',true));
  assert.throws(() => checkReview({...review, body: review.body.replace('Independent OpenCode', 'GPT-6.3 Astra')},release,'critical',true));
});
