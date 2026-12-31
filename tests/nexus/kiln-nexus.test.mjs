import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { publish } from '../../tools/kiln-nexus.mjs';

const repo = path => readFileSync(new URL(`../../${path}`, import.meta.url), 'utf8');
const bytes = Buffer.from('the mod');
const sha256 = createHash('sha256').update(bytes).digest('hex');

/** A folder as the workflow makes it from a GitHub release. */
function release({ version = '1.2.3', sums = sha256 } = {}) {
  const folder = mkdtempSync(join(tmpdir(), 'kiln-nexus-'));
  writeFileSync(join(folder, `kiln-chest-sorter-${version}.kiln`), bytes);
  writeFileSync(join(folder, 'SHA256SUMS'), `${sums}  kiln-chest-sorter-${version}.kiln\n${'0'.repeat(64)}  kiln-chest-sorter-${version}.zip\n`);
  writeFileSync(join(folder, 'kiln-release.json'), JSON.stringify({ format: 1, mods: [{ id: 'kiln-chest-sorter', version, side: 'both' }] }));
  writeFileSync(join(folder, 'notes.md'), '\n- Fixed: something.\n');
  return folder;
}

/** kiln.nexus as far as a new version goes. `states`: what the site says of it, one per look; the last one stays. */
async function site(t, { known = [], states = ['published'], reason, refuse } = {}) {
  const seen = [];
  const server = createServer(async (req, res) => {
    const chunks = [];
    for await (const chunk of req) chunks.push(chunk);
    const body = Buffer.concat(chunks);
    const call = `${req.method} ${req.url}`;
    seen.push({ call, token: req.headers.authorization, kind: req.headers['x-kind'], body });
    const answer = (status, json) => res.writeHead(status, { 'content-type': 'application/json' }).end(JSON.stringify(json));
    const refused = refuse?.(call, seen);
    if (refused) return answer(refused, { error: 'refused\n::warning::not ours' });
    switch (call) {
      case 'GET /api/v1/projects/chest-sort': return answer(200, { id: 'prj_1', slug: 'chest-sort' });
      case 'GET /api/v1/projects/prj_1/versions?limit=50': return answer(200, { versions: known });
      case 'POST /api/v1/projects/prj_1/versions':
        return answer(201, { version: { id: 'mv_1' }, uploads: [{ url: `${origin}/bucket/file?signature=secret`, headers: { 'x-kind': 'mod' } }] });
      case 'PUT /bucket/file?signature=secret': return answer(200, {});
      case 'POST /api/v1/mod-versions/mv_1/finish': return answer(200, {});
      case 'GET /api/v1/mod-versions/mv_1':
        return answer(200, { id: 'mv_1', version: '1.2.3', state: states.length > 1 ? states.shift() : states[0], stateReason: reason });
      default: return answer(404, { error: call });
    }
  });
  await new Promise(done => server.listen(0, '127.0.0.1', done));
  t.after(() => server.close());
  const origin = `http://127.0.0.1:${server.address().port}`;
  return { seen, calls: () => seen.map(s => s.call), base: `${origin}/api/v1` };
}

const send = (site, folder = release(), more = {}) => publish({ folder, base: site.base, token: 'the-token', pause: 1, limit: 2000, ...more });

test('a release is made a version, uploaded, finished and followed until it is published', async t => {
  const nexus = await site(t, { states: ['checking', 'checking', 'published'] });

  assert.match((await send(nexus)).text, /1\.2\.3 is published.*https:\/\/kiln\.nexus\/mods\/chest-sort/);

  assert.deepEqual(nexus.calls().slice(2, 5),
    ['POST /api/v1/projects/prj_1/versions', 'PUT /bucket/file?signature=secret', 'POST /api/v1/mod-versions/mv_1/finish']);
  assert.deepEqual(JSON.parse(nexus.seen[2].body), {
    files: [{ name: 'kiln-chest-sorter-1.2.3.kiln', size: bytes.length, role: 'primary', sha256 }],
    version: '1.2.3', channel: 'release', changelog: '- Fixed: something.', publish: 'auto', side: 'both',
  });
  assert.deepEqual(nexus.seen[3].body, bytes);
  assert.equal(nexus.seen[3].kind, 'mod');
});

