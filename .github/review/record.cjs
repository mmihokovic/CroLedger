'use strict';

const { readFileSync } = require('node:fs');
const { evaluate } = require('./policy.cjs');

async function run() {
  const event = JSON.parse(readFileSync(process.env.GITHUB_EVENT_PATH, 'utf8'));
  const api = process.env.GITHUB_API_URL + '/repos/' + process.env.GITHUB_REPOSITORY;
  const headers = { Authorization: 'Bearer ' + process.env.GITHUB_TOKEN, Accept: 'application/vnd.github+json' };
  const response = await fetch(api + '/pulls/' + event.issue.number, { headers });
  if (!response.ok) throw Error('Could not read the PR: ' + response.status);
  const pr = await response.json();
  const status = evaluate(event, pr);
  if (!status) throw Error('Review rejected. Check the owner, current head SHA and required fields.');
  // Never run checkout, build tools or scripts from the PR. Write only to the reviewed SHA.
  const posted = await fetch(api + '/statuses/' + pr.head.sha, {
    method: 'POST', headers: { ...headers, 'Content-Type': 'application/json' }, body: JSON.stringify(status)
  });
  if (!posted.ok) throw Error('Could not publish the review status: ' + posted.status);
  console.log('Recorded ' + status.state + ' for PR #' + pr.number + ' at ' + pr.head.sha);
}

run().catch(error => { console.error(error.message); process.exitCode = 1; });
