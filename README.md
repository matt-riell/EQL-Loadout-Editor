# EQL Loadout Editor

Arrange the windows on the game's screen, then save that layout to another loadout, to every loadout on a server, or across every server.

![The layout tab with inventory bags arranged on the game screen.](docs/images/layout.png)

## Download and run

The same steps are on the website: [genx-tech.com/eql-loadout](https://genx-tech.com/eql-loadout).

Open the [latest release](https://github.com/matt-riell/EQL-Loadout-Editor/releases/latest) and download the zip named like `EqlLoadouts-<version>-<commit>.zip`, for example `EqlLoadouts-1.3.0-<commit>.zip`. That zip is the program.

1. Download that zip.
2. Extract it to a folder on your computer.
3. Run `EqlLoadouts.exe` in that folder.

The .NET runtime is already inside `EqlLoadouts.exe`. Nothing else has to be installed. Leave `LICENSE` in the same folder. The splash screen opens it. The `evidence` folder can stay or be ignored. It is not needed to run the editor.

> [!CAUTION]
> **The game should be at the character select screen when you save or restore. If your EverQuest Legends character is in the world, then the game can overwrite the UI files and your changes will be lost.**

### While you play

Turn logging on with `/log on`.

Make a macro whose line is `/who` followed by the character name, for example `/who Zenator`. Run that macro instead of typing the command.

- After switching loadouts, run the macro. The editor reads that line from the character log and uses it to tell which loadout is in use.
- Run the macro again when the character's level changes. The new level makes spell search, spell details, and upgrade suggestions match the level the character is now.
- When you play under an alias, use the alias's name in the macro, for example `/who Lodark`. The editor reads the alias's log as well.

Run `/outputfile inventory` when your bags change. The editor uses that export to show what is in each bag.

Run `/outputfile spellbook` after you scribe new spells. The editor uses that export to tell which upgrades are already in your spellbook.

## Summary
EQL Loadout Editor edits EverQuest Legends character and UI loadout files. You edit a single loadout. You can save that loadout's layout to another loadout, to all loadouts on a server, or across all servers. Saving writes those copied and edited sections. Before anything is written, the original files are copied into a backup folder in the game directory so you can restore them if needed. Macros and spell loadouts cannot be edited while the destination is All loadouts or All servers. An all-destination save copies the changed and highlighted window sections and leaves spell loadouts on the loadout that was edited.

## NOTE: The game should be at the character select screen when you save or restore. If your EverQuest Legends character is in the world, then the game can overwrite the UI files and your changes will be lost.

## Features

### Loadouts and saving

- Open the EverQuest Legends folder and list the loadouts for a character and server.
- Copy one or more selected sections from the source loadout to a single destination loadout. When the destination is every loadout for that character and server, or every server, Save writes the window sections you changed and the windows highlighted on the layout.
- Save windows, character changes (macros and spell loadouts), or both. Character changes can replace the section or merge without deleting keys the editor did not change. A UI save replaces only the window sections that changed.
- Before saving, the editor reminds you to be at the character select screen. That reminder can be turned off. The editor reads the game's `Logs\dbg.txt` to tell whether a character is in the world. At character select, or with the game closed, it skips the reminder. While a character is in the world, files the game writes wait until you press Refresh. They load on their own after you camp to character select or close the game, unless that would discard unsaved edits.
- The chip at the top, left of the inventory date, shows where EverQuest is: **Game not running**, **Character select**, or the character and zone, such as **Zenator - Rivervale**. It is green when saving is safe and orange while a character is in the world. Hover over it for the server and zone. It is read from `Logs\dbg.txt` every 2 seconds.
- While a character is in the world, the save reminder offers **Save when I camp**. It is not offered when the reminder is turned off or when you save while closing the editor. Your choices are kept, and the save runs a few seconds after you camp to character select or close the game. The taskbar button flashes when it has run. Cancel it from the status bar. Changing the source or destination also cancels it.
- When the editor starts with EverQuest running, it opens the character the game last had in the world, on the loadout the game wrote last, unless edits are open. Later, the status bar offers a button to open that character.

### Aliases

- An alias is the same character under another name. The game allows one character per server, so every other name the account lists on that server, in its `*_characters.ini` file, is an alias of the character that has loadouts there.
- An alias has no loadouts of its own. When you play under an alias, the editor opens the character's loadouts.
- The `/who` lines, spell ranks, and spellbook exports under every name count for the character. The newest inventory export under any of the names is used.
- The chip shows the name you are playing, such as **Lodark - Cabilis**. Its tooltip names the character it is an alias of. The status bar button reads **Open Lodark on Rivervale** and opens the character's loadouts.
- The character and loadout lists keep the character's own name. Aliases are not listed there.
- Original files are copied to `LoadoutBackups\MODIFIED` before a save. If no full backup exists yet, the editor says so and creates one first.
- When the editor starts, unless a full backup was made in the last 15 minutes, and when you use Backup Files, every character's loadouts are copied into `LoadoutBackups\FULL`, including unsaved edits. Live game files are not changed. Each backup is a date, then the server and character, then the loadout, with separate character and windows files. If the EverQuest Legends folder is missing or has no characters, the editor says that no backup was performed. Full backups older than 30 days are deleted after each full backup. The newest full backup is always kept. `LoadoutBackups\MODIFIED` is not pruned.
- Restore from a full or modified backup. Check a server and character to include every loadout in that backup, or check individual loadouts. Choose the character file, the windows file, or both.
- Undo and redo edits (Ctrl+Z and Ctrl+Y). Ctrl+S saves.

### Window layout

- Arrange windows on a layout of the game's screen size. Drag to move, snap to a grid, and align, stack, match size, or center the selection on the screen. The space left between stacked windows is set in settings.
- Click the layout, then use the arrow keys to move the selected windows 1 pixel. Shift and an arrow key moves them one grid step, or 10 pixels when snapping is off.
- A warning in the toolbar above the layout, next to the screen size, counts shown windows that are partly off the screen and windows that cover each other. Hover over it for the list, and click it to select those windows.
- **Lock changed windows** in settings chooses what a save does to the game's lock on each window you changed: **Locked** (the default), **Unlocked**, or **As Is**. With **As Is**, a window copied from another loadout brings that loadout's lock with it. Windows you didn't change are never touched, and the save dialog says which choice is in use.
- Find windows by name in the section list, and show or hide a single window or a whole group.
- Click **Character** or **Windows** on the left to collapse or expand that panel. The editor remembers which panels are collapsed.
- Ctrl+A selects the shown windows in the current section. When every section is selected, it selects every shown window.
- Hotbar windows are listed under Hotbars and are placed on the layout with the other windows.
- Inventory bags, with Bank first, are arranged on that layout. Bag contents come from the game's `/outputfile inventory` export, `{character}_{server}-Inventory.txt`. The editor can remind you to refresh that export when it starts.
- Chat filters are shown for the selected chat window. When chat windows are saved, the editor asks whether to copy those filters to the character's other loadouts. Window positions are saved either way.

Move a bag and it snaps into place. Guides mark the top, bottom, and middle, and the left, right, and center.

![A bag being dragged into alignment with the bags around it, with magenta guides on the edges and center.](docs/images/layout-snap.png)

The used and empty bag slots come from the inventory export.

![Bank bags on the layout, with used and empty slots from the inventory export.](docs/images/bank.png)

Select a chat window and its filters are listed underneath. A save can carry those filters to the character's other loadouts.

![Combat and Crits selected, with their chat filter names listed under the layout.](docs/images/chat-filters.png)

The hot button bars show the items assigned to each button.

![Hot button bars on the layout, with the items assigned to each button.](docs/images/hotbars.png)

### Classes

- Each loadout has three classes, set with the Class picker. The picker lists the class combinations and levels found in `/who` results in that character's log.
- Editing macros or spell loadouts on a loadout without classes opens Choose Classes. The classes are preselected from the spells in that loadout's in-use spell sets.
- The character's level from `/who` sets the level used for spell search, spell details, and upgrades. A character's level is 1 to 55, the Rulers of Kunark level cap. Spell search lists spells up to level 60, because power rank lowers a spell's effective level: a level 55 character can cast a level 60 spell at power X or higher. Upgrades only offer spells whose effective level is at or below the character's level.
- Each loadout has its own race, like its classes. The race comes from the newest `/who` with the loadout's classes, such as `(Iksar)`, under the character's name or an alias's. Only the 16 playable races count: Barbarian, Dark Elf, Dwarf, Erudite, Froglok, Gnome, Half Dark Elf, Half Elf, Halfling, High Elf, Human, Iksar, Kerran, Ogre, Troll, and Wood Elf. An illusion such as Werewolf keeps the race seen before it. An illusion of a playable race, such as Dwarf, counts until the next `/who` without it.
- The loadout's race names race-specific skills on hotbar buttons the game saves without a label. An Iksar loadout shows **Tail Rake** in place of **Dragon Punch**. Until a `/who` shows the loadout's race, the button reads **Dragon Punch**. A label saved on the button is kept, as in the game, and spell descriptions use the name from the spell data.

### Macros

- Edit macros when a single destination is selected. Drag a source macro onto a destination button, or into Changes to copy it onto the same button.
- Click an empty destination slot to create a macro, and right-click a destination macro to clear it. Macro names can be given a color.
- Changes lists copied, new, modified, and deleted destination macros. Revert one change, or use Clear All.

When a macro is copied by drag and drop, it shows an arrow from the source button to the destination.

![PostBuff copied onto an empty destination button, with an arrow from the source button.](docs/images/macros.png)

The arrow stays on the copied macro while the pointer moves across the boards.

![Macro boards with the copied-macro arrow, and the pointer moving across the buttons.](docs/images/macro-drag.png)

### Spell loadouts

- Edit spell loadouts when a single destination is selected. Add, delete, and rename spell sets, and show or hide unused spell sets.
- Drag a gem onto another slot to swap them, or clear a gem.
- Spell search uses the loadout's classes, can be filtered by class, and sorts by level or by name. Spells those classes cannot use are marked. Drag a spell from search onto a gem.
- The details panel shows the icon, name, class and level, stat lines, and description.
- Spell power ranks, up to XI, are read from the "You begin casting" lines in the character's log. A ranked spell shows its rank after the name, such as II, and its amounts use that rank.
- A ranked spell can be used at a lower level: its effective level is the spell's level minus half its rank, rounded down. Invoke Death X is level 48, so rank X makes it 43. The details panel shows both, like the game, such as **NEC(48) (43)**, and its Level line shows the effective level. Spell search and upgrades use the effective level.
- A gem shows **Upgrade** when the loadout's classes can use a better spell at the character's level. An upgrade is a later spell in the same line, or a similar spell with the same category, resist, and target.
  - Damage and healing spells are scored by damage or healing per second against mana per second (MPS). The upgrade must score at least 5% higher. Change that minimum in settings with **Minimum upgrade gain (%)**.
  - Buffs and other spells must be at least as strong in every effect and last at least as long. A buff that only lasts longer is offered only as a later spell in its line. A proc counts by the damage or healing of the spell it casts, times its rate.
  - A spell that drops an effect, has a weaker proc, adds an illusion, or adds a slow, snare, or other penalty is not offered. Each spell is offered to one gem only.
  - When the game folder has a spellbook export for the character (`/outputfile spellbook`), only spells in that spellbook are offered.
  - When the best upgrade for a gem is not in that spellbook, the gem's Upgrade capsule turns red, and the Spell Upgrade panel shows it under **Not in your spellbook**, tagged **NOT IN SPELLBOOK**, next to the best one under **In your spellbook**. Clicking a red capsule selects the gem instead of placing the spell. **Upgrade all** places only spells in the spellbook.
  - The Upgrade line in the spell details shows the gain, such as **+18% DPS, -6% MPS** or **+26% stronger**.

  Hover over Upgrade to compare the spell in the Spell Upgrade panel, and click it to put that spell on the gem.
- **Upgrade all** puts every Upgrade in the selected set on its gem at once. A spell the set already has is skipped. One Undo reverts them all.
- **Duplicate set** copies the selected set to the next free set number in the same loadout, under a name you choose.
- **Copy to destination** copies the selected set into the destination loadout at its next free set number. It needs a single destination loadout other than the source. Save to write it.

Drag a spell into a spell set slot. When a spell is selected it shows all the details of that spell.

![Spell Loadouts with spell sets, search, and the details of a selected spell.](docs/images/spells.png)

Drag and drop spells.

![A spell being dragged from search onto a spell set slot.](docs/images/spell-drag.png)

View spell details when selecting a spell.

![Spell details shown for the spell under the pointer.](docs/images/spell-details.png)

### Exaltations

- The Exaltations tab shows the loadout's worn gear with the exaltation in each Focus, Click, Worn, and Proc socket, and its effect. Plan changes here, then make them in the game. The editor never changes your gear.
- Gear and exaltations come from the game's `/outputfile inventory` export. The game keeps only one export, so the editor saves the worn gear for each loadout. Export once on each loadout.
- The export doesn't say which loadout it was made on. The editor works it out from the newest loadout files and the classes that can wear the gear. Correct it with **Current export made on**.
- **Library** lists every exaltation the character has, with its effect, what the effect does, slots, classes, and location. Search it, filter it by type or slot, or show only what fits the loadout. Every loadout shares the same exaltations, so the Library works on a loadout whose worn gear isn't saved yet. It then checks only the loadout's classes.
- **May be available** marks an exaltation the export doesn't list whose item is on the key ring, so it is probably still in that item.
- **Pick a socket** in the grid to see only what works in it. A choice must fit the item, be usable by one of the loadout's classes, and, for a focus, help the loadout's spells without repeating one in use. When an effect has ranks, only the highest that fits is listed. Filled sockets and choices say what the exaltation does, and each choice shows which slots it is for. Procs aren't offered for shields, because they do nothing there.
- **Plan** by picking choices. The grid shows each planned change, moves an exaltation when you have only one copy, and rechecks the item's class limits. Undo and redo act on the plan while the tab is open, apart from your loadout edits. Each loadout's plan is saved.
- **Use suggested focuses** plans the best focus for each item. It uses the highest rank that fits, then ranks by the spells in the loadout's in-use spell sets.
- **Changes** lists what to remove and what to put in for each item, and where each exaltation comes from. Tick off steps as you do them, or copy the list. Steps you have made in the game disappear after the next export.
- Item data is bundled with the editor and adapted from [EverQuest Legends Wiki](https://eqlwiki.com). See [ITEM_DATA_LICENSE.md](ITEM_DATA_LICENSE.md). The editor never contacts the wiki.

### Application

- Choose a spell icon set and size. The default set matches the game's Default textures.
- Switch between a light theme and a dark theme.
- A second launch does not open another window. It brings the running instance to the foreground.
- On first run, or when the saved folder no longer holds the game, the editor looks for EverQuest Legends in a running client's folder, the Daybreak launcher's uninstall entry, and the Public folder before asking you to browse.
- With **Check GitHub for a newer version when the app starts** on, a link appears in the status bar when a newer release is out. It is on by default; turn it off in settings. When it is on, the editor asks GitHub for the latest release at startup and sends nothing else.
- Reset the application to its default settings. The game folder is set to the one the editor finds, or the default install path.

## Installing
The program and the .NET runtime are in one file, `EqlLoadouts.exe`. Download the release zip, extract it to the location you want, and run `EqlLoadouts.exe`. Keep `LICENSE` in the same folder, because the splash screen opens it. The `evidence` folder holds the signing records for that release and is not needed to run the editor.

Current version is 1.3.0. Signing and verifying a release are described in [signing/README.md](signing/README.md).

## Requirements to Build

- Windows 10 or later
- [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) with the .NET desktop development workload, or the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

The project targets .NET 10. Use a Visual Studio release that can build .NET 10. An older Visual Studio that stops at .NET 8 or .NET 9 cannot build this solution.

## Install Visual Studio Community

1. Download the installer from [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/).
2. Run the installer. Community is free for individuals and for the uses described on that page.
3. On the Workloads tab, select **.NET desktop development**. That workload includes the WPF tools this application needs.
4. Install. If .NET 10 is listed under Individual components and is not already selected, select the .NET 10 SDK as well.
5. Open `EqlLoadouts.slnx` from this folder. Visual Studio will restore the NuGet packages on first open.

## Build and run in Visual Studio

1. In Solution Explorer, confirm `EqlLoadouts.App` is the startup project.
2. Press F5.

F5 builds a debug copy named `EqlLoadouts.App.exe`. That copy needs the .NET desktop runtime installed by Visual Studio. It is not the single-file program produced by the publish script.

A debug build adds developer settings that a published build does not have: the Raw keys tab, hot button page and slot editing, suggested spell sets and gem suggestions, saving modified copies, and clearing saved classes.

## Publish a single executable

From this folder, in PowerShell:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\publish-win-x64.ps1
```

`global.json` pins the build to .NET SDK 10.0.402 and does not allow a newer SDK to be substituted. The script checks `dotnet --version` and stops when that SDK is not the one selected. It then refreshes the item data, runs the tests in Release and publishes a self-contained Windows x64 program. The output folder is `artifacts\<version>`, using the `Version` in `src\EqlLoadouts.App\EqlLoadouts.App.csproj`. That version is 1.3.0, so the folder is `artifacts\1.3.0`. It contains:

- `EqlLoadouts.exe`, the program and the .NET runtime in one file
- `LICENSE`, which the splash screen opens
- `CONTRIBUTOR_AGREEMENT.md`
- `hash.txt`, with the SHA-256 of the exe and of each license file
- `Verify.ps1`, which checks each file against `expected_hash.txt`

### Item data

Each publish first refreshes `src\EqlLoadouts.Core\Data\items.tsv` from EverQuest Legends Wiki. This needs a personal API key. Create one at [Special:ApiKeys](https://eqlwiki.com/Special:ApiKeys). The script asks for it each time it contacts the wiki, at most once an hour. The key is used for that run only and is never saved.

The wiki updates its data once a day, so most publishes find nothing new. New data changes the exe and its hash. Commit `items.tsv` and `expected_hash.txt` together. If the refresh fails, the publish stops. Pass `-SkipItemRefresh` to publish with the data already in this folder. Building in Visual Studio doesn't refresh the data.

### Hashes

If a test fails, the script stops and leaves the previous publish folder in place. The same source and the same .NET SDK produce the same exe. A different SDK produces a different exe. After the files are written, the script compares their hashes with `expected_hash.txt` in this folder and prints a warning when one does not match. The publish still finishes. When a new publish should become the hash that later builds are checked against, run the script with `-UpdateExpectedHash`. It compares as usual, then rewrites `expected_hash.txt` with the new hashes. Without that switch the file is never changed. Pass `-Output` to publish into a different folder. The output folder is removed and rewritten only after the tests pass.

To let PowerShell run local scripts without the bypass flag:

```powershell
Set-ExecutionPolicy -Scope CurrentUser RemoteSigned
```

You can then run `.\publish-win-x64.ps1` directly.

## Check a published exe

A publish folder contains `EqlLoadouts.exe`, `LICENSE`, `CONTRIBUTOR_AGREEMENT.md`, `hash.txt`, and `Verify.ps1`. `hash.txt` has one SHA-256 line per file:

```text
SHA256 EqlLoadouts.exe <hex>
SHA256 LICENSE <hex>
SHA256 CONTRIBUTOR_AGREEMENT.md <hex>
```

The hex is uppercase. From the repository root, check the published 1.3.0 files:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\artifacts\1.3.0\Verify.ps1
```

`Verify.ps1` hashes the exe and the two license files in its own folder. It compares each hash with `expected_hash.txt`. The script looks for that file beside itself first, then in parent folders. A match prints one line per file:

```text
EqlLoadouts.exe hash verified against expected hash. <hex>
```

When a hash does not match, the script prints a warning that the hashes do not match and not to run the application, then exits with an error. A matching result shows the files were not changed after `expected_hash.txt` was written. It does not, by itself, show they were built from this source.

To show the exe was built from the source, check out the commit for that version and publish again. `global.json` selects .NET SDK 10.0.402. A different SDK produces a different exe, and the publish script stops if `dotnet --version` is not 10.0.402. Publish into a separate folder so the version folder stays in place:

```powershell
dotnet --version
powershell -NoProfile -ExecutionPolicy Bypass -File .\publish-win-x64.ps1 -Output .\artifacts\verify -SkipItemRefresh
powershell -NoProfile -ExecutionPolicy Bypass -File .\artifacts\verify\Verify.ps1
```

`Verify.ps1` compares the new files with the `expected_hash.txt` in that commit. That check passes only when that file records the exe published from that commit. Otherwise, compare the `EqlLoadouts.exe` line in the new `hash.txt` with the `hash.txt` from the original publish. A debug build from Visual Studio, or a publish made with a different SDK, will not match.

Git can change line endings on checkout. If only the license hashes differ, compare those files without converting line endings. `hash.txt` is written after the exe is built and is not inside the exe. `Verify.ps1` is copied in after `hash.txt` and is not one of the hashed files.

## License

Copyright (c) 2026 Generation X Technologies, Inc.

EQL Loadout Editor is licensed under the [PolyForm Noncommercial License 1.0.0](LICENSE). The same terms are published at <https://polyformproject.org/licenses/noncommercial/1.0.0>. You may use, change, and share the software for noncommercial purposes. You may not sell it or use it to make a profit. Commercial use is licensed separately, and commercial rights stay with Generation X Technologies, Inc.

The bundled item data, `src/EqlLoadouts.Core/Data/items.tsv`, has its own license. See [ITEM_DATA_LICENSE.md](ITEM_DATA_LICENSE.md).

Bug fixes and enhancements belong in a pull request. To accept a pull request, the company needs a license to the change, and the person who wrote it keeps the copyright. You license your contribution to the company under the [Contributor Agreement](CONTRIBUTOR_AGREEMENT.md). The company may include it in a commercial version and must also keep it under the project license in effect when you submit it.

This is a summary, not the full terms. A lawyer should review the license and the agreement before you rely on them.