test('the token goes to the site, and not with the file', async t => {
  const nexus = await site(t);
  await send(nexus);
  assert.ok(nexus.calls().some(call => call.startsWith('PUT')));
  for (const { call, token } of nexus.seen) assert.equal(token, call.startsWith('PUT') ? undefined : 'Bearer the-token', call);
});

test('a version that is published already is not sent again', async t => {
  const nexus = await site(t, { known: [{ version: '1.2.3', state: 'published' }] });
  assert.match((await send(nexus)).text, /already/);
  assert.equal(nexus.calls().length, 2);
});

test('a version left there by an earlier run is not sent again, and the run says so', async t => {
  const nexus = await site(t, { known: [{ version: '1.2.3', state: 'held' }] });
  await assert.rejects(send(nexus), /1\.2\.3 is already on the site, as "held"/);
  assert.equal(nexus.calls().length, 2);
});

test('another version on the site does not matter', async t => {
  const nexus = await site(t, { known: [{ version: '1.2.2', state: 'withdrawn' }] });
  assert.match((await send(nexus)).text, /is published/);
});

for (const status of [401, 403]) {
  test(`a token refused with ${status} is said in plain words`, async t => {
    const nexus = await site(t, { refuse: call => call.startsWith('POST') && status });
    await assert.rejects(send(nexus), /refused the token.*expired.*KILN_NEXUS_TOKEN/);
  });
}

test('without a token nothing is asked', async t => {
  const nexus = await site(t);
  await assert.rejects(send(nexus, release(), { token: '' }), /KILN_NEXUS_TOKEN is not set/);
  assert.equal(nexus.calls().length, 0);
});

test('another refusal names the step, on one line, without the signed address', async t => {
  const nexus = await site(t, { refuse: call => call.startsWith('PUT') && 500 });
  await assert.rejects(send(nexus), e => /uploading the file: 500/.test(e.message) && !/\n|signature/.test(e.message));
});

for (const state of ['rejected', 'held', 'quarantined']) {
  test(`a version that ends ${state} fails the run, with the site's reason`, async t => {
    const nexus = await site(t, { states: ['checking', state], reason: 'inventory' });
    await assert.rejects(send(nexus), new RegExp(`1\\.2\\.3 is "${state}" \\(inventory\\)`));
  });
}

test('checks that take long are a warning: the site publishes by itself after them', async t => {
  const nexus = await site(t, { states: ['checking'] });
  const { text, warning } = await send(nexus, release(), { limit: 30 });
  assert.ok(warning);
  assert.match(text, /"checking".*by itself/);
});

test('a look that fails is no end: the version was sent', async t => {
  const nexus = await site(t, { refuse: (call, seen) => call.startsWith('GET /api/v1/mod-versions') && seen.length < 8 && 502 });
  assert.match((await send(nexus)).text, /is published/);
});

test('a file that is not the one of the release is not sent', async t => {
  const nexus = await site(t);
  await assert.rejects(send(nexus, release({ sums: 'f'.repeat(64) })), /SHA256SUMS/);
  assert.equal(nexus.calls().length, 0);
});

test('a pre-release is not sent', async t => {
  const nexus = await site(t);
  await assert.rejects(send(nexus, release({ version: '1.3.0-dev.1' })), /pre-release/);
  assert.equal(nexus.calls().length, 0);
});

test('the release workflow sends what it released, and a run by hand does the same', () => {
  const [release, nexus] = ['release', 'kiln-nexus'].map(name => repo(`.github/workflows/${name}.yml`));
  assert.match(release, /needs: release\n(?: {4}.*\n)*? {4}uses: \.\/\.github\/workflows\/kiln-nexus\.yml/);
  assert.match(release, /KILN_NEXUS_TOKEN: \$\{\{ secrets\.KILN_NEXUS_TOKEN \}\}/);
  for (const start of ['workflow_dispatch:', 'workflow_call:']) assert.ok(nexus.includes(start), start);
  assert.match(nexus, /node tools\/kiln-nexus\.mjs/);
});
