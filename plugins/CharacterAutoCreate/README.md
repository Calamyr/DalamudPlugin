<div align="center">

<img src="images/icon.png" width="96" alt="">

# Character Auto Create

**English** · [简体中文](README.zh-CN.md)

</div>

## Import or paste a character list

Paste the rows from your clipboard, or import a UTF-8 `.csv` or `.txt` file. Use one character per line with no header. Separate the six fields with commas (`,` or `，`) in the following order.

**Character name, World, Starting class, Saved appearance slot, Birthday, Guardian**

```csv
Forename Surname,Rafflesia,Gladiator,1,12/1,Halone
,Rafflesia,Archer,2,3/16,2
```

- **Character name** — On Global, separate the first and last names with one space. On the Chinese client, enter a single name of 1–6 Chinese characters or English letters. To use a name from your backup list, leave the first field empty and keep the leading comma, as in the second row.
- **World** — Enter the in-game world name, such as `Rafflesia`.
- **Starting class and guardian** — Use the names shown in the plugin’s manual entry form, including capitalization. The guardian also accepts its number from 1 to 12 in the order shown in the form.
- **Saved appearance slot and birthday** — Slots start at `1`. Enter the in-game nameday as `month/day`, with a month from 1 to 12 and a day from 1 to 32. For example, enter `4/8` for the 8th Sun of the 2nd Umbral Moon, even though the converted date below reads `(4/7)`.

### Using backup names

Leave the name blank to try available backup names in list order. If you entered a name, check **Backup** on that row to try the original name first and switch to the list if the game rejects it.

The plugin removes a name from the list when the game rejects it or when the plugin confirms that the character has logged in on the requested home world. If no backup is available, the plugin flags the row for review and continues to the next task. The queue stops after the last row. Reaching the daily creation limit leaves the backup list intact.

### Starting class (column 3)

`Gladiator`, `Pugilist`, `Marauder`, `Lancer`, `Archer`, `Conjurer`, `Thaumaturge`, `Arcanist`

### Guardian (column 6)

Enter either the number or the name.

| Number | Name |
| ---: | --- |
| 1 | `Halone` |
| 2 | `Menphina` |
| 3 | `Thaliak` |
| 4 | `Nymeia` |
| 5 | `Llymlaen` |
| 6 | `Oschon` |
| 7 | `Byregot` |
| 8 | `Rhalgr` |
| 9 | `Azeyma` |
| 10 | `Nald'thal` |
| 11 | `Nophica` |
| 12 | `Althyk` |
