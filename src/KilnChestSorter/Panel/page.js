// The page runs in the panel's sandboxed frame: no network, no storage, no dialogs. `kiln` is the panel's bridge and TEXTS
// the texts of every language (CategoryPanel.cs). Whatever comes from the server goes in as text, never as HTML.
const ENGLISH = "en-us";
const NONE = Symbol("no category");
const PAGE = 100;

let language = preferred(navigator.languages ?? [navigator.language]);
let state = null;       // what the server says: {ready, problem, canEdit, categories, backups}
let items = [];         // {id, name, english, label, search}
let names = {};         // item id -> name in the chosen language
let owners = new Map(); // item id -> the categories that hold it
let selected = NONE;
let limit = PAGE;
let busy = false;
let asking = null;      // the question in place of the category's buttons: "rename" or "delete"
let fileText = null;

const t = (key, ...values) => values.reduce((text, value, i) => text.split(`{${i}}`).join(value), (TEXTS[language] ?? TEXTS[ENGLISH])[key]);

function preferred(tags) {
  for (const tag of tags) {
    const wanted = String(tag).toLowerCase();
    if (wanted.startsWith("zh")) return /-(tw|hk|mo|hant)\b/.test(wanted) ? "zh-tw" : "zh-cn";
    const found = Object.keys(TEXTS).find((l) => l === wanted) ?? Object.keys(TEXTS).find((l) => l.split("-")[0] === wanted.split("-")[0]);
    if (found) return found;
  }
  return ENGLISH;
}

const LIGATURES = { "œ": "oe", "æ": "ae", "ß": "ss", "ł": "l", "ø": "o", "ı": "i" };
const fold = (text) => text.toLowerCase().normalize("NFD").replace(/\p{M}/gu, "").replace(/[œæßłøı]/g, (c) => LIGATURES[c]);

/** An element: `on...` properties are handlers, null children are left out. */
function el(tag, properties = {}, ...children) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(properties)) {
    if (value === undefined) continue;
    if (key.startsWith("on")) node.addEventListener(key.slice(2), value);
    else if (key in node) node[key] = value;
    else node.setAttribute(key, value);
  }
  node.append(...children.filter((c) => c !== null));
  return node;
}

// ---- the parts of the page that stay: what is typed in them survives every refresh ----
const search = el("input", { type: "search", id: "search", className: "grow", oninput: () => { limit = PAGE; showItems(); } });
const languages = el("select", { id: "language", onchange: () => speak(languages.value) });
const status = el("p", { className: "status", role: "status" });
const notices = el("div");
const categories = el("ul", { className: "categories" });
const newName = el("input", { type: "text", maxLength: 60, className: "grow", onkeydown: (e) => { if (e.key === "Enter") create(); } });
const newButton = el("button", { type: "button", onclick: () => create() });
const newRow = el("div", { className: "row" }, newName, newButton);
const editor = el("div");
const filter = el("input", { type: "search", id: "filter", oninput: () => { limit = PAGE; showItems(); } });
const list = el("ul", { className: "items" });
const count = el("p", { className: "muted" });
const more = el("button", { type: "button", onclick: () => { limit += PAGE; showItems(); } });
const extras = el("div", { className: "more" });
const columns = el("div", { className: "columns", hidden: true },
  el("div", {}, categories, newRow),
  el("div", {}, editor, filter, list, el("div", { className: "row" }, count, more)));
const body = el("main", {}, el("div", { className: "row top" }, search, languages), status, notices, columns, extras);
document.body.append(body);

const languageName = (code) => {
  try {
    return new Intl.DisplayNames([code], { type: "language" }).of(code);
  } catch {
    return code;
  }
};
languages.append(...Object.keys(TEXTS).map((l) => el("option", { value: l, textContent: languageName(l) })));
languages.hidden = languages.length < 2;   // the English edition

// ---- the server ----
async function speak(code) {
  language = code;
  names = {};
  index();
  show();
  if (code === ENGLISH) return;
  try {
    const answer = await kiln.query("names", { language: code });
    if (language !== code) return;   // another language was chosen meanwhile
    names = answer ?? {};
    index();
    show();
  } catch {
    // the English names stay
  }
}

async function refresh() {
  state = await kiln.query("state");
  if (state.ready && items.length === 0) items = (await kiln.query("items")).map(([id, name, english]) => ({ id, name, english }));
  accept(state);
}

function accept(answer) {
  state = answer;
  owners = new Map();
  for (const category of state.categories)
    for (const id of category.items) owners.set(id, [...(owners.get(id) ?? []), category.name]);
  if (selected !== NONE && !state.categories.some((c) => c.name === selected)) selected = NONE;
  index();
  show();
}

function index() {
  for (const item of items) {
    item.label = names[item.id] || item.english || item.name;
    item.search = fold(`${item.label}\n${item.english}\n${item.name}`);
  }
  const collator = new Intl.Collator(language);
  // items the game has no name for (test items, projectiles) come last
  items.sort((a, b) => (a.english === "") - (b.english === "") || collator.compare(a.label, b.label));
}

function say(text, bad = false) {
  status.textContent = text;
  status.classList.toggle("bad", bad);
}

