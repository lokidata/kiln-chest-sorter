// Sends a release to https://kiln.nexus/mods/chest-sort, for the workflow "kiln.nexus".
//   KILN_NEXUS_TOKEN=... node tools/kiln-nexus.mjs <folder: the release's files, and its notes as notes.md>
// The calls are those of launcher/scripts/site-e2e.mjs in Kiln 1.0.3-beta.1: the site has no page about them.
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { setTimeout as sleep } from 'node:timers/promises';
import { fileURLToPath } from 'node:url';

const slug = 'chest-sort';
const page = `https://kiln.nexus/mods/${slug}`;

/** Sends the release and waits for the site's checks. `warning`: they were still running after `limit` ms. */
export async function publish({ folder, token, base = 'https://kiln.nexus/api/v1', pause = 15_000, limit = 30 * 60_000 }) {
  if (!token) throw new Error('the secret KILN_NEXUS_TOKEN is not set');
  const { version, side, file } = read(folder);

  async function api(what, method, path, body) {
    const response = await fetch(base + path, {
      method,
      redirect: 'error',
      headers: { authorization: `Bearer ${token}`, ...(body && { 'content-type': 'application/json' }) },
      body: body && JSON.stringify(body),
    });
    if (response.status === 401 || response.status === 403) {
      throw new Error(`kiln.nexus refused the token (${what}: ${response.status}). It may have expired, been revoked or lack a right: `
        + 'make a new one on kiln.nexus and put it in the secret KILN_NEXUS_TOKEN');
    }
    await check(response, what);
    return response.json();
  }

  const project = await api('finding the project', 'GET', `/projects/${slug}`);
  const { versions } = await api('listing the versions', 'GET', `/projects/${project.id}/versions?limit=50`);
  const known = versions.find(v => v.version === version);
  if (known?.state === 'published') return { text: `${version} is already on ${page}` };
  if (known) throw new Error(`${version} is already on the site, as "${known.state}": see the project's page Versions on kiln.nexus`);

  const made = await api('making the version', 'POST', `/projects/${project.id}/versions`, {
    files: [{ name: file.name, size: file.bytes.length, role: 'primary', sha256: file.sha256 }],
    version, channel: 'release', changelog: readFileSync(join(folder, 'notes.md'), 'utf8').trim(), publish: 'auto', side,
  });
  const { id } = made.version;
  // The address is signed: it needs no token, and is no text for a public log.
  for (const { url, headers } of made.uploads) {
    await check(await fetch(url, { method: 'PUT', redirect: 'error', headers, body: file.bytes }), 'uploading the file');
  }
  await api('finishing the version', 'POST', `/mod-versions/${id}/finish`, {});

  let state = 'sent';
  for (const end = Date.now() + limit; Date.now() < end; await sleep(pause)) {
    const seen = await api('looking at the version', 'GET', `/mod-versions/${id}`).catch(e => console.log(e.message));
    if (!seen) continue;
    state = seen.state;
    if (state === 'published') return { text: `${version} is published on ${page}` };
    if (['rejected', 'held', 'quarantined'].includes(state)) {
      throw new Error(`${version} is "${state}" (${seen.stateReason ?? 'no reason given'}): see the project's page Versions on kiln.nexus`);
    }
  }
  return { warning: true, text: `${version} is still "${state}" on kiln.nexus, which publishes it by itself after its checks: ${page}` };
}

/** The release's version and file, the file as SHA256SUMS has it. */
function read(folder) {
  const { version, side } = JSON.parse(readFileSync(join(folder, 'kiln-release.json'), 'utf8')).mods[0];
  if (version.includes('-')) throw new Error(`${version} is a pre-release: only releases are sent`);
  const name = `kiln-chest-sorter-${version}.kiln`;
  const bytes = readFileSync(join(folder, name));
  const sha256 = createHash('sha256').update(bytes).digest('hex');
  if (!readFileSync(join(folder, 'SHA256SUMS'), 'utf8').split('\n').includes(`${sha256}  ${name}`)) {
    throw new Error(`${name} is not the file of the release: SHA256SUMS has another`);
  }
  return { version, side, file: { name, bytes, sha256 } };
}

async function check(response, what) {
  if (response.ok) return;
  // On one line: a line of its own could be a command to GitHub Actions.
  throw new Error(`${what}: ${response.status} ${(await response.text()).replace(/\s+|\\n/g, ' ').slice(0, 300)}`);
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  try {
    const { text, warning } = await publish({ folder: process.argv[2], token: process.env.KILN_NEXUS_TOKEN });
    console.log(`${warning ? '::warning::' : ''}${text}`);
  } catch (e) {
    console.log(`::error::${e.message}${e.cause ? ` (${e.cause.message})` : ''}`);
    process.exitCode = 1;
  }
}
