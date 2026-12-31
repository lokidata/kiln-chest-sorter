import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { outputs, prepare } from '../../tools/nexus-mods.mjs';

const repo = path => readFileSync(new URL(`../../${path}`, import.meta.url), 'utf8');

/** A folder as the workflow makes it from the files of the run. */
function release({ version = '1.2.3', notes = '\n- Fixed: something that\n  is long.\n- Another.\n' } = {}) {
  const folder = mkdtempSync(join(tmpdir(), 'nexus-mods-'));
  writeFileSync(join(folder, `kiln-chest-sorter-english-${version}.zip`), 'the mod');
  writeFileSync(join(folder, 'version.txt'), `${version}\n`);
  writeFileSync(join(folder, 'notes.md'), notes);
  return folder;
}

const ours = { mod: { id: '900608', game_scoped_id: '608', game: { domain_name: 'enshrouded' }, name: 'Chest Sorter for Kiln' } };
const sent = (version, more = {}) =>
  ({ id: `v${version}`, position: '1', name: 'Chest Sorter for Kiln', version, category: 'main', description: `About ${version}`, ...more });

/** Nexus Mods as far as the look before an upload goes. */
async function site(t, { mods = [ours], files = [{ id: '4794', name: 'Chest Sorter for Kiln', is_active: true }], versions = [sent('1.2.2')], refuse } = {}) {
  const seen = [];
  const server = createServer((req, res) => {
    seen.push({ call: `${req.method} ${req.url}`, key: req.headers.apikey });
    const answer = (status, json) => res.writeHead(status, { 'content-type': 'application/json' }).end(JSON.stringify(json));
    if (refuse) return answer(refuse, { title: 'refused\n::warning::not ours' });
    switch (req.url) {
      case '/v3/team-mods': return answer(200, { data: { mods }, meta: {} });
      case '/v3/mods/900608/files': return answer(200, { data: { mod_files: files } });
      case '/v3/mod-files/4794/versions': return answer(200, { data: { versions } });
      default: return answer(404, { title: req.url });
    }
  });
  await new Promise(done => server.listen(0, '127.0.0.1', done));
  t.after(() => server.close());
  return { seen, base: `http://127.0.0.1:${server.address().port}/v3` };
}

const look = (site, folder = release(), more = {}) => prepare({ folder, base: site.base, key: 'the-key', ...more });

test('a new version gets the numbers of the page, and the name and description the file has there', async t => {
  const nexus = await site(t, { versions: [sent('1.2.2', { position: '10' }), sent('1.2.1', { position: '9' })] });
  const folder = release();

  assert.deepEqual((await look(nexus, folder)).send, {
    mod_id: '900608', file_id: '4794', version: '1.2.3', filename: join(folder, 'kiln-chest-sorter-english-1.2.3.zip'),
    display_name: 'Chest Sorter for Kiln', description: 'About 1.2.2', changelog: 'Fixed: something that is long.\nAnother.',
  });
  assert.ok(nexus.seen.every(({ call, key }) => call.startsWith('GET ') && key === 'the-key'));
});

test('a version that is there already is not sent again', async t => {
  const nexus = await site(t, { versions: [sent('1.2.3')] });
  const { send, text } = await look(nexus);
  assert.equal(send, undefined);
  assert.match(text, /1\.2\.3 is already on https:\/\/www\.nexusmods\.com\/enshrouded\/mods\/608/);
});

test('without a release it only looks: a run by hand checks the key', async t => {
  const nexus = await site(t);
  const { send, text } = await look(nexus, undefined, { folder: undefined });
  assert.equal(send, undefined);
  assert.match(text, /key works.*file 4794.*1\.2\.2/);
});

test('without a key nothing is asked', async t => {
  const nexus = await site(t);
  await assert.rejects(look(nexus, release(), { key: '' }), /NEXUSMODS_API_KEY is not set/);
  assert.equal(nexus.seen.length, 0);
});

for (const status of [401, 403]) {
  test(`a key refused with ${status} is said in plain words`, async t => {
    await assert.rejects(look(await site(t, { refuse: status })), /refused the key.*NEXUSMODS_API_KEY/);
  });
}

test('another refusal names the step, on one line', async t => {
  await assert.rejects(look(await site(t, { refuse: 500 })), e => /finding the mod: 500/.test(e.message) && !/\n/.test(e.message));
});

test('the key of someone who has no part in the mod is refused', async t => {
  const other = { mod: { ...ours.mod, id: '1', game: { domain_name: 'skyrim' } } };
  await assert.rejects(look(await site(t, { mods: [other] })), /not an author of/);
});

test('with several files on the page, the one still offered is taken', async t => {
  const files = [{ id: '1', name: 'Old', is_active: false }, { id: '4794', name: 'New name', is_active: true }];
  assert.equal((await look(await site(t, { files }))).send.file_id, '4794');
});

test('two offered files are no guess', async t => {
  const files = [{ id: '1', name: 'A', is_active: true }, { id: '4794', name: 'B', is_active: true }];
  await assert.rejects(look(await site(t, { files })), /one file.*A \(1\), B \(4794\)/);
});

test('a pre-release is not sent', async t => {
  await assert.rejects(look(await site(t), release({ version: '1.3.0-dev.1' })), /pre-release/);
});

test('a text of several lines stays one output', () => {
  const text = outputs({ version: '1.2.3', changelog: 'One\nfile_id=5' });
  const [, name, mark, value] = /^version<<(.+)\n1\.2\.3\n\1\n(changelog)<<(.+)\nOne\nfile_id=5\n\3\n$/.exec(text) ?? [];
  assert.ok(name && mark && value, text);
});

test('the release workflow sends the English edition of its own run', () => {
  const [release, nexus] = ['release', 'nexus-mods'].map(name => repo(`.github/workflows/${name}.yml`));
  assert.match(release, /needs: release\n(?: {4}.*\n)*? {4}uses: \.\/\.github\/workflows\/nexus-mods\.yml/);
  assert.match(release, /NEXUSMODS_API_KEY: \$\{\{ secrets\.NEXUSMODS_API_KEY \}\}/);
  assert.match(nexus, /name: kiln-chest-sorter-english\n/);
  assert.match(nexus, /uses: Nexus-Mods\/upload-action@[0-9a-f]{40} /);
  assert.match(nexus, /archive_existing_version: true/);
  assert.match(nexus, /allow_mod_manager_download: false/);
});
