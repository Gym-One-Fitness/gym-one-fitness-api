import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { metadata, checkIssue, checkReview, checkCommit, checkManifest, run } from './check-pr.mjs';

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

function jsonResponse(value) {
  return {
    ok: true,
    status: 200,
    async json() { return value; },
    async text() { return typeof value === 'string' ? value : JSON.stringify(value); },
  };
}

function errorResponse(status) {
  return {
    ok: false,
    status,
    async json() { throw Error('Unexpected JSON read'); },
    async text() { throw Error('Unexpected text read'); },
  };
}

function fullBody(reviewValue) {
  return [
    'Issue: #7', 'Audit: ' + audit, 'Risk: low', 'Review: ' + reviewValue,
    '## Scope', 'Check fixture metadata', '## Acceptance evidence',
    'AC1 passed on the fixture', 'AC2 passed on the fixture',
    '## Verification', 'Node tests passed', '## Risk and rollback', 'Revert the fixture',
    '## Independent review', 'Recorded in a review comment'
  ].join('\n');
}

const apiUrl = path => 'https://api.github.com/repos/' + repo + '/' + path;
const fixturePr = { ...pr, number: 7, draft: false, state: 'open', html_url: 'https://github.com/' + repo + '/pull/7', issue_url: apiUrl('issues/7'), changed_files: 1 };
const fixtureReview = {
  user: { id: 55795965 },
  author_association: 'CONTRIBUTOR',
  issue_url: fixturePr.issue_url,
  body: 'Reviewer: Independent OpenCode\nRevision: ' + head + '\nVerdict: Ready',
};

function fixtureEnv(pullRequest) {
  const dir = mkdtempSync(join(tmpdir(), 'api-pr-event-'));
  const file = join(dir, 'event.json');
  writeFileSync(file, JSON.stringify({ pull_request: pullRequest }));
  return { dir, env: { GITHUB_EVENT_PATH: file, GITHUB_REPOSITORY: repo, GITHUB_TOKEN: 'fixture-token' } };
}

function routeFetch(routes) {
  return async url => {
    if (!(url in routes)) throw Error('Unexpected GitHub fixture request: ' + url);
    return routes[url];
  };
}

function commitRoute(message = 'Change fixture\n\nAI-Audit: ' + audit + '\nAI-Agent: OpenCode') {
  return jsonResponse({ commit: { message } });
}

function openIssue() {
  return jsonResponse({ state: 'open', milestone: {}, body: audit + '\n- [ ] AC1 — first\n- [ ] AC2 — second' });
}

