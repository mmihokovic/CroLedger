// Offline conversion of single-line environment assignments. Never evaluate values.
const { readFileSync, writeFileSync } = require('node:fs');

function migrate(text, previous) {
  if (!/^[A-Za-z][A-Za-z0-9]*$/.test(previous) || previous.toLowerCase() === 'croledger')
    throw new Error('Specify the previous application name.');
  const replacements = new Map([
    [previous + '_MODE', 'CROLEDGER_MODE'],
    [previous + '_PORT', 'CROLEDGER_PORT'],
    [previous + '__Mode', 'CroLedger__Mode'],
    [previous + '__StatePath', 'CroLedger__StatePath'],
    ['ConnectionStrings__' + previous, 'ConnectionStrings__CroLedger'],
  ].map(([key, target]) => [key.toLowerCase(), target]));
  const targets = [...replacements.values()];
  const seen = new Set();
  let changed = 0;
  const output = text.split('\n').map((line, i) => {
    if (/^\s*(#|$)/.test(line)) return line;
    const match = /^(\s*(?:export[ \t]+)?)([\w]+)([ \t]*=)(.*?)(\r?)$/.exec(line);
    if (!match || /\$|\\\s*$/.test(match[4]) ||
        !/^\s*(?:"[^"]*"|'[^']*'|[^'"#]*)(?:#.*)?$/.test(match[4]))
      throw new Error('Review complex assignment on line ' + (i + 1) + ' manually.');
    const [, prefix, key, equals, value, ending] = match;
    const target = replacements.get(key.toLowerCase());
    const canonical = target ?? targets.find(name => name.toLowerCase() === key.toLowerCase());
    if (!canonical) return line;
    if (seen.has(canonical)) throw new Error('Conflicting assignments for ' + canonical + '.');
    seen.add(canonical);
    if (!target) return line;
    changed++;
    return prefix + target + equals + value + ending;
  }).join('\n');
  if (!changed) throw new Error('No matching settings found.');
  return output;
}

if (require.main === module) {
  const [, , previous, input, output] = process.argv;
  try {
    if (!previous || !input || !output)
      throw new Error('Usage: node tools/migrate-env.cjs PREVIOUS_NAME INPUT OUTPUT');
    const text = new TextDecoder('utf-8', { fatal: true }).decode(readFileSync(input));
    writeFileSync(output, migrate(text, previous), { flag: 'wx', mode: 0o600 });
  } catch (error) {
    console.error(error.code ?? error.message);
    process.exitCode = 1;
  }
}
module.exports = migrate;
