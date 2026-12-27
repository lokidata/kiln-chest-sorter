import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { currentVersion, newestVersion, problems, issue, useVersion } from '../../tools/kiln-compat.mjs';

const tags = (...names) => names.map(n => `0123abc\trefs/tags/${n}`).join('\n');
const repo = path => readFileSync(new URL(`../../${path}`, import.meta.url), 'utf8');

test('the newest version is found by number, not by letter', () => {
  assert.equal(newestVersion(tags('v0.2.0-dev.33.9', 'v0.2.0-dev.33.38', 'v0.2.0-dev.4.40')), '0.2.0-dev.33.38');
});

test('a longer pre-release is newer than the one it continues', () => {
  assert.equal(newestVersion(tags('v0.2.0-dev.33.1', 'v0.2.0-dev.33')), '0.2.0-dev.33.1');
});

test('a stable version is newer than its pre-releases', () => {
  assert.equal(newestVersion(tags('v0.2.0', 'v0.2.0-dev.99', 'v0.1.9')), '0.2.0');
});

test('a beta is older than a dev version of a later number, and newer than none of the same', () => {
  assert.equal(newestVersion(tags('v0.2.0-beta.5', 'v0.3.0-dev.1')), '0.3.0-dev.1');
});

test('tags that are no version are skipped, peeled ones too', () => {
  assert.equal(newestVersion(tags('launcher-v9.9.9', 'v0.2.0-dev.1', 'v0.2.0-dev.1^{}', 'v1;rm -rf')), '0.2.0-dev.1');
});

test('no version at all is an error', () => {
  assert.throws(() => newestVersion(tags('nightly')), /no Kiln version/);
});

test('the version the mod is built with is read from its project', () => {
  assert.match(currentVersion(repo('src/KilnChestSorter/KilnChestSorter.csproj')), /^0\.\d+\.\d+/);
});

test('every place that names the Kiln version is switched', () => {
  const now = currentVersion(repo('src/KilnChestSorter/KilnChestSorter.csproj'));
  for (const path of ['src/KilnChestSorter/KilnChestSorter.csproj', 'tests/KilnChestSorter.Tests/KilnChestSorter.Tests.csproj', 'nuget.config']) {
    const switched = useVersion(repo(path), now, '9.8.7-dev.6');
    assert.ok(switched.includes('9.8.7-dev.6'), path);
    assert.ok(!switched.includes(now), path);
  }
});

test('a file without the version is an error: the check would test the old Kiln', () => {
  assert.throws(() => useVersion('<Project />', '0.2.0', '0.3.0'), /0\.2\.0/);
});

test('the problems are the errors and failed tests, once each and without the runner\'s folders', () => {
  const log = [
    '  Determining projects to restore...',
    '/home/runner/work/a/a/src/KilnChestSorter/KilnGame.cs(12,3): error CS0618: \'Items.Move\' is obsolete [/home/runner/work/a/a/src/x.csproj]',
    '/home/runner/work/a/a/src/KilnChestSorter/KilnGame.cs(12,3): error CS0618: \'Items.Move\' is obsolete [/home/runner/work/a/a/src/x.csproj]',
    '  \u001b[31mFailed Sorter.Moves_logs [12 ms]\u001b[0m',
    '    0 Error(s)',
    'Build succeeded.',
  ].join('\n');
  assert.deepEqual(problems(log, '/home/runner/work/a/a'), [
    'src/KilnChestSorter/KilnGame.cs(12,3): error CS0618: \'Items.Move\' is obsolete',
    'Failed Sorter.Moves_logs [12 ms]',
  ]);
});

test('an issue names the version, the problems and the run', () => {
  const made = issue('0.2.0-dev.40', ['a.cs(1,1): error CS1: gone'], 'https://example.org/run');
  assert.equal(made.title, 'Kiln 0.2.0-dev.40: the mod needs a look');
  assert.match(made.body, /a\.cs\(1,1\): error CS1: gone/);
  assert.match(made.body, /https:\/\/example\.org\/run/);
});

test('an issue stays short and its log cannot leave the code block', () => {
  const made = issue('1.0.0', ['```', ...Array.from({ length: 90 }, (_, i) => `error ${i}`)], 'https://example.org');
  assert.equal(made.body.match(/```/g).length, 2);
  assert.match(made.body, /error 10/);
  assert.doesNotMatch(made.body, /error 60/);
  assert.match(made.body, /61 more/);
});

test('an issue without a known line sends the reader to the run', () => {
  assert.match(issue('1.0.0', [], 'https://example.org').body, /only the run/);
});