test('engineering evidence workflow keeps draft metadata distinct and runs untrusted code read-only', () => {
  const workflow = readFileSync('.github/workflows/engineering.yml', 'utf8');
  assert.match(workflow, /on:\n  pull_request:\n/);
  assert.doesNotMatch(workflow, /pull_request_target/);
  assert.match(workflow, /name: \$\{\{ github\.event\.pull_request\.draft && 'Draft metadata \(not review evidence\)' \|\| 'Engineering evidence' \}\}/);
  assert.match(workflow, /permissions:\n  contents: read\n  issues: read\n  pull-requests: read\n/);
  assert.doesNotMatch(workflow, /^\s*[a-z-]+:\s*write\s*$/m);
  assert.doesNotMatch(workflow, /write-all/);
  assert.match(workflow, /persist-credentials: false/);
  assert.doesNotMatch(workflow, /\$\{\{\s*secrets\./);
  assert.match(workflow, /GITHUB_TOKEN: \$\{\{ github\.token \}\}/);
});

test('entry point validates a ready issue branch with a current trusted review', async () => {
  const eventPr = { ...fixturePr, body: fullBody(fixturePr.html_url + '#issuecomment-1234') };
  const { dir, env } = fixtureEnv(eventPr);
  const logs = [];
  try {
    await run({
      env,
      fetchImpl: routeFetch({
        [apiUrl('pulls/7')]: jsonResponse(eventPr),
        [apiUrl('issues/7')]: openIssue(),
        [apiUrl('commits/' + head)]: commitRoute(),
        [apiUrl('pulls/7/files?per_page=100')]: jsonResponse([{ filename: 'README.md' }]),
        [apiUrl('issues/comments/1234')]: jsonResponse(fixtureReview),
      }),
      log: line => logs.push(line),
    });
    assert.match(logs.join('\n'), /Review reference checked/);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('draft metadata feedback is separate from current review evidence', async () => {
  const draftPr = { ...fixturePr, draft: true, body: fullBody('pending') };
  const { dir, env } = fixtureEnv(draftPr);
  const logs = [];
  try {
    await run({
      env,
      fetchImpl: routeFetch({
        [apiUrl('pulls/7')]: jsonResponse(draftPr),
        [apiUrl('issues/7')]: openIssue(),
        [apiUrl('commits/' + head)]: commitRoute('Draft fixture\n\nAI-Audit: ' + audit + '\nAI-Agent: OpenCode'),
      }),
      log: line => logs.push(line),
    });
    assert.match(logs.join('\n'), /Draft metadata checked\. Not review evidence\./);
    assert.doesNotMatch(logs.join('\n'), /Review reference checked/);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('old draft events and changed revisions are rejected on an unchanged SHA', async () => {
  const draftEvent = { ...fixturePr, draft: true, body: fullBody('pending') };
  const liveReady = { ...fixturePr, draft: false, body: fullBody(fixturePr.html_url + '#issuecomment-1234') };
  const oldDraft = fixtureEnv(draftEvent);
  try {
    await assert.rejects(
      () => run({ env: oldDraft.env, fetchImpl: routeFetch({ [apiUrl('pulls/7')]: jsonResponse(liveReady) }), log: () => {} }),
      /draft state changed since this event/
    );
  } finally {
    rmSync(oldDraft.dir, { recursive: true, force: true });
  }

  const readyEvent = { ...fixturePr, body: fullBody(fixturePr.html_url + '#issuecomment-1234') };
  const liveDraft = { ...readyEvent, draft: true, body: fullBody('pending') };
  const newDraft = fixtureEnv(readyEvent);
  try {
    await assert.rejects(
      () => run({ env: newDraft.env, fetchImpl: routeFetch({ [apiUrl('pulls/7')]: jsonResponse(liveDraft) }), log: () => {} }),
      /draft state changed since this event/
    );
  } finally {
    rmSync(newDraft.dir, { recursive: true, force: true });
  }

  const movedHead = { ...readyEvent, head: { ...readyEvent.head, sha: 'c'.repeat(40) } };
  const changed = fixtureEnv(readyEvent);
  try {
    await assert.rejects(
      () => run({ env: changed.env, fetchImpl: routeFetch({ [apiUrl('pulls/7')]: jsonResponse(movedHead) }), log: () => {} }),
      /head changed since this event/
    );
  } finally {
    rmSync(changed.dir, { recursive: true, force: true });
  }

  const movedBase = { ...readyEvent, base: { ref: 'test' } };
  const baseChanged = fixtureEnv(readyEvent);
  try {
    await assert.rejects(
      () => run({ env: baseChanged.env, fetchImpl: routeFetch({ [apiUrl('pulls/7')]: jsonResponse(movedBase) }), log: () => {} }),
      /base changed since this event/
    );
  } finally {
    rmSync(baseChanged.dir, { recursive: true, force: true });
  }
});

test('withdrawn or deleted review evidence is refused on an unchanged SHA', async () => {
  const eventPr = { ...fixturePr, body: fullBody(fixturePr.html_url + '#issuecomment-1234') };
  const { dir, env } = fixtureEnv(eventPr);
  const withdrawn = { ...fixtureReview, body: fixtureReview.body.replace('Verdict: Ready', 'Verdict: Changes needed') };
  const base = {
    [apiUrl('pulls/7')]: jsonResponse(eventPr),
    [apiUrl('issues/7')]: openIssue(),
    [apiUrl('commits/' + head)]: commitRoute(),
    [apiUrl('pulls/7/files?per_page=100')]: jsonResponse([{ filename: 'README.md' }]),
  };
  try {
    await assert.rejects(
      () => run({ env, fetchImpl: routeFetch({ ...base, [apiUrl('issues/comments/1234')]: jsonResponse(withdrawn) }), log: () => {} }),
      /Expected values|Verdict|Ready/i
    );
    await assert.rejects(
      () => run({ env, fetchImpl: routeFetch({ ...base, [apiUrl('issues/comments/1234')]: errorResponse(404) }), log: () => {} }),
      /GitHub read failed: 404/
    );
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('superseded review evidence uses the current pull request body on an unchanged SHA', async () => {
  const staleEvent = { ...fixturePr, body: fullBody(fixturePr.html_url + '#issuecomment-1234') };
  const current = { ...fixturePr, body: fullBody(fixturePr.html_url + '#issuecomment-5678') };
  const { dir, env } = fixtureEnv(staleEvent);
  const superseded = { ...fixtureReview, body: fixtureReview.body.replace('Verdict: Ready', 'Verdict: Changes needed') };
  const routes = {
    [apiUrl('pulls/7')]: jsonResponse(current),
    [apiUrl('issues/7')]: openIssue(),
    [apiUrl('commits/' + head)]: commitRoute(),
    [apiUrl('pulls/7/files?per_page=100')]: jsonResponse([{ filename: 'README.md' }]),
    [apiUrl('issues/comments/1234')]: jsonResponse(fixtureReview),
    [apiUrl('issues/comments/5678')]: jsonResponse({ ...superseded, id: 5678 }),
  };
  try {
    await assert.rejects(
      () => run({ env, fetchImpl: routeFetch(routes), log: () => {} }),
      /Expected values|Verdict|Ready/i
    );
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('an untrusted account claiming Owner is refused on production', () => {
  const prodPr = { ...pr, head: { ...pr.head, ref: 'test' }, base: { ref: 'main' }, body: bound(pr.body) };
  const claim = {
    ...review,
    user: { id: 1 },
    author_association: 'COLLABORATOR',
    body: 'Reviewer: Owner\nRevision: ' + head + '\nVerdict: Ready\nRelease: v0.1.0\nManifest: ' + manifestUrl + '\nCandidate: ' + head,
  };
  assert.throws(() => checkReview(claim, prodPr, 'critical', true), /trusted repository maintainer/);
});
