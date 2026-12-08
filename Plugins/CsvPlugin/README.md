# CSV Export / Import plugin

Edit RanseiLink data in Excel or Google Sheets.

1. Open your mod in RanseiLink, click **Plugins**, choose **CSV Export / Import**.
2. Pick **Export to CSV** and a category (e.g. *Moves*), save the file.
3. Open it in Excel / Google Sheets. Filter and edit as you like, e.g. filter `Type` to `Electric`,
   find `Thunder`, change `Power`, `Accuracy`, `Range`, `Effect1` / `Effect1_Quantity` (status chance).
4. Save as CSV (Excel: *CSV UTF-8* is best; plain *CSV* also works).
5. Back in RanseiLink, run the plugin again, pick **Import from CSV**, the same category, and the file.
   You'll see every change (old -> new) and must click **Apply** before anything is saved.

Pick **All categories** to export every category into a folder at once, or import every
`<Category>.csv` found in a folder.

## Categories

Moves, Move Ranges, Abilities, Warrior Skills, Pokemon, Warriors, Max Links, Items, Buildings,
Kingdoms, Episodes, Scenario Pokemon, Scenario Warriors, Battle Configs, Event Speakers, Gimmicks,
Gimmick Ranges, Gimmick Objects, Map Points, Move Animations.

Columns are the same fields the editor shows (taken from the models), plus:

- **Pokemon**: `Evolutions` (`Pikachu|Raichu`), `Habitat_<Kingdom>` and `Habitat_<Kingdom>_Lv2` (TRUE/FALSE).
- **Items**: `Purchasable_<Kingdom>`.
- **Episodes**: `StartKingdom_<Kingdom>`, `UnlockedKingdom_<Kingdom>`.
- **Move Ranges / Gimmick Ranges**: `Row1`..`Row6`, five characters each, `X` = in range, `.` = not.
  Same grid as the editor's Move Range page (the attacker is Row4, middle column).
  A move's `Range` column holds the id of its Move Range row.
- **Scenario Warriors**: `ScenarioPokemon1`..`8` (index into that scenario's Scenario Pokemon; 1100 = empty).
- **Max Links**: one row per warrior, one column per Pokémon.

## Import rules

- Rows are matched by `Id` (and `Scenario` for scenario data). Row order doesn't matter, so sorting
  and filtering in the spreadsheet is fine.
- Missing rows and columns are left alone: a sheet with only `Id` and `Power` is a valid import.
- Blank cells mean "leave unchanged".
- `Label` and reference-only columns (`MinEvolutionTableEntry`, `MaxEvolutionTableEntry`) are ignored.
- Names of things (types, effects, Pokémon...) are written by name and accepted by name in any case,
  or by number.
- If **any** cell is wrong (unknown name, not a number, a value too big for the game's field such as
  Power 300, a name that's too long, an Id that doesn't exist), the import stops and **nothing** is
  changed. The message lists each problem with its line number.
- Unknown column names are ignored with a note.
- Comma, semicolon (European Excel) and tab separated files are all accepted.