function failure(error) {
  const text = String(error?.message ?? error);
  const code = text.match(/[a-z]+(_[a-z]+)*/g)?.find((word) => `error.${word}` in TEXTS[ENGLISH] && word !== "failed");
  return code ? t(`error.${code}`) : t("error.failed", text);
}

/** Runs a change. The answer is the new state; after a refusal the page shows what the server has now. */
async function change(action, args) {
  if (busy) return false;
  busy = true;
  body.setAttribute("aria-busy", "true");
  let refused = null;
  try {
    const answer = await kiln.call(action, args);
    if (action === "rename" && selected === args.from) selected = args.to.trim();
    if (action === "add") selected = args.name.trim();
    asking = null;
    fileText = null;
    accept(answer);
  } catch (error) {
    refused = failure(error);
    await refresh().catch(() => {});
  }
  busy = false;
  body.removeAttribute("aria-busy");
  say(refused ?? t("page.saved"), refused !== null);
  return refused === null;
}

async function create() {
  if (await change("add", { name: newName.value })) newName.value = "";
}

// ---- what is shown ----
function show() {
  document.documentElement.lang = language;
  languages.value = language;
  languages.setAttribute("aria-label", t("page.language"));
  search.placeholder = t("page.search");
  search.setAttribute("aria-label", t("page.search"));
  filter.placeholder = t("page.filter");
  filter.setAttribute("aria-label", t("page.filter"));
  newName.placeholder = t("page.new");
  newName.setAttribute("aria-label", t("page.new"));
  newButton.textContent = t("page.create");
  more.textContent = t("page.more");
  if (!state) return say(t("page.loading"));

  columns.hidden = !state.ready;
  search.disabled = !state.ready;
  newRow.hidden = !editable();
  showNotices();
  showCategories();
  showEditor();
  showItems();
  showExtras();
}

const editable = () => state.canEdit && !state.problem;

function showNotices() {
  const twice = items.filter((i) => owners.get(i.id)?.length > 1);
  notices.replaceChildren(...[
    state.ready ? null : el("p", { className: "notice", textContent: t("error.not_ready") }),
    state.problem ? el("p", { className: "notice", textContent: t("page.file_problem", state.problem) }) : null,
    state.canEdit ? null : el("p", { className: "muted", textContent: t("page.read_only") }),
    twice.length === 0 ? null : el("div", { className: "notice" }, t("page.duplicates"), el("ul", { className: "items" }, ...twice.map(itemRow))),
  ].filter((n) => n !== null));
}

function showCategories() {
  const button = (key, label, size) => el("li", {}, el("button", { type: "button", "aria-pressed": String(selected === key), onclick: () => choose(key) },
    el("span", { textContent: label }), el("span", { className: "muted", textContent: size })));
  const scroll = categories.scrollTop;
  const focused = [...categories.querySelectorAll("button")].indexOf(document.activeElement);
  categories.setAttribute("aria-label", t("page.categories"));
  categories.replaceChildren(
    button(NONE, t("page.none"), items.filter((i) => !owners.has(i.id)).length),
    ...state.categories.map((c) => button(c.name, c.name, c.items.length)));
  categories.scrollTop = scroll;
  if (focused >= 0) categories.querySelectorAll("button")[focused]?.focus();
}

function choose(key) {
  selected = key;
  asking = null;
  limit = PAGE;
  search.value = "";
  filter.value = "";
  say("");
  show();
}

let editorShown = "";
function showEditor() {
  const category = state.categories.find((c) => c.name === selected);
  const now = JSON.stringify([language, category?.name, category?.words, asking, asking === "delete" ? category?.items.length : 0, editable()]);
  if (now === editorShown) return;   // someone may be typing in it
  editorShown = now;
  editor.replaceChildren();
  if (!category) return editor.append(el("div", { className: "editor" }, el("h2", { textContent: t("page.none") })));

  const act = (key, run) => el("button", { type: "button", textContent: t(key), onclick: run });
  const ask = (what) => { asking = what; showEditor(); editor.querySelector("[data-first]")?.focus(); };
  const cancel = act("page.cancel", () => ask(null));
  const words = el("input", { type: "text", value: category.words.join(", "), readOnly: !editable(), className: "grow", id: "words" });
  let head = el("div", { className: "row" }, el("h2", { className: "grow", textContent: category.name }),
    editable() ? act("page.rename", () => ask("rename")) : null, editable() ? act("page.delete", () => ask("delete")) : null);
  if (asking === "rename") {
    const name = el("input", { type: "text", value: category.name, maxLength: 60, className: "grow", "aria-label": t("page.rename"), "data-first": "" });
    const save = () => change("rename", { from: category.name, to: name.value });
    name.addEventListener("keydown", (e) => { if (e.key === "Enter") save(); });
    head = el("div", { className: "row" }, name, act("page.save", save), cancel);
  } else if (asking === "delete") {
    const sure = act("page.delete", () => change("delete", { name: category.name }));
    sure.setAttribute("data-first", "");
    head = el("div", { className: "notice row" }, el("span", { className: "grow", textContent: t("page.delete_confirm", category.name, category.items.length) }), sure, cancel);
  }
  const saveWords = () => change("words", { name: category.name, words: words.value.split(/[,;、，]/).map((w) => w.trim()).filter((w) => w) });
  editor.append(el("div", { className: "editor" }, head,
    el("label", {}, el("span", { textContent: t("page.words") }), el("span", { className: "row" }, words, editable() ? act("page.save", saveWords) : null)),
    editable() ? el("small", { className: "muted", textContent: t("page.words_hint") }) : null));
}

