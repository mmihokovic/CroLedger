const { test } = require('node:test');
const assert = require('node:assert/strict');
const { evaluate } = require('./policy.cjs');

const sha = 'a'.repeat(40);
const event = {
  action: 'created', sender: { id: 1 }, issue: { number: 7, pull_request: {} },
  repository: { id: 2, owner: { type: 'User', id: 1 }, default_branch: 'main' },
  comment: { user: { id: 1 }, html_url: 'https://example.test/review',
    body: ['/finance-review pass ' + sha, 'Impact: No accounting paths change.',
      'Controls: Compared all modified paths.', 'Evidence: Reviewed the diff and unit test results.'].join('\n') },
};
const pr = { number: 7, state: 'open', base: { ref: 'main', repo: { id: 2 } }, head: { sha } };

test('only an explicit decision on the current revision produces a status', () => {
  assert.equal(evaluate(event, pr).state, 'success');
  assert.equal(evaluate(event, pr).target_url, event.comment.html_url);
  assert.equal(evaluate(event, { ...pr, head: { sha: 'b'.repeat(40) } }), null);
  const hold = structuredClone(event);
  hold.comment.body = '/finance-review hold ' + sha + '\r\nReason: Reversal evidence is missing.';
  assert.equal(evaluate(hold, pr).state, 'failure');
});

test('reject other actors, edited comments, unrelated targets and incomplete evidence', () => {
  for (const change of [
    (e) => e.comment.user.id++, (e) => e.sender.id++, (e) => e.action = 'edited',
    (e) => delete e.issue.pull_request, (e) => e.issue.number++, (_, p) => p.state = 'closed',
    (_, p) => p.base.ref = 'release', (_, p) => p.base.repo.id++,
    (e) => e.comment.body = e.comment.body.split('\n')[0],
    (e) => e.comment.body = e.comment.body.replace(/Evidence:.*/, 'Evidence: TBD'),
    (e) => e.comment.body = 'quoted\n' + e.comment.body,
  ]) {
    const [e, p] = structuredClone([event, pr]);
    change(e, p);
    assert.equal(evaluate(e, p), null);
  }
});
