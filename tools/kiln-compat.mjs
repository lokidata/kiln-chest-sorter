// What the workflow "Kiln compatibility" needs: which Kiln is the newest, building the mod with it, and what to report.
//   git ls-remote --tags <kiln> | node tools/kiln-compat.mjs newest
//   node tools/kiln-compat.mjs current
//   node tools/kiln-compat.mjs use <version>
//   node tools/kiln-compat.mjs issue <version> <url of the run> <folder for title.txt and body.md> <log>...
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const project = 'src/KilnChestSorter/KilnChestSorter.csproj';
const files = [project, 'tests/KilnChestSorter.Tests/KilnChestSorter.Tests.csproj', 'nuget.config'];
const maxLines = 30;

/** The newest version among the tags `git ls-remote --tags` prints. */
export function newestVersion(refs) {
  const versions = [...refs.matchAll(/refs\/tags\/v(\d+\.\d+\.\d+(?:-[0-9a-z]+(?:\.[0-9a-z]+)*)?)$/gm)].map(m => m[1]);
  if (versions.length === 0) throw new Error('there is no Kiln version among the tags');
  return versions.sort(compare).at(-1);
}

// The order of semver.org: numbers by value, and a version after its own pre-releases.
function compare(a, b) {
  const [[numbersA, ...preA], [numbersB, ...preB]] = [a, b].map(v => v.split('-'));
  return compareParts(numbersA.split('.'), numbersB.split('.'))
    || preB.length - preA.length
    || compareParts((preA[0] ?? '').split('.'), (preB[0] ?? '').split('.'));
}

function compareParts(a, b) {
  for (let i = 0; i < Math.min(a.length, b.length); i++) {
    if (a[i] === b[i]) continue;
    const [numberA, numberB] = [a[i], b[i]].map(p => /^\d+$/.test(p));
    if (numberA && numberB) return a[i] - b[i];
    if (numberA !== numberB) return numberA ? -1 : 1;
    return a[i] < b[i] ? -1 : 1;
  }
  return a.length - b.length;
}

/** The Kiln version a project file builds with. */
export function currentVersion(text) {
  const version = text.match(/Sdk="Kiln\.Sdk\/([^"]+)"/)?.[1];
  if (!version) throw new Error('the project does not name Kiln.Sdk');
  return version;
}

/** A file's text with another Kiln version. */
export function useVersion(text, from, to) {
  if (!text.includes(from)) throw new Error(`Kiln ${from} is not named here`);
  return text.replaceAll(from, to);
}

/** The errors and failed tests of a log, once each. */
export function problems(log, root) {
  const lines = log.replace(/\u001b\[[0-9;]*m/g, '').split(/\r?\n/)
    .filter(l => /\berror [A-Z]+\d+\s*:|^\s*Failed \S/.test(l))
    .map(l => l.replaceAll(`${root}/`, '').replace(/ \[[^\]]+\.csproj[^\]]*\]$/, '').trim());
  return [...new Set(lines)];
}

/** The issue about a Kiln version the mod does not work with. */
export function issue(version, lines, run) {
  const shown = lines.slice(0, maxLines).map(l => l.replaceAll('```', "'''"));
  const left = lines.length - shown.length;
  const found = lines.length === 0
    ? 'The log has no line that says why; only the run does.'
    : ['```', ...shown, '```', ...(left > 0 ? [`and ${left} more, in the run.`] : [])].join('\n');
  return {
    title: `Kiln ${version}: the mod needs a look`,
    body: `The mod does not build without errors or deprecated calls, or its tests fail, with Kiln ${version}.\n\n${found}\n\n` +
      `The run: ${run}\n\nThe released version of the mod was not changed. Written by the workflow "Kiln compatibility".\n`,
  };
}

function main([command, ...args]) {
  switch (command) {
    case 'newest':
      return console.log(newestVersion(readFileSync(0, 'utf8')));
    case 'current':
      return console.log(currentVersion(readFileSync(project, 'utf8')));
    case 'use': {
      const from = currentVersion(readFileSync(project, 'utf8'));
      for (const file of files) writeFileSync(file, useVersion(readFileSync(file, 'utf8'), from, args[0]));
      return console.log(`Kiln ${from} -> ${args[0]}`);
    }
    case 'issue': {
      const [version, run, folder, ...logs] = args;
      const log = logs.filter(l => existsSync(l)).map(l => readFileSync(l, 'utf8')).join('\n');
      const made = issue(version, problems(log, process.cwd()), run);
      writeFileSync(join(folder, 'title.txt'), made.title);
      return writeFileSync(join(folder, 'body.md'), made.body);
    }
    default:
      throw new Error(`unknown command: ${command}`);
  }
}

if (process.argv[1] === fileURLToPath(import.meta.url)) main(process.argv.slice(2));