function found() {
  const everywhere = search.value.trim() !== "";
  const query = fold(everywhere ? search.value : filter.value).split(/\s+/).filter((w) => w);
  const within = everywhere ? items : items.filter((i) => (selected === NONE ? !owners.has(i.id) : owners.get(i.id)?.includes(selected)));
  const matching = within.filter((i) => query.every((word) => i.search.includes(word)));
  if (query.length === 0) return matching;
  const first = (i) => i.search.startsWith(query[0]);
  return [...matching.filter(first), ...matching.filter((i) => !first(i))];
}

function showItems() {
  if (!state) return;
  const everywhere = search.value.trim() !== "";
  editor.hidden = everywhere;
  filter.hidden = everywhere;
  const matching = found();
  const shown = matching.slice(0, limit);
  const scroll = list.scrollTop;
  const focused = [...list.querySelectorAll("select")].indexOf(document.activeElement);
  list.replaceChildren(...(shown.length > 0 ? shown.map(itemRow) : [el("li", { className: "muted", textContent: t("page.empty") })]));
  list.scrollTop = scroll;
  if (focused >= 0) [...list.querySelectorAll("select")].at(Math.min(focused, shown.length - 1))?.focus();   // the row may have moved away
  count.textContent = t("page.shown", shown.length, matching.length);
  more.hidden = shown.length === matching.length;
}

function itemRow(item) {
  const holders = owners.get(item.id) ?? [];
  const label = el("span", {}, el("span", { textContent: item.label }), el("small", { textContent: item.name || String(item.id) }));
  if (!editable()) return el("li", {}, label, el("span", { className: "muted", textContent: holders.join(", ") || t("page.none") }));
  const options = [el("option", { value: "", textContent: t("page.none") }), ...state.categories.map((c, i) => el("option", { value: String(i), textContent: c.name }))];
  if (holders.length > 1) options.unshift(el("option", { value: "several", textContent: holders.join(", "), disabled: true }));
  const known = state.categories;
  const select = el("select", { "aria-label": t("page.category_of", item.label), onchange: () => {
    const args = { item: item.id };
    if (holders.length > 0) args.from = holders[0];
    if (select.value !== "") args.to = known[Number(select.value)].name;
    void change("move", args).then((done) => { if (!done) show(); });
  } }, ...options);
  select.value = holders.length > 1 ? "several" : holders.length === 1 ? String(known.findIndex((c) => c.name === holders[0])) : "";
  return el("li", {}, label, select);
}

let restoring = null;
function showExtras() {
  const act = (key, run, disabled = false) => el("button", { type: "button", textContent: t(key), onclick: run, disabled });
  const toggle = act(fileText === null ? "page.show_file" : "page.close", async () => {
    try {
      fileText = fileText === null ? await kiln.query("file") : null;
    } catch (error) {
      say(failure(error), true);
    }
    showExtras();
    extras.querySelector("textarea")?.select();
  });
  const chosen = el("select", { id: "backups", "aria-label": t("page.backups") }, ...state.backups.map((b) => el("option", { value: b, textContent: b })));
  const backups = state.backups.length === 0 ? el("span", { className: "muted", textContent: t("page.no_backups") })
    : el("span", { className: "row" }, chosen, state.canEdit ? act("page.restore", () => { restoring = chosen.value; showExtras(); }) : null);
  extras.replaceChildren(...[
    el("div", { className: "row" }, toggle, el("span", { textContent: t("page.backups") }), backups),
    restoring === null ? null : el("div", { className: "notice row" }, el("span", { className: "grow", textContent: t("page.restore_confirm", restoring) }),
      act("page.restore", () => { const name = restoring; restoring = null; void change("restore", { name }); }),
      act("page.cancel", () => { restoring = null; showExtras(); })),
    fileText === null ? null : el("label", {}, el("span", { className: "muted", textContent: t("page.file_hint") }), el("textarea", { readOnly: true, value: fileText })),
  ].filter((n) => n !== null));
}

// ---- start ----
let height = 0;
let resizing = 0;
new ResizeObserver(() => {   // the panel drops what comes faster than 20 messages a second, calls included
  if (resizing) return;
  resizing = setTimeout(() => {
    resizing = 0;
    const now = Math.ceil(body.getBoundingClientRect().height) + 24;
    if (now !== height) kiln.resize(height = now);
  }, 150);
}).observe(body);

async function start() {
  try {
    await refresh();
    say("");
  } catch (error) {
    say(failure(error), true);
  }
  if (!state?.ready) setTimeout(start, 3000);
}

show();
kiln.subscribe("changed", () => { if (!busy) void refresh().catch(() => {}); });
void start().then(() => speak(language));
