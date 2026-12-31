// The page in a real browser, in the panel's sandbox and content policy, with a stand-in for the panel's bridge and server.
import { after, before, test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import { createRequire } from "node:module";

const { chromium } = createRequire(import.meta.url)("playwright");
const root = new URL("../../src/KilnChestSorter/", import.meta.url);
const read = (path) => readFileSync(new URL(path, root), "utf8");
const texts = Object.fromEntries(readdirSync(new URL("Texts/", root)).map((f) => [f.slice(0, -5), JSON.parse(read(`Texts/${f}`))]));

// Runs in the page before its script: a server with four items, in the shape of CategoryPanel.cs.
function server({ canEdit, problem, unready, twice, many }) {
  const items = [[1, "Wood_Logs", "Wood Logs"], [2, "Iron_Bar", "Iron Bar"], [3, "Tool_Pickaxe", "Pickaxe"], [4, "VC_<b>Test</b>", ""]];
  for (let i = 0; i < (many ?? 0); i++) items.push([100 + i, `Food_${i}`, `Food ${i}`]);
  let cats = [{ name: "Bois", words: ["planches"], items: twice ? [1, 2] : [1] }, { name: "Minerais", words: [], items: [2] }, { name: "<i>Vide</i>", words: [], items: [] }];
  let backups = [];
  let polls = 0;
  const state = () => structuredClone({ ready: !(unready && polls++ < 1), problem: problem ?? null, canEdit, categories: cats, backups });
  const topics = {};
  window.calls = [];
  window.fail = null;
  window.elsewhere = (id, name) => { cats.forEach((c) => { c.items = c.items.filter((i) => i !== id); }); cats.find((c) => c.name === name).items.push(id); };
  window.publish = () => topics.changed();
  window.kiln = {
    subscribe: (topic, fn) => { topics[topic] = fn; },
    resize: () => {},
    query: async (name, params) => name === "state" ? state() : name === "items" ? items : name === "file" ? "{\"categories\": {}}"
      : params.language === "fr-fr" ? { 1: "Bûches", 3: "Pioche en pierre" } : {},
    call: async (action, args) => {
      window.calls.push([action, args]);
      if (window.fail) throw new Error(window.fail);
      if (action === "move") {
        const holders = cats.filter((c) => c.items.includes(args.item)).map((c) => c.name);
        if (args.from ? !holders.includes(args.from) : holders.length) throw new Error("changed");
        cats.forEach((c) => { c.items = c.items.filter((i) => i !== args.item); });
        if (args.to) cats.find((c) => c.name === args.to).items.push(args.item);
      }
      if (action === "add") cats.push({ name: args.name.trim(), words: [], items: [] });
      if (action === "rename") cats.find((c) => c.name === args.from).name = args.to;
      if (action === "delete") cats = cats.filter((c) => c.name !== args.name);
      if (action === "words") cats.find((c) => c.name === args.name).words = args.words;
      backups = ["categories-20261226-150000.json"];
      return state();
    },
  };
}

let browser;
before(async () => { browser = await chromium.launch(); });
after(() => browser.close());

async function open({ only, ...options } = {}, locale = "fr-FR", viewport = { width: 1000, height: 900 }) {
  const context = await browser.newContext({ locale, viewport });
  const page = await context.newPage();
  page.setDefaultTimeout(4000);
  page.problems = [];
  page.on("pageerror", (e) => page.problems.push(String(e)));
  page.on("console", (m) => { if (m.type() === "error") page.problems.push(m.text()); });
  const html = `<!doctype html><html><head><meta charset="utf-8"><style nonce="n">:root{color-scheme:dark light;font:14px/1.45 system-ui,sans-serif}body{margin:0;padding:12px;background:#15181c;color:#e6edf3}${read("Panel/page.css")}</style>
<script nonce="n">(${server})(${JSON.stringify({ canEdit: true, ...options })})</script>
<script type="module" nonce="n">const TEXTS = ${JSON.stringify(only ? { [only]: texts[only] } : texts)};\n${read("Panel/page.js")}</script></head><body></body></html>`;
  await page.route("**/*", (route) => route.request().url() === "http://panel.test/" ? route.fulfill({
    contentType: "text/html",
    headers: { "content-security-policy": "sandbox allow-scripts; default-src 'none'; script-src 'nonce-n'; style-src 'nonce-n'; img-src data: blob:; connect-src 'none'; form-action 'none'; base-uri 'none'" },
    body: html,
  }) : route.abort());
  await page.goto("http://panel.test/");
  return page;
}

const row = (page, text) => page.locator(".columns .items li", { hasText: text });
const category = (page, name) => page.locator(".categories button", { hasText: name });
const calls = (page) => page.evaluate(() => window.calls);
function check(name, options, run, ...rest) {
  test(name, async () => {
    const page = await open(options, ...rest);
    try {
      await run(page);
      assert.deepEqual(page.problems, []);
    } finally {
      await page.context().close();
    }
  });
}

check("a search finds an item in any category and shows its category", {}, async (page) => {
  await page.fill("#search", "buche");
  await row(page, "Bûches").waitFor();
  assert.equal(await page.locator(".columns .items li").count(), 1);
  assert.equal(await row(page, "Bûches").locator("select option:checked").textContent(), "Bois");
  for (const other of ["wood logs", "WOOD_LOGS", "logs bûch"]) {
    await page.fill("#search", other);
    assert.equal(await page.locator(".columns .items li").count(), 1, other);
  }
});

check("an item changes category with one choice", {}, async (page) => {
  await page.fill("#search", "bûches");
  await row(page, "Bûches").locator("select").selectOption({ label: "Minerais" });
  await page.getByText("Enregistré.").waitFor();
  assert.deepEqual(await calls(page), [["move", { item: 1, from: "Bois", to: "Minerais" }]]);
  assert.equal(await row(page, "Bûches").locator("select option:checked").textContent(), "Minerais");
  await row(page, "Bûches").locator("select").selectOption({ label: "Sans catégorie" });
  await page.waitForFunction(() => window.calls.length === 2);
  assert.deepEqual((await calls(page))[1], ["move", { item: 1, from: "Minerais" }]);
});

check("items without a category are listed first, the nameless ones last", {}, async (page) => {
  await row(page, "Pioche en pierre").waitFor();
  const rows = await page.locator(".columns .items li > span > span").allTextContents();
  assert.deepEqual(rows, ["Pioche en pierre", "VC_<b>Test</b>"]);
  assert.equal(await page.locator("b, i").count(), 0);
});

check("a move refused by the server is explained and the page is brought up to date", {}, async (page) => {
  await page.fill("#search", "bûches");
  await row(page, "Bûches").waitFor();
  await page.evaluate(() => window.elsewhere(1, "Minerais"));
  await row(page, "Bûches").locator("select").selectOption({ label: "<i>Vide</i>" });
  await page.getByText("Cet objet a été déplacé entre-temps").waitFor();
  assert.equal(await row(page, "Bûches").locator("select option:checked").textContent(), "Minerais");
});

check("categories are created, renamed and deleted after a question", {}, async (page) => {
  await page.getByLabel("Nouvelle catégorie").fill("Plats");
  await page.getByRole("button", { name: "Créer" }).click();
  await page.getByRole("heading", { name: "Plats" }).waitFor();
  await page.getByRole("button", { name: "Renommer" }).click();
  await page.locator(".editor input[type=text]").first().fill("Repas");
  await page.keyboard.press("Enter");
  await page.getByRole("heading", { name: "Repas" }).waitFor();
  await page.getByRole("button", { name: "Supprimer" }).click();
  await page.getByText("Supprimer la catégorie « Repas » ? Ses 0 objets").waitFor();
  assert.equal((await calls(page)).length, 2);
  await page.getByRole("button", { name: "Supprimer" }).click();
  await page.getByRole("heading", { name: "Sans catégorie" }).waitFor();
  assert.deepEqual((await calls(page)).map((c) => c[0]), ["add", "rename", "delete"]);
});

check("words are split at commas of any script", {}, async (page) => {
  await category(page, "Bois").click();
  await page.fill("#words", "planches, bûches、 木材，");
  await page.locator(".editor label").getByRole("button", { name: "Enregistrer" }).click();
  await page.getByText("Enregistré.").waitFor();
  assert.deepEqual(await calls(page), [["words", { name: "Bois", words: ["planches", "bûches", "木材"] }]]);
});

check("what is typed survives a change made by someone else", {}, async (page) => {
  await category(page, "Bois").click();
  await page.fill("#words", "en cours");
  await page.evaluate(() => { window.elsewhere(3, "Minerais"); window.publish(); });
  await category(page, "Minerais").getByText("2").waitFor();
  assert.equal(await page.inputValue("#words"), "en cours");
});

check("an error of the server is translated", {}, async (page) => {
  await page.evaluate(() => { window.fail = "name_taken"; });
  await page.getByLabel("Nouvelle catégorie").fill("Bois");
  await page.getByRole("button", { name: "Créer" }).click();
  await page.getByText("Une autre catégorie porte déjà ce nom.").waitFor();
  assert.equal(await page.getByLabel("Nouvelle catégorie").inputValue(), "Bois");
});

check("a reader sees everything and can change nothing", { canEdit: false }, async (page) => {
  await page.getByText("Lecture seule").waitFor();
  await page.fill("#search", "bûches");
  assert.match(await row(page, "Bûches").textContent(), /Bois/);
  await page.fill("#search", "");
  await category(page, "Bois").click();
  assert.equal(await page.locator(".columns select").count(), 0);
  for (const name of ["Créer", "Renommer", "Supprimer", "Enregistrer", "Restaurer"])
    assert.equal(await page.getByRole("button", { name }).count(), 0, name);
});

check("a broken file is explained and only a restore is offered", { problem: "line 3" }, async (page) => {
  await page.getByText("Le fichier des catégories contient une erreur : line 3").waitFor();
  assert.equal(await page.locator(".columns select").count(), 0);
});

check("an item in two categories asks for one", { twice: true }, async (page) => {
  const twice = page.locator(".notice .items li");
  await twice.waitFor();
  assert.equal(await twice.locator("select option:checked").textContent(), "Bois, Minerais");
  await twice.locator("select").selectOption({ label: "Minerais" });
  await twice.waitFor({ state: "detached" });
  assert.deepEqual(await calls(page), [["move", { item: 2, from: "Bois", to: "Minerais" }]]);
});

check("the page waits for the items of the server", { unready: true }, async (page) => {
  await page.getByText("Le serveur n'a pas encore chargé ses objets").waitFor();
  assert.equal(await page.locator(".columns").isVisible(), false);
  await row(page, "Pioche en pierre").waitFor({ timeout: 10000 });
});

check("a copy is restored after a question, and the file can be read", {}, async (page) => {
  await page.getByText("Aucune copie").waitFor();
  await page.fill("#search", "bûches");
  await row(page, "Bûches").locator("select").selectOption({ label: "Minerais" });
  await page.getByRole("button", { name: "Restaurer" }).click();
  await page.getByText("Remplacer les catégories actuelles par la copie categories-20261226-150000.json").waitFor();
  await page.locator(".more .notice").getByRole("button", { name: "Restaurer" }).click();
  await page.waitForFunction(() => window.calls.length === 2);
  assert.deepEqual((await calls(page))[1], ["restore", { name: "categories-20261226-150000.json" }]);
  await page.getByRole("button", { name: "Voir le fichier" }).click();
  assert.equal(await page.locator("textarea").inputValue(), "{\"categories\": {}}");
});

check("a long list is shown in parts", { many: 250 }, async (page) => {
  await page.getByText("100 objets affichés sur 252").waitFor();
  await page.getByRole("button", { name: "Afficher plus" }).click();
  await page.getByText("200 objets affichés sur 252").waitFor();
});

check("the language can be changed", {}, async (page) => {
  await page.locator("#language").selectOption("de-de");
  await page.getByPlaceholder("Gegenstand in allen Kategorien suchen").waitFor();
  await row(page, "Pickaxe").waitFor();
  assert.equal(await page.locator("html").getAttribute("lang"), "de-de");
});

for (const [locale, title] of [["en-GB", "Search for an item"], ["zh-HK", "在所有分類中搜尋物品"], ["pt-PT", "Buscar um item"], ["sv-SE", "Search for an item"]])
  check(`a browser in ${locale} starts in the nearest language`, {}, (page) => page.getByPlaceholder(title).waitFor(), locale);

check("a phone has no sideways scrolling", {}, async (page) => {
  await row(page, "Pioche").waitFor();
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
}, "fr-FR", { width: 360, height: 740 });

test("the English edition has no choice of a language", async () => {
  const page = await open({ only: "en-us" });
  await page.waitForSelector(".columns:not([hidden])");
  assert.equal(await page.locator("#language").isVisible(), false);
  assert.equal(await page.locator("html").getAttribute("lang"), "en-us");
  assert.deepEqual(page.problems, []);
});
