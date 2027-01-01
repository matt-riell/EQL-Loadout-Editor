# Item data license

`src/EqlLoadouts.Core/Data/items.tsv` is not covered by this project's [LICENSE](LICENSE). It is built into `EqlLoadouts.exe` and used by the Exaltations tab.

- **Source:** item pages by [EverQuest Legends Wiki](https://eqlwiki.com) contributors. An item's page is `https://eqlwiki.com/` followed by its name, and the page history lists its contributors.
- **License:** [Creative Commons Attribution-NonCommercial-ShareAlike 4.0 International](https://creativecommons.org/licenses/by-nc-sa/4.0/). Pages written before December 24, 2026 keep their earlier terms, described in the wiki's [reuse notice](https://eqlwiki.com/EQLWiki:Copyrights).
- **Changes:** each page is reduced to the item's name, equip slots, classes, effect names and whether it is a shield. Effects are sorted into focus, click, worn and proc. Most shields aren't tagged on the wiki, so the rest are worked out from their slot, name and stats.
- **Sharing:** `items.tsv` is shared under the same license. The wiki asks that its data never be put behind a paywall.

`tools/update-item-data.ps1` rebuilds the file from the wiki's [daily dataset](https://eqlwiki.com/API_Documentation). Each publish runs it.

EverQuest is a registered trademark of Daybreak Game Company LLC. Item names belong to their respective rights holders.
