// Looks at https://www.nexusmods.com/enshrouded/mods/608 before the workflow "Nexus Mods" sends a version with Nexus Mods' own action.
//   NEXUSMODS_API_KEY=... node tools/nexus-mods.mjs [folder: the English edition's zip, version.txt and notes.md]
// Finds the site's numbers for that action, and whether the version is there already. Without a folder it only checks the key.
// The calls: https://github.com/Nexus-Mods/upload-action, src/openapi.schema.ts.
import { randomUUID } from 'node:crypto';
import { appendFileSync, existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const game = 'enshrouded', number = '608';
const page = `https://www.nexusmods.com/${game}/mods/${number}`;

/** `send`: the inputs of the upload action, absent when there is nothing to send. */
export async function prepare({ folder, key, base = 'https://api.nexusmods.com/v3' }) {
  if (!key) throw new Error('the secret NEXUSMODS_API_KEY is not set');
  const release = folder && read(folder);

  async function get(what, path) {
    const response = await fetch(base + path, { redirect: 'error', headers: { apikey: key } });
    if (response.status === 401 || response.status === 403) {
      throw new Error(`Nexus Mods refused the key (${what}: ${response.status}): make a new one on Nexus Mods and put it in the secret NEXUSMODS_API_KEY`);
    }
    // On one line: a line of its own could be a command to GitHub Actions.
    if (!response.ok) throw new Error(`${what}: ${response.status} ${(await response.text()).replace(/\s+|\\n/g, ' ').slice(0, 300)}`);
    return (await response.json()).data;
  }

  const { mods } = await get('finding the mod', '/team-mods');
  const mod = mods.map(m => m.mod).find(m => m.game_scoped_id === number && m.game.domain_name === game);
  if (!mod) throw new Error(`the owner of the key is not an author of ${page}`);

  const files = (await get('finding the file', `/mods/${mod.id}/files`)).mod_files.filter(f => f.is_active);
  if (files.length !== 1) {
    throw new Error(`${page} should offer one file, and offers ${files.map(f => `${f.name} (${f.id})`).join(', ') || 'none'}`);
  }
  const [file] = files;
  const { versions } = await get('listing the versions', `/mod-files/${file.id}/versions`);
  const latest = versions.reduce((a, b) => Number(b.position) > Number(a.position) ? b : a);

  if (!release) return { text: `the key works: file ${file.id} of ${page} is at ${latest.version}` };
  if (versions.some(v => v.version === release.version)) return { text: `${release.version} is already on ${page}` };
  return {
    text: `${release.version} goes to ${page}, after ${latest.version}`,
    send: { mod_id: mod.id, file_id: file.id, ...release, display_name: latest.name, description: latest.description ?? '' },
  };
}

function read(folder) {
  const version = readFileSync(join(folder, 'version.txt'), 'utf8').trim();
  if (version.includes('-')) throw new Error(`${version} is a pre-release: only releases are sent`);
  const filename = join(folder, `kiln-chest-sorter-english-${version}.zip`);
  if (!existsSync(filename)) throw new Error(`${filename} is missing`);
  // The site has a list of plain lines: one for each point, without the breaks and marks of the Markdown.
  const changelog = readFileSync(join(folder, 'notes.md'), 'utf8').trim().replace(/\n +/g, ' ').replace(/^- /gm, '');
  return { version, filename, changelog };
}

/** For GITHUB_OUTPUT: every value between two marks nobody can guess, so that no text can add an output. */
export function outputs(values) {
  return Object.entries(values).map(([name, value]) => {
    const mark = randomUUID();
    return `${name}<<${mark}\n${value}\n${mark}\n`;
  }).join('');
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  try {
    const { text, send } = await prepare({ folder: process.argv[2], key: process.env.NEXUSMODS_API_KEY });
    console.log(text);
    if (send) appendFileSync(process.env.GITHUB_OUTPUT, outputs(send));
  } catch (e) {
    console.log(`::error::${e.message}${e.cause ? ` (${e.cause.message})` : ''}`);
    process.exitCode = 1;
  }
}
