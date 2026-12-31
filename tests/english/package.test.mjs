// The English edition as it is built, for Nexus Mods, whose rules allow no mod that downloads something.
//   dotnet build src/KilnChestSorter -c Release -t:KilnPack -p:EnglishOnly=true
//   node --test tests/english/*.test.mjs
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { globSync } from 'node:fs';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

const built = edition => globSync(fileURLToPath(new URL(`../../src/KilnChestSorter/bin/${edition}Release/*.kiln`, import.meta.url)));
const read = (file, name) => execFileSync('unzip', ['-p', file, name], { maxBuffer: 64 << 20 });
const holds = (bytes, text) => bytes.includes(Buffer.from(text, 'latin1')) || bytes.includes(Buffer.from(text, 'utf16le'));

const [english] = built('english/');
const dll = () => read(english, 'KilnChestSorter.dll');

test('there is one package', () => assert.equal(built('english/').length, 1));

for (const text of ['assets.kiln.nexus', 'System.Net.Http', 'HttpClient', 'DownloadItemNames']) {
  test(`the mod holds no ${text}`, () => assert.ok(!holds(dll(), text)));
}

test('the mod has its English texts and no others', () => {
  const texts = [...dll().toString('latin1').matchAll(/texts\/([a-z-]+)\.json/g)].map(m => m[1]);
  assert.deepEqual([...new Set(texts)], ['en-us']);
});

// The launcher takes a mod's updates from where its manifest says. The release's kiln-release.json names the file with every
// language, so Kiln finds no update for this one rather than that one. Without a source it would look for the mod's id elsewhere.
test('it is never updated to the edition with every language', () => {
  const { id, updates } = JSON.parse(read(english, 'kiln.mod.json'));
  assert.equal(id, 'kiln-chest-sorter');
  assert.deepEqual(updates, { provider: 'github', repository: 'lokidata/kiln-chest-sorter', asset: 'kiln-chest-sorter-english-{version}.zip' });
});
