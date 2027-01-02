# Changelog

## 0.9.3 (2027-01-02)

- Fixed: while the game asks whether to dismantle an item, the frames of locked slots were over the window, and the lock key
  (L) locked the slot behind it.

## 0.9.2 (2026-12-31)

- Fixed: with the game in another language than the computer, the title of the find window (F10) and the names of the mod's keys
  could stay in the language of the computer.
- Fixed: after a change of the server's `language`, the titles of the pages in Kilnwarden and in Kiln menu > Server kept the old
  language until a restart.

## 0.9.1 (2026-12-30)

- Fixed: at a workshop, the frames of locked slots were over the window to choose what it makes. Workshops no longer show these
  frames; the slots stay locked.

## 0.9.0 (2026-12-29)

- A message says which items found no room in the chests of their category. `fullChests` turns it off for the server.
- The find window (F10) has a third tab, "Chest names": type a name to see its categories and the words that say nothing, and
  see how the names of the chests around you are understood.
- A long popup has its list under its title, no longer half in bold.
- Fixed: while you rename a chest, the frames of locked slots were over the window, and the letter L locked the slot under the
  mouse.
- Fixed: changing the tab of the find window could log an error, and from the fifth on it closed the window.

## 0.8.0 (2026-12-27)

- With the mod in your own game: F10 (can be changed) opens a window that finds the category of an item and what a category
  holds. "Show" makes the chests around you glow, with their name and distance above; time, size and colour can be changed.
- The page in Kiln menu > Server is open to every player, to look only. Changing the categories needs the same right as before.

## 0.7.0 (2026-12-26)

First public version. Kiln is still in development, and so is this mod: a new Kiln version can need a new version of it.

- Name a chest after categories (`Ores, Wood`): quick stacks and Quick Stack Stations put the matching items into it, even
  when it holds none yet. Case, accents and a final "s" do not matter.
- Messages say what was sorted and which items have no category, as popups or in the chat, in the game's 15 languages.
- Edit the categories in game (Kiln menu > Server) or in Kilnwarden.
- With the mod in your own game: lock bag slots with a key (L, can be changed) and choose where the popups appear.
- Reads the categories of ShroudLink's chestsort at its first start.
