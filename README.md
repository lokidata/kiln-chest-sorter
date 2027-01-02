# Kiln Chest Sorter

[![CI](https://github.com/lokidata/kiln-chest-sorter/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/lokidata/kiln-chest-sorter/actions/workflows/ci.yml) [![Release](https://img.shields.io/github/v/release/lokidata/kiln-chest-sorter)](https://github.com/lokidata/kiln-chest-sorter/releases/latest)

A server-side [Kiln](https://frostdev.io/kiln) mod for Enshrouded: name a chest `Ores, Wood` and quick stacks put your ores
and wood into it, even when it holds none yet. Players need nothing installed: who has Kiln sees the messages as popups, everyone else in the chat.

- **R on a named chest** puts in every item of its categories.
- **A Quick Stack Station** serves the named chests in reach first, then stacks the rest as the game does.
- Case, accents and a final "s" do not matter in chest names. Worn and held items and the action bar never move.

> Kiln is still in development, and so is this mod. Versions stay below 1.0 until Kiln has a stable one, and a Kiln update can
> need an update of the mod.

## Installing

Download `kiln-chest-sorter-<version>.kiln` from the [releases](https://github.com/lokidata/kiln-chest-sorter/releases). It
needs Kiln 0.2.0-dev.33.36 or later, the version it is tested with.

- **On a server:** put the file in `kiln/mods/` and restart. Coming from ShroudLink, remove its `chestsort.dll` first: the mod
  stays inactive while it is loaded. Its categories are taken over, its locked slots are not.
- **Playing alone or hosting:** add the file to your profile in the Kiln launcher. Your game is the server.
- **Joining a server that has it:** nothing to do. Add the same file to your profile to lock bag slots and to place the popups.

The categories the mod starts with have English names (`Wood`, `Ores`, ...); rename them to what you call your chests.

## Files

| File on the server | What |
|---|---|
| `kiln/data/kiln-chest-sorter/categories.json` | The categories, in the format of ShroudLink's chestsort. Changes apply within seconds. The first start copies `chestsort_categories.json` when the server has one. |
| `kiln/data/kiln-chest-sorter/backups/` | The last 20 copies of the categories, made before changes from Kilnwarden or in game. |
| `kiln/config/kiln-chest-sorter.json` | `language`: the language of the messages to players, one of the game's 15 (`English`, `French`, ...). `downloadItemNames`: `false` keeps the server from downloading the translated item names from `assets.kiln.nexus`; items then have their English names. `messages`: `Popup` (as Kiln's own popups), `Chat` or `Both`. `fullChests`: `false` stops the message about items that found no room in the chests of their category. |

## Editing the categories in Kilnwarden

With [Kilnwarden](https://github.com/frostdev-ops/kilnwarden) 0.3.4 or later on the server, its panel gets a page for the
categories: search any item to see and change its category, list the items without one, create, rename and delete
categories, and restore a copy. Admins edit, everyone else who can open the panel reads. Changes are saved at once and
apply without a restart. The mod works the same without Kilnwarden.

## Editing the categories in game

**Kiln menu > Server** gets a page that finds an item and changes its category, and creates, renames and deletes categories.
Players need Kiln in their game, not this mod. Administrators see it: in Kiln, that is every user group that may kick or
ban. To let another player in, give them the right `kiln-chest-sorter.edit` in Kiln's permissions
(`kiln/config/permissions.json`). Changes apply at once, in the player's language.

Playing alone offline, open Kiln's menu with its key (Insert) while you play, not from the pause menu: the pause menu stops
the world, so the page would stay empty. Its title says so there.

Every player can open this page to find the category of an item and what a category holds; only the players above can change
something. To keep somebody out, take the right `kiln-chest-sorter.view` from them.

## Finding items and chests

With the mod in your own game, F10 opens a window with every item and every category of the server. "Show" makes the chests
around you glow for 15 seconds, with their name and distance: the ones that hold the item or, when none does, the ones named after its category.
The tab "Chest names" helps to name chests: type a name to see its categories and the words that say nothing. Below are the
named chests around you, first those whose name fits no category.

Only chests in a base are shown, not the ones of the world, and only those the game has loaded around you.

Change the key in Kiln's keys page. The time, the glow, the labels and their size, the colour and the distance are in the
mod's settings in Kiln's menu, or in `kiln/config/kiln-chest-sorter-find-client.json` in your game's folder.

## Locking bag slots

For players with Kiln and this mod in their game: point at a slot of your bag and press **L**, in your inventory or with a
chest open. A gold frame shows that the slot is locked: neither R nor a Quick Stack Station nor Sort Inventory moves what is in
it. L again unlocks it. The lock belongs to the slot, not to the item, and you can still move the item by hand. Change the key
on the page **Keys** of Kiln's menu.

The server keeps the locks for each character. Kiln protects at most 256 slots and items at a time for all players and mods; a
lock beyond that is refused with a message. The action bar cannot be locked.

## Popups at a place of your own

Optional, for players with Kiln: install the same mod in your game too, and Kiln's settings have a corner, a distance from
its edges and a size for the popups, and how long they stay (`seconds`, 6 by default, at every place). A change shows a
sample. The file is `kiln-chest-sorter-popup.json`.

## Building

Needs the .NET 10 SDK. The Kiln MDK 0.2.0-dev.33.36 comes from Kiln's public feed, named in `nuget.config`.

    dotnet build -c Release -t:KilnPack src/KilnChestSorter   # the .kiln, in bin/Release
    dotnet test tests/KilnChestSorter.Tests      # no game needed
    node --test tests/compat/*.test.mjs          # the check against new Kiln versions
    python3 -m unittest discover -s tests/night  # the night check on a test server
    cd tests/page && npm ci && npx playwright install chromium && npm test   # the Kilnwarden page
    kiln test kiln-chest-sorter                  # on a test server only: it spawns and destroys chests

`lib/Kilnwarden.Api.dll` is Kilnwarden's extension API, built from its v0.3.6 source. It is only compiled against and never
part of the mod's package.

The workflow **Kiln compatibility** builds and tests the mod with the newest Kiln every day. It opens an issue when something
breaks or is deprecated, and releases nothing: a new Kiln version alone is no reason for a new version of the mod.

GitHub cannot run the game, so `tools/night_check.py` does the rest on a test server, every night from cron. When a new Kiln is out
on the server's channel (`KILN_CHANNEL` in its `.env`) and nobody plays, it copies the server, installs that Kiln and the released mod, and runs the mod's tests in the game. When all
pass, the new Kiln stays and the world is put back as it was. When not, the whole server is put back and an issue is opened.

To release: set `Version` in the project file, write its notes in `CHANGELOG.md`, then run the workflow **Release** on `main`. It
tests, tags and publishes, here and on [kiln.nexus](https://kiln.nexus/mods/chest-sort). The workflow **kiln.nexus** sends a release
again that did not get there; it needs a token of that site in the secret `KILN_NEXUS_TOKEN`.

`-p:EnglishOnly=true` builds the edition for Nexus Mods, in English only and without the download of item names. Every run of **CI**
keeps it as `kiln-chest-sorter-english`, and **Release** sends it to [its page](https://www.nexusmods.com/enshrouded/mods/608) with an
API key of that site in the secret `NEXUSMODS_API_KEY`. The workflow **Nexus Mods**, run by hand, only checks the key.

## Licence

MIT. The category format and default categories come from chestsort by bjck, see THIRD-PARTY-NOTICES.md.

Unofficial. Enshrouded is a trademark of Keen Games GmbH, who have nothing to do with this mod.
