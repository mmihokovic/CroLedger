'use strict';

// Only the repository owner can attest a separate review. Treat every comment as data.
function evaluate(event, pr) {
  const { action, comment, issue, repository, sender } = event;
  const owner = repository?.owner;
  if (action !== 'created' || !issue?.pull_request || owner?.type !== 'User' ||
      !Number.isSafeInteger(owner.id) || comment?.user?.id !== owner.id || sender?.id !== owner.id ||
      issue.number !== pr?.number || pr.state !== 'open' || pr.base?.repo?.id !== repository.id ||
      pr.base.ref !== 'main' || repository.default_branch !== 'main') return null;

  const lines = comment.body.trim().split(/\r?\n/);
  const command = /^\/finance-review (pass|hold) ([a-f0-9]{40})$/.exec(lines[0]);
  if (!command || command[2] !== pr.head.sha) return null;
  const hold = command[1] === 'hold';
  const fields = hold ? ['Reason'] : ['Impact', 'Controls', 'Evidence'];
  if (lines.length !== fields.length + 1) return null;
  for (const [index, label] of fields.entries()) {
    const line = lines[index + 1];
    if (!line.startsWith(label + ': ')) return null;
    const value = line.slice(label.length + 2).trim();
    if (value.length < 20 || /^(?:TBD|TODO|N\/A|<|\.\.\.)/i.test(value)) return null;
  }
  return {
    context: 'Financial logic review',
    state: hold ? 'failure' : 'success',
    description: hold ? 'Review requires changes' : 'Owner recorded scope, controls and evidence',
    target_url: comment.html_url,
  };
}

module.exports = { evaluate };
