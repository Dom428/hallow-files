# Hallow Files

A faster, better file manager for Windows 11 - tabs, a dual pane, the real Windows right-click menu, thumbnails and a preview
pane, folder sizes, bulk rename and search - that does every copy, move, delete and rename through **Windows' own copy engine**
(`IFileOperation`), so the Recycle Bin, conflict dialogs, admin prompts and Explorer's undo all behave exactly like Explorer.
Runs as you: no admin, no driver, no service. Part of the Hallow family (the family pipe, `status.json`, `theme.json` light /
dark + accent, crash reports on this PC, updates from GitHub that ask first, `--snap`).

It's a normal windowed app - as many windows as you like, no tray icon. The first `HallowFiles.exe` is the "server": it owns
every window and answers the family pipe; starting it again (or opening a folder with it) just asks that process for a new
window.

## What's new in 1.14.1

- In the search box the cursor no longer sits on top of the grey hint.

## What's new in 1.14 - a new look

- **A new look**: neutral black or clean white instead of the purple tint, rounder corners, fewer lines. Your folder tabs are filled
  round buttons; the places stay on the left and the preview is a round card. The accent colour is only on the main button and what's
  selected. Nothing moved: every button, menu and shortcut is where it was.

## What's new in 1.13 - drag a box to select, clean up after a sync

- **Drag a box** with the mouse to select files, in both views: start on empty space or in the row beside a file's name, then press
  Delete (or drag, copy, right-click). **Ctrl** flips what's inside, **Shift** adds to what's selected, **Esc** puts it back. At the
  top or bottom edge the list scrolls along. Dragging the icon or the name still drags the file.
- **Old copies**: a side without a Recycle Bin (a NAS, a USB stick) keeps what syncs replaced or deleted in `.hallow-sync-old`. The
  sync window now shows how much that is, with a button to delete copies older than 90 or 30 days, or all of them. It asks first and
  never happens by itself.
- **Undo** of a sync whose old copies are gone leaves the new files alone instead of taking them away.

## What's new in 1.12 - archives with a password, two-way sync

- **Archives with a password**: opening, previewing or extracting a protected 7z, rar or zip (through an installed 7-Zip) asks for
  the password in Hallow's own dialog, says so when it's wrong and lets you try again - also when the file names are hidden, or when
  only some of the files are protected (the others open without it). **Cancel** leaves nothing half-extracted. The password is kept
  in memory only, while that archive is open: it's never saved, logged, shown in an error or put on a command line (7-Zip gets it
  through its standard input).
- **.tar.gz / .tgz in one step**: they open straight to the files (up to 512 MB unpacked; bigger ones show the `.tar` first).
- **Two-way sync**: *Compare folders > Sync both ways...*, the More menu or Ctrl+K. A file that changed on one side goes to the
  other; changed on **both** sides is a **clash** that you decide (or *Newest for all clashes*). Save the pair under a name and
  Hallow Files remembers how the files looked after each sync, so a file you deleted on one side can be deleted on the other - only
  when it's known that both sides had it. You always see the list first, with a tick on every item, and then a summary to say yes to.
  - Deleted files and replaced copies go to the **Recycle Bin**. A side without one (a NAS, a USB stick) keeps them in its own
    `.hallow-sync-old` folder. **Undo** puts everything back, also from Tidy up's history.
  - A side that's missing, empty or another drive than last time **stops the sync** instead of counting as "everything deleted".
    When a lot would be deleted at once, nothing is ticked and it asks once more.
  - A new copy gets its name only when it's complete, so stopping (or a power cut) in the middle leaves both sides usable.
- **Fixed**: extracting through 7-Zip (7z, rar, tar) never unpacked anything; it does now.
- Switches, tabs and option buttons work for screen readers and other accessibility tools.
- Tests: `tests\FilesTests112.cs` (passwords, against a fake 7-Zip and, where there is one, the real one) and
  `tests\FilesTests112s.cs` (sync, on temp folders with a **fake** Recycle Bin); pictures with `--snap <folder> --only v112`.

## What's new in 1.11 - search inside files, zips you can change, a short right-click menu

- **Search inside files**: type `content:invoice 2026` in the filter box and press Enter (or type the words and press
  **Shift+Enter**, or right-click the folder > *Search inside files...*, or Ctrl+K) - the files under the folder you're in whose
  text has every word, any case; `"a phrase"` in quotes stays whole, and a name filter can go first: `*.cs content:TODO`. Each
  result's tooltip shows the line the words were found on. When **Windows Search** has indexed the folder, its index answers
  (one read-only query through its own OLE DB provider - Hallow never changes the index or its settings); otherwise Hallow reads
  the files itself in the background, at low priority, stopping as soon as you leave the search, and skips binaries, files over
  50 MB and online-only OneDrive files (reading one would download it). The status line says which it was: *looked inside 1,204
  files (skipped 37 binary, 2 over 50 MB, 5 online-only)*. Settings can turn the index off (Windows Search only knows the text of
  file types it has a filter for, and matches whole words).
- **Zips you can change**: inside a `.zip`, **paste** or **drop** files and folders to add them, **F2** renames, **Delete** removes
  (it asks first), **Ctrl+Shift+N** makes a folder, and the bar has **Add files...**. The zip is never changed in place: Hallow
  writes a new zip in its staging folder, opens it again to check every entry, moves it next to the old one, sends the **old zip to
  the Recycle Bin** and gives the new one its name - all through Windows' own copy engine. **Ctrl+Z** puts the old zip back (while
  the zip is still the one Hallow wrote). If anything fails - a file in use, a full disk, a zip the Recycle Bin won't take - the zip
  stays exactly as it was. A name that's already there asks *Replace?* first. 7z / rar / tar stay read only, and so does a zip
  opened from inside another archive (that's a temporary copy).
- **A short right-click menu, like Windows 11's**: Cut, Copy, Rename and Delete as icons on top, then Open, Open with..., Compress /
  Extract, the colour tags as a row of dots, Copy as path, Open in Terminal, Properties - and **Show more options** (Shift+F10) for
  Windows' full menu with every shell extension and Hallow's own items, opened where the short one was. Shift+right-click goes
  straight to the full menu. Settings > *Short right-click menu first* turns it off.

## What's new in 1.10 - live On Gloam badges

- **Live**: while a folder with Gloam badges is on screen, anything **Not on Gloam yet** (or on Gloam in lower quality) is asked
  again about every 30 seconds - only that file's own lookups, everything already On Gloam stays on the 10-minute cache - so once
  Jellyfin has scanned the upload the badge turns **On Gloam** by itself, with a short notice (*Tulsa King S04E10 is on Gloam
  now*). Jellyfin only lists a file after its library scan, so the badge follows Jellyfin, not the copy.
- **Fixed: no badges after a restart.** A restarted Files lists its tabs before the window is on screen; 1.9 asked Gloam once at
  that moment, found no visible folder and never asked again. It now checks every few seconds for the first half minute, and again
  whenever a folder is re-listed.
- **A slow or sleeping server keeps your badges**: 1.9 cleared every badge for a minute when one answer timed out. Now the badges
  stay, Settings says "trying again in a moment", and it asks again after 20 seconds. A refused API key still clears them.

## What's new in 1.9.1 - On Gloam uses Jellyfin

- 1.9 was written while Gloam's library was on Emby; Gloam moved to **Jellyfin** in November 2026, so Settings > Gloam now asks
  for **Jellyfin's** address and API key. The address is used as it is (no `/emby` on the end; a pasted `.../web/` page or an
  old 1.9 `/emby` address is fine), the key goes in Jellyfin's `Authorization: MediaBrowser Token="..."` header (never in a URL),
  and the library is looked up **as an administrator** - without a user Jellyfin leaves some folders out. Same badges, same
  caching, still read-only.
- Set up: in Jellyfin's web page, Dashboard > **API Keys** > **+**, call it Hallow Files; in Hallow Files, Settings > Gloam: the
  address you open Jellyfin with on your network (e.g. `http://192.168.1.20:8096`), paste the key, Save, Test connection
  ("Connected to <server> (Jellyfin ...)"), then turn on the badges.

## What's new in 1.9 - On Gloam

- **On Gloam badges**: video files and release folders get a small Gloam mark saying whether they're already in Gloam's Emby
  library - a filled crescent for **On Gloam**, an amber one with Gloam's resolution (e.g. 720p) for **On Gloam in lower quality**,
  and an outline for **Not on Gloam yet**. Hover one to see what it matched: *Tulsa King S04E08 - on Gloam (1080p)*.
- Release names are understood the way they're written: `Tulsa.King.S04E08.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv` is Tulsa King
  S4 E8 in 1080p, `The Tunnel (2011) [1080p] [BluRay] [5.1] [YTS.MX]` and `Ghostland.2018.1080p.BluRay.x265-RARBG` are films with
  their year, `Tulsa.King.S04.1080p...` is a season (how many episodes Gloam has), `12.12.12.S01E04` is the series "12.12.12".
  Names match without caring about dots, punctuation, accents or "and" / "&" (`Georgie.and.Mandys.First.Marriage` = *Georgie &
  Mandy's First Marriage*). Other files and plain folders get no badge.
- **Settings > Gloam**: your Emby server's address, an API key (masked, stored with Windows' own DPAPI for your Windows user only -
  never shown again, never in a log, status.json or a crash report), **Test connection**, **Check again now**, and the on / off
  switch - off until a server and key are saved.
- Quiet and quick: each folder is asked in one batch on a background thread once it's listed (never while it lists), using Emby's
  own REST API (movies by name and year, series by name, then the episode); answers are kept for 10 minutes. If the server can't
  be reached there are simply no badges - no popups, one line in Settings - and it isn't asked again for a minute. Hallow Files
  only reads from Emby; it never changes anything there.
- Set up: in Emby's web page, Settings (the gear) > Advanced > **API Keys** > **New API Key** (call it Hallow Files); in Hallow Files,
  Settings > Gloam: the address you open Emby with (e.g. `http://192.168.1.20:8096`, or `http://localhost:8096` on the Emby PC),
  paste the key, Save, Test connection, then turn on the badges.

## What's new in 1.8.1

- Questions and messages (Empty the Recycle Bin, Move duplicates to the Recycle Bin, Copy newer, copy to the other pane, a folder
  name Windows doesn't allow, updates) show as **Hallow's own card over the window**, in light or dark, instead of a plain Windows
  box. Clear buttons ("Delete for good" / "Cancel", "Install update" / "Not now"), deleting in red, the safe choice focused -
  Esc cancels, Enter presses the focused button. Same choices and results as before; everything that deletes still asks first.

## What's new in 1.8 - sorting by date like Explorer, Hallow Torrents status

- **Folders first only when it makes sense**: sorted by **Date modified** or **Date created**, folders and files are mixed and ordered
  by the date - today's downloads and today's folder together at the top, like Windows Explorer. Sorted by Name, Type, Size or any
  other column, folders stay on top as before. **View > Keep folders on top**: *Automatic* (the default, as just described),
  *Always* or *Never*. Size keeps folders on top in Automatic (their size is usually unknown; "What's using space" mixes them by size
  as before).
- **Date groups**: sorted by a date, the details view gets Explorer's headers - *Today, Yesterday, Earlier this week, Last week,
  Earlier this month, Last month, Earlier this year*, then each earlier year (2025, 2024 ...) and *A long time ago* (more than 10
  years back); *No date* for items without one. Click a header to fold it (the small count says how many are in it). Oldest first
  turns the groups round. The week starts on your Windows region's first day of the week. **View > Group by date** turns them off.
  Arrow keys, Shift-select and Ctrl+A go over the headers to the items; a folded group is skipped. Both panes, filters and search
  results group the same way; the icons view keeps the same date order without headers. Folders with 100,000 items still only build
  the rows on screen.
- Both choices are remembered for the folder (with its view, sort and columns) and become the default for folders without their own.
- **Hallow Torrents status** (needs Hallow Torrents 1.15): files and folders Hallow Torrents is downloading get a small badge -
  an arrow with the percentage, a pause sign, a tick when completed or seeding, a warning on an error - with speed and time left in
  the tooltip, and an optional **Torrent** column (right-click the column headers). Right-click one: *Pause / Resume in Hallow
  Torrents*, *Show in Hallow Torrents*. Hallow Files only asks Torrents over its local pipe (this PC, your Windows user), every few
  seconds while a folder with torrent items is open; the answer stays in memory - never in status.json or a log. When Torrents isn't
  running there are simply no badges. Settings > **Show Hallow Torrents status** (on).

## What's new in 1.7.2

- Update prompts show the full version number (e.g. v1.4.1).

## What's new in 1.7.1

- Cleaner wording: Hallow's own names on everyday screens; the parts that power it are listed under Settings > About.

## What's new in 1.7 - Extract to, tag names, folder mirror, network locations

- **Zips (and 7z / rar with 7-Zip) - Extract to...**: browsing inside an archive like a folder has been there since 1.1 (open, preview,
  quick look, copy files out, Extract all / here / to the other pane). New: **Extract to...** (the bar above an archive, right-click,
  Ctrl+K) puts the selection - or, with nothing selected, the folder you're in inside the archive, or the whole archive - **straight
  into a folder you choose**, through the same staging + `IFileOperation` copy as every extraction (Windows' "Replace or skip", undo
  record, progress). Also on a `.zip` selected in a normal folder. **Archives stay read only**: Hallow Files never writes into a zip
  (no adding, renaming or deleting inside one - extract, change, compress again). Rar / 7z still need 7-Zip installed (as in 1.3) -
  no new dependency.
- **Tags - your own names, a Tags column, filter by tag**: the seven colour tags (1.2) can be **renamed** (right-click a tag under TAGS
  in the sidebar > Rename, or Ctrl+K "Rename tag ...") - Red can be "Urgent", Blue "Client". The colour stays the key, so `tags.json`
  doesn't change; the names live in `settings.json` (`TagNames`), and typing the colour's own name puts it back. A **Tags column**
  (right-click the column headers, or Ctrl+K "Tags column") shows the dots and names and **sorts by tag** (colour order, untagged
  last); it remembers per folder like every column and steps aside in narrow panes. **Filter by tag**: `tag:urgent` or `tag:red` in
  the filter box, right-click a tag > "Filter this folder by it", or Ctrl+K "Filter this folder: tagged ..."; clicking a tag in the
  sidebar still shows everything with it. Tags are still Hallow's own data (`tags.json` by file ID) - nothing is written to the files.
- **Compare folders - filters and Mirror**: the compare window (More > Compare folders, dual pane) gets quiet filter pills -
  **Differences, Only left, Only right, Changed, Same, Everything** - and keeps **Copy newer to the right / left** (one-way, never
  deletes). New: **Mirror...** > "Make the right match the left" (or the left match the right): new items are copied, changed files
  are replaced (newer *or older* - the summary says how many are newer on the side being changed), a file where the other side has a
  folder (or the other way round) is swapped, and items only the target side has are removed. **A summary first** (From / To, what's
  copied, replaced and removed) and nothing happens without "Mirror". Then:
  1. the extras **and the old copies of every file about to be replaced** go to the **Recycle Bin - and only there**: the same
     removal layer as Tidy up (`IFileOperation` + `FOFX_RECYCLEONDELETE`, one item at a time, refusing anything Windows would delete
     for good). Anything that can't go there - a network share (no Recycle Bin), too big, the bin turned off - is **skipped and
     listed, and so is its replacement** (it's never overwritten instead);
  2. the copies go in with Windows' copy engine (nothing is in the way any more, so there's no "Replace" question);
  3. it's logged in Tidy up's history (`tidy-history.json`, last 20) as "Mirrored A to B" with **Undo** - in the window and in
     Tidy up > History: the copies it made go to the Recycle Bin and what it recycled comes back through the bin's own Restore (the bin
     is read before the copies go there, so a copy is never taken for the original). A copy that can't be removed stays, and then
     the original it replaced stays in the bin (said, not overwritten).
  With "Include subfolders" off only the top level is compared, so only the top level is mirrored (the summary says so).
- **Network locations**: the **+** next to **NETWORK** in the sidebar (or Ctrl+K "Add a network location...") adds a shared folder
  (`\\server\share\folder`; `smb://server/share` and `//server/share` are tidied into that) or a **mapped drive** (`Z:`). Hallow keeps
  **only the path and a name** in `settings.json` (`NetPlaces`) - no user name, no password. If a share needs signing in,
  right-click it > **Connect**: Windows' own credential prompt (`WNetAddConnection3` with `CONNECT_INTERACTIVE | CONNECT_PROMPT`), and
  Windows remembers the password only if you tick its own box (Credential Manager). **Map network drive...** opens Windows' own Map
  Network Drive window; the new drive then shows in the sidebar by itself. Right-click a location: Open, Open in new tab, Connect,
  Copy path, Rename, Remove from the sidebar. Nothing is scanned or browsed for: a location is only looked at when you open it (and
  once after adding, on a worker thread, at most 5 s, to say whether it answers). Network places are now grouped together under
  NETWORK after the drives (a mapped drive used to sit between the local ones). `status.json` never names one.
  **FTP / SFTP: not added**, on purpose - SFTP needs an SSH library (a new dependency); .NET's `FtpWebRequest` is plain-text FTP
  (the password travels unencrypted), deprecated by Microsoft, and would mean Hallow storing passwords itself. Typing an `ftp://` /
  `sftp://` address says so; Windows' own "Add a network location" wizard can still make an FTP shortcut (it opens in Explorer).
- Tests: everything above on made-up data inside the test folder - a zip made there, a **fake** Recycle Bin for every mirror removal
  and undo, made-up share names that are never looked up. `HallowFiles.exe --snap <folder> --only v17` draws just the 1.7 views.

## What's new in 1.6 - Tidy up

**Tidy up** (More > Tidy up..., the TIDY UP card on Home, Ctrl+K, or the quiet "Tidy up..." bar above a crowded folder) only ever
**proposes**: a preview with checkboxes and sizes, one **Apply** that asks once more with a summary, then the result with **Undo**.
Nothing is ever deleted for good - removals go to the **Recycle Bin** or nowhere.

- **Where**: the folder you're in, or one click for **Downloads** / **Desktop**.
- **Sort loose files** (ticked): the loose files go into sub-folders **by type** - Pictures, Videos, Music, Documents, Archives,
  Installers, Code, Other - or **by month** ("2026-11"). Never moved: folders, shortcuts you made (`.lnk` / `.url`), hidden / system
  files, files in use, downloads still in progress (also the finished-looking name next to a `.part` file), online-only cloud files,
  and anything inside a **git repository / project** (`.git`, `package.json`, `*.sln`, `*.csproj`, `pyproject.toml`, `Cargo.toml`,
  `go.mod` ... in the folder or above it - not above your profile folder). A name that's taken gets **" (2)"** (and Apply looks again,
  so a file that arrived since the preview is never overwritten); a *file* named like the target folder makes it "Documents (2)".
- **Clear junk**, grouped with sizes:
  - **Leftover partial downloads** (`.crdownload .part .partial .download .tmp` in Downloads) older than a day - ticked
  - **Old installers** in Downloads (`.exe .msi .msix ...`) older than 30 days - ticked
  - **Empty folders** (a tree of empty folders counts once; `desktop.ini` means it isn't empty; never Documents / Pictures / ...) - ticked
  - **Duplicates** (the Find duplicates engine): the copy in the better place is kept (not Downloads / Desktop / Temp, then a name
    without " (1)", then the newest); the others are suggested - **not ticked**
  - **Big files not opened in 6 months** (over 500 MB) - **not ticked**, for you to review
  - **Old temporary files**: your own `%LOCALAPPDATA%\Temp`, older than 7 days and not in use - **not ticked**

  Never touched: Windows, Program Files, ProgramData, other users, AppData (except your own Temp), the Recycle Bin's folders, game
  libraries (Steam / Epic / Xbox / GOG / EA / Ubisoft / Battle.net ... and the libraries Find duplicates already knows), files in use,
  hidden system files, and cloud placeholders - online-only files are never even opened, so nothing is downloaded.
- **Apply** asks once more ("Free 3.2 GB from Downloads? Move 18 items to the Recycle Bin ..."). Every removal goes through the
  **Recycle Bin**: Windows' copy engine with `FOFX_RECYCLEONDELETE`, one item at a time, and a progress sink that **refuses any item
  Windows would delete for good** (no `TSF_DELETE_RECYCLE_IF_POSSIBLE` - too big, a drive without a bin, the bin turned off). Such an
  item is **skipped and listed** - there is no fall-back to a permanent delete. Moves never overwrite.
- **Result**: "Moved 42 files into 5 folders · 1.8 GB to the Recycle Bin" with **Undo** - files move back (a name taken meanwhile gets
  " (2)"), the folders Tidy up made go away again if they're empty, and the recycled items are restored through the Recycle Bin's own
  Restore. **History** keeps the last 20 tidies (in `tidy-history.json`, so Undo still works after a restart); each can be undone.
- **Keep sorting new downloads** (off by default; in Tidy up for Downloads, and Ctrl+K): files that arrive in Downloads **after you turn
  it on** are sorted by type once they're a minute old and aren't a download in progress - never while a game is running - with a
  small notice and **Undo** after each batch.
- The **suggestion bar** shows above Downloads / Desktop with 12+ loose files (other folders: 60+ loose files of several kinds, never in
  a project). Its **x** hides it for that folder for good (remembered in settings).
- Tests run on a made-up PC inside the test folder and a **fake** Recycle Bin - never real files, the real bin, Downloads or OneDrive.
  `HallowFiles.exe --snap <folder> --only tidy` draws just the Tidy up views (made-up data).

## What's new in 1.5 - a cleaner, calmer look

- **A cleaner, calmer look matching Hallow Hub** (2.28): fewer lines and boxes, one accent used sparingly, light and dark both
  first-class. Nothing was removed - every action, shortcut, setting, the pipe and `status.json` work as before.
- **Toolbar**: quiet ghost buttons. New folder, Cut, Copy, Paste, Rename and Delete stay on the left with **Sort** and **View** menus
  (View: details / icons, preview pane, dual pane, folder sizes, what's using space). On the right only **Preview**, **More** (Undo,
  Bulk rename, Compress to .zip, Compare folders, Find duplicates, the command palette) and **Settings**. Menus show their shortcuts.
- **Tabs** are text with the accent underline on the open one (in dual pane, the active pane's tab is the one underlined - no frame).
- **Sidebar** on a lighter surface with quiet rows: grey icons, small UPPERCASE section labels, space instead of divider lines.
- **File list**: no column lines, slightly taller rows with a soft hover, rounded selection; the path and filter boxes are quiet fields.
- **Details pane** and **Home** cards without outlines; the **Recycle Bin** has a page title, quiet actions and **Restore** as the one
  filled button; dialogs' lists lose their borders.
- **Progress** (copies, moves, folder sizes) is a slim bar along the bottom of the window instead of a floating card.

## What's new in 1.4 - a better Recycle Bin

- **Search and filter the Recycle Bin**: type in the filter box to narrow by name, and pick from the bar at the top of the view -
  **when** it was deleted (today = since midnight, this week = the last 7 days, older than a week), **what kind** (pictures, video,
  music and audio, documents, archives, folders), **how big** (under 1 MB, 1 - 100 MB, 100 MB - 1 GB, over 1 GB) and **where from**
  (each drive or share the items came from, then the folders most items came from). Filters combine; "Clear filters" shows everything
  again. **Sort** by date deleted (newest or oldest first), size (biggest first - folders are sorted with files here, by the size
  Windows reports for them), original location, name or type - from the bar or the column headers.
- **Preview and quick look** for deleted items (the preview pane, or **Space**): pictures, text and code, video / audio (paused and
  muted), zips' contents, PDFs / Office files through Windows' preview handlers, and a deleted folder's contents. They're read straight
  from the bin's own copy - the item's **`$R` file**, which is the shell item's parsing path (`C:\$Recycle.Bin\<SID>\$R....ext`) -
  opened **read only** (`FileAccess.Read`, sharing read / write / delete, never a write handle). Nothing is restored to show it.
- **Restore to...** (bar button, right-click - including "Restore to the other pane" in dual pane - and the palette): the selected
  items go into a folder you choose, under their original names. **How**: Hallow takes the bin's **own shell items** (children of the
  Recycle Bin folder `::{645FF040-...}`, matched by parsing name *and* date deleted) and moves them with `IFileOperation::MoveItem` into
  the folder, passing each item's original name. That is what Explorer does when you drag an item out of the Recycle Bin, and Windows
  treats it as a restore: the Recycle Bin's own shell folder handles the move, so the item's `$R` data lands under its real name and its
  `$I` record is removed by Windows - the bin stays consistent. Windows' own dialogs handle name clashes ("Replace or skip"), elevation
  and progress, and Explorer's undo record is added (`FOFX_ADDUNDORECORD`). The alternatives were turned down: the shell's Restore
  followed by a second move would first put things back in their old folder (clashing with what's there now, and recreating folders
  that were deleted), and moving the raw `$R` file and deleting its `$I` record by hand would be Hallow editing Windows' private bin
  format. Hallow never writes, moves or deletes anything inside `$Recycle.Bin` itself.
- **Undo last delete** (**Ctrl+Shift+Z**, the bar's "Undo delete", right-click in the bin, or the palette - from any folder): the
  newest items in the Recycle Bin that were deleted together - the newest one and every item deleted within **5 seconds** of the one
  before it, so a long delete of many files is one batch - come back to where they were deleted from (Windows' own Restore verb). It
  works for **items deleted in Explorer** or any other app too, because it reads the bin, not Hallow's history. First it **shows what
  will come back** (names, original folders, total size, how long ago) and does nothing unless you choose Restore.
- **Big-delete warning**: when Hallow itself is about to move **more than 1,000 items or 10 GB** to the Recycle Bin (Delete key, the
  menu, the palette; everything inside selected folders counts, links / junctions not followed, counting stops after 1.5 s and then says
  "at least"), it asks first with the count and size. Small deletes never ask. Both limits and the warning itself are in Settings >
  General > RECYCLE BIN (and the palette). Shift+Delete isn't affected (Windows asks for that).
- **Auto-clean (opt-in, off by default)**: "Empty items deleted more than **30** days ago" (days configurable). It runs **at most once
  a day** (not again within 24 hours), only while Hallow Files is open (a first look 3 minutes after it starts, then every 30
  minutes), **never while a game is running** (the same check as Find duplicates, asked before listing and again just before
  deleting - a skipped run tries again later), and only picks items **strictly older** than the limit by their date deleted - anything
  newer, or without a date, is never touched. It deletes exactly those items with the shell's own delete of each bin item
  (`IFileOperation::DeleteItem` on the bin's shell items, matched by parsing name and date deleted, no dialogs) and shows a one-line
  note of what it removed (also kept in Settings and the bin's bar).
- **Per-drive sizes** at the top of the Recycle Bin view: items and size for each drive (and network share) the bin holds, with
  **Windows' maximum size** for that drive's bin when it can be read (`HKCU\...\Explorer\BitBucket\Volume\{volume GUID}` -
  `MaxCapacity`, read only) and a small bar of how full it is; a drive whose bin is turned off ("remove files immediately") says so.
- **Palette (Ctrl+K)**: Undo last delete, Restore Recycle Bin items to..., Open the Recycle Bin, "Recycle Bin: deleted today / this
  week / older than a week / only pictures / video / ... / over 100 MB / clear filters", "Recycle Bin: sort newest deleted first /
  biggest first / by original location", and the auto-clean and big-delete settings.

## What's new in 1.3

- **Phones and cameras (MTP / PTP)**, read only: connected devices show under **PHONES AND CAMERAS** in the sidebar (and the Home
  arrow's menu) through the **Windows Portable Devices API** (`IPortableDeviceManager` / `IPortableDevice` /
  `IPortableDeviceContent` / `Properties` / `Resources`, hand-declared COM interfaces). Browse a device's storages and folders like any
  folder (paths look like `mtp:\Pixel 8\Internal shared storage\DCIM\Camera`; breadcrumbs, tabs, sort, filter, details / icons).
  Rows appear as the device answers. **Thumbnails** are the device's own (`WPD_RESOURCE_THUMBNAIL`) when it has one, else the file
  type's icon. **Copy to PC** (banner button, right-click, the palette, **F5 to the other pane**, Ctrl+C for small selections, drag
  out): the device is read into Hallow's staging folder - with progress (bytes of total) and a stop button in the progress panel -
  then copied into the PC folder with the same `IFileOperation` copy as everything else. **Name clashes are asked by Hallow first**:
  Replace / Skip / Keep both ("IMG_0001 (2).jpg"), optionally for every clash. Opening, previewing and quick look use a temp copy.
  Devices are opened with **GENERIC_READ only**, and the device layer has no write or delete call at all - **copying to a phone and
  deleting on a phone are not in 1.3** (see Honest limits). The list refreshes when Windows reports a device change
  (`WM_DEVICECHANGE`). Removable drives that Windows also lists as portable devices are left out (they're drives already).
- **Command palette (Ctrl+K**, or More > Command palette): every toolbar / menu action, view and sort, the on/off settings, light / dark,
  tags (show / tag the selection), workspaces (open / update / delete), and every place - Home, known folders, drives, phones, pins,
  recent folders - in one list. **Fuzzy matching** ("nf" -> New folder, "prev pane" -> Preview pane, "docs" -> Documents): letters in
  order, weighted for word starts, runs and prefixes. Each row shows its shortcut; Enter runs it, Up / Down / PageUp / PageDown
  choose, Esc closes; Ctrl+Enter on a place opens it in a new tab.
- **.7z / .rar / .tar / .gz (.tgz, .bz2, .xz) as folders**, read only, **when 7-Zip is installed**: Hallow finds `7z.exe` from 7-Zip's
  own registry values / App Paths entry (only read) or its usual install folder - nothing is downloaded or bundled. Listing is
  `7z l -slt` (UTF-8, cached for the last few archives); opening a file extracts just that one to the temp folder; Extract all / here
  / selection / F5 go through a private work folder in staging (an exact list file, no wildcards) and then the same `IFileOperation`
  copy as zips. A `.tar` inside a `.gz` opens as a folder in turn. Without 7-Zip these files open with their own app, the preview
  pane says how to browse them, and opening one shows a short note.
- **Find duplicates** (More menu, palette): in the current folder tree or a whole drive (a drive scan leaves out Windows, Program Files,
  ProgramData, `$Recycle.Bin` and System Volume Information). Files are grouped by size, then a **quick SHA-256 of the first and last
  64 KB**, and only the files still alike get a **full SHA-256**; online-only cloud files are skipped (reading would download them)
  and hard links to the same file count once. Runs at Windows' **background I/O priority**, can be stopped, and **pauses while a game
  is running** (full-screen / Direct3D, or a program from a Steam / Xbox / Epic / Riot / `<drive>:\Games` folder). Results are grouped
  (biggest waste first) with **Keep newest / Keep oldest / Keep the ones in this folder** helpers and per-file checkboxes;
  **deleting only goes to the Recycle Bin** (`IFileOperation`), after a confirmation that says how many files and how much space -
  and one copy of every group always stays, even if you tick them all.
- **Video and audio** in the preview pane and quick look (WPF `MediaElement` / Media Foundation): it opens **paused on the first frame,
  muted**, and never starts by itself - play / pause, a position bar, the time, and a mute toggle (unmuting lasts until Hallow Files
  closes). Files on a phone or inside an archive play from a temp copy (up to 128 MB). The media details stay underneath.
- **Workspaces**: save the open tabs of both panes (and whether the dual pane is on) under a name - the **+** next to **WORKSPACES**
  in the sidebar, or the palette. One click (or Ctrl+K) puts them back in the window; the tabs they replace can be reopened with
  Ctrl+Shift+T. Right-click a workspace to update it with the open tabs or delete it. Kept in `settings.json`.
- **Git column**: in folders inside a Git working tree (Hallow looks upward for `.git`, local drives only) a **Git** column shows
  `M` / `A` / `D` / `R` / `??` / `U` badges - a folder's badge sums up what changed inside it. It runs
  `git --no-optional-locks status --porcelain=v1 -z --untracked-files=normal -- <folder>` with **git.exe from PATH**, read only (it
  doesn't even refresh git's index file), below normal priority, off the UI thread, with a 5-second limit; it runs again (debounced)
  when the folder's watcher sees changes. **Without git on PATH the column never appears**; outside a repository it isn't offered.
- Smaller: the progress panel shows "x of y" with a bar for jobs whose size is known; the Home crumb's menu lists phones too.

## What's new in 1.2

- **Colour tags** on files and folders: right-click > **Tags** > Red, Orange, Yellow, Green, Blue, Purple, Grey (several per
  item; "Remove all tags"). Shown as dots after the name (details) or on the thumbnail (icons). Kept in
  `%APPDATA%\HallowFiles\tags.json` - **nothing is written to the files** (no alternate data streams) - keyed by the item's
  **file ID** (`FILE_ID_INFO`: volume serial + 128-bit ID), so a tag **survives renames and moves on the same drive**: Hallow's
  own renames / moves update it at once; changes made in Explorer or other apps are found again by ID (`OpenFileById` +
  `GetFinalPathNameByHandle`) when you open the tags. A deleted file loses its tags; a drive that isn't plugged in keeps them.
  **Filter by tag**: type `tag:red` in the filter box (this folder), press Enter for subfolders too, or click a colour under
  **TAGS** in the sidebar (with counts) to see everything with that tag.
- **Compare folders** (More menu, in dual pane): the folders in the two panes by **name, size and date** (times within 2 s count
  as equal - FAT / exFAT / NAS), with every subfolder (on by default) and optionally **the contents** (SHA-256 of files that look the
  same). A list of what differs - newer on the left / right, only on one side, different - with **"Copy newer to the right"** /
  **"Copy newer to the left"**: one-way, copies what's missing or newer on the other side through the same `IFileOperation` copy as
  everything else (Windows' own "Replace or skip" before replacing; undo as usual). **Nothing is ever deleted** on either side.
- **Resize or convert pictures** (right-click a selection of pictures): WIC through WPF's codecs - long side 640 / 1280 / 1920 /
  2560 / 3840 px or 25 / 50 / 75 %, **never bigger**; keep the format or JPG (quality) / PNG / BMP / TIFF / GIF; EXIF rotation
  applied. Made in a staging folder (the originals are only read), then the new **"Resized"** subfolder (your name) is copied next
  to them with `IFileOperation`. Pictures that can't be read are counted, not fatal.
- **Open in Hallow Notes** in the right-click menu for text / Markdown files - **only when Hallow Notes is installed**
  (`%LOCALAPPDATA%\Programs\Hallow Notes\HallowNotes.exe`); it just starts Hallow Notes with the file.
- Fix: trimming the remembered folder views to 500 could keep the wrong folder when two were remembered in the same clock tick
  (it made a 1.1 test flaky).

## What's new in 1.1

- **Zips as folders** (read only, `System.IO.Compression`): Enter on a `.zip` browses it like a folder - subfolders,
  breadcrumbs, sort, filter, preview pane, quick look. Opening a file inside extracts just that file to Hallow's temp folder
  (`%TEMP%\HallowFiles\open`). **Extract all** (into a new folder named after the zip), **Extract here**, extract the
  selection next to the zip or to the other pane (F5), and Ctrl+C (copies a temp copy out) - every extraction is unpacked into a
  staging folder first and then copied with the same `IFileOperation` copy as everything else, so Windows' own "Replace or
  skip" dialog, progress and undo record apply. Names that would land outside the target (`..`, rooted, `C:`) are skipped.
  Hallow Files never writes into a zip. Settings can send zips back to Windows' own zip handler.
- **Compress to .zip** (More menu or right-click) for the selection: built in staging (the files are only read), then copied in;
  the zip is named after the item (or the folder for several) and never replaces an existing file.
- **Cloud status**: a **Status** column (shown by itself in OneDrive folders, or from the column chooser) and a small badge in icons
  view, straight from the attributes the listing already has: `RECALL_ON_DATA_ACCESS` / `RECALL_ON_OPEN` / `OFFLINE` =
  online only (cloud), `PINNED` = always kept on this device (filled check), `UNPINNED` = "Free up space" asked for (grey cloud),
  anything else in a OneDrive folder = available on this device (check). The provider's own **"Always keep on this device"** and
  **"Free up space"** entries are moved to the top of the right-click menu when the shell menu has them - Hallow doesn't sync
  anything itself.
- **More columns**: Date created (free - it's in the same `FindFirstFileEx` record), Dimensions (pictures, videos) and Duration
  (audio, video) from the shell's property system (`IShellItem2` -> the item's property store, read only), on a worker thread,
  **only for rows that are drawn** (1,500 pictures: ~22 read for the first screen). **Column chooser**: right-click the header row.
  Narrow panes drop the less important columns first (Date created, Dimensions, Duration, Type, Status, Date modified).
- **Per-folder view memory**: each folder keeps its view (details / icons), sort and columns (`settings.json`, at most 500
  folders, oldest dropped; Settings can turn it off). Folders with nothing remembered keep the tab's view and sort, with the
  default columns ("Use these columns for new folders" in the column menu changes the default).
- **Quick look**: **Space** opens a big preview over the window - pictures, text and code, PDFs and anything else with a preview
  handler (out of process, like the preview pane), the shell's thumbnail and media details for the rest, a folder's item count.
  Left / Right / Up / Down (Home / End) move through the folder and the selection follows, Enter opens, Esc or Space closes.
- **Recycle Bin view** (sidebar, or type `Recycle Bin` in the address bar): a read-only list through the shell's namespace
  (`::{645FF040-...}` -> `IShellFolder::EnumObjects`, name / original location / date deleted / size from each item's property
  store), with **Restore** (the items' own shell verb, `undelete` - Explorer's Restore) and **Empty Recycle Bin** (Hallow asks
  first, then `SHEmptyRecycleBin`). Right-click shows the items' real shell menu. Hallow never reads or writes `$Recycle.Bin`
  itself.
- **Polish**: Ctrl+click or middle-click a breadcrumb (or a folder in a crumb's menu, a pin, a recent folder) opens it in a new
  tab; **recent files** on Home (files opened from Hallow Files, newest first, at most 20, `settings.json` only); "Open in Hallow
  Find" starts `HallowFind.exe --in "<folder>"` when Hallow Find is 1.1 or newer (checked from its file version - a local process
  start, nothing over the pipe), else it opens Hallow Find with a hint as before.
- Fixed: a second notice in a row could throw (the notice's text block was reused while still attached).

Speed is unchanged (same listing code; numbers below are from 1.1's tests, within run-to-run noise of 1.0's). Browsing a zip with
20,000 entries: its root is listed, sorted and shown in ~155 ms.

## Speed

Numbers from `tests\FilesTests.exe` on a generated folder of **100,000 files + 50 folders** (this PC, NVMe, warm cache):

| What | Median | p95 |
|---|---|---|
| `FindFirstFileEx` walker: first batch | 32 ms | 33 ms |
| `FindFirstFileEx` walker: all 100,050 entries | 97 ms | 140 ms |
| Folder model: first rows on the UI thread | 47 ms | 70 ms |
| Folder model: everything listed, natural-sorted, shown | 247 ms | 298 ms |
| **Window: first rows painted** | **64 ms** | **79 ms** |
| **Window: all 100,050 rows loaded** | **296 ms** | **338 ms** |
| Longest the UI thread was busy during a load | 42 ms | 84 ms |
| Jump to the last row | 2.9 ms | |
| Re-sort 100,000 by date / size / name; type-to-filter | 46 / 68 / 66 ms; 14 ms | |
| Zip with 20,000 entries: root listed, sorted, shown | 154 ms | 156 ms |

Only the rows on screen exist (22 rows for 100,050 entries in details view, ~50 tiles in icons view). A read-only check of
`C:\Windows\System32` (4,957 entries): listed in 3 ms, sorted and shown in 16 ms.

How:

1. **Listing** - `FindFirstFileEx(FindExInfoBasic, FIND_FIRST_EX_LARGE_FETCH)` on a background thread (no 8.3 names, big
   buffers). The first ~250 entries (or whatever arrived in 15 ms) are shown at once; the walker thread then sorts everything
   and builds the name lookup itself, so the UI thread only swaps one list for another.
2. **The list** is a plain `IList` raising Reset / Add / Remove, shown by a `ListView` with recycling virtualization
   (details) or a virtualizing wrap panel (icons). A row's date, type and size text are made when the row is first drawn.
3. **Natural sort** like Explorer ("file2" before "file10", case ignored) - matches Windows' `StrCmpLogicalW` on 4,000 random
   letter / digit / space names; letters and digits compare ordinally, anything else falls back to the current culture for
   that character pair. 100,000 names sort in ~100 ms. Folders first.
4. **Live updates** - a `FileSystemWatcher` per open folder; events are merged every 120 ms and each changed name is looked at
   again on disk (so repeated or out-of-order events don't matter). Small changes insert / remove single rows in sorted
   place; a burst (1,000 new files in the test) rebuilds once; a watcher overflow re-lists the folder.
5. **Icons and thumbnails** never block: small icons come from `SHGetFileInfo`, shared per extension (one icon for every
   `.txt`; per file for exe / lnk / ico / url and folders with a `desktop.ini`); thumbnails come from
   `IShellItemImageFactory` (the same thumbnails and cache Explorer uses). Only rows on screen ask, newest first, on STA
   worker threads; 3,000 thumbnails are kept.

## Features

### Windows, tabs, dual pane
- **Tabs** per pane: Ctrl+T (same folder), Ctrl+W, Ctrl+Tab / Ctrl+Shift+Tab, Ctrl+Shift+T reopens the last closed tab,
  middle-click closes, drag a tab to reorder. Middle-click (or Ctrl+click in the sidebar) opens a folder in a new tab.
- **Session**: every window's tabs (folder, view, sort), dual pane, preview, size and position come back at the next start
  (`session.json`; Settings can turn it off). Searches aren't saved.
- **Dual pane** (F4): two panes with their own tabs. Tab switches pane; **F5 copies** and **F6 moves** the selection to the
  other pane (asks first - Settings can turn that off). In single-pane mode F5 refreshes, like Explorer.
- **Multiple windows**: Ctrl+N, or "New window" in Hallow Hub's menu.

### Address bar, navigation, filter, search
- **Breadcrumbs**: click a part to go there; the arrow after a part lists the folders inside it (the current one in bold);
  the arrow after Home lists the drives. Click the empty part (or Ctrl+L / Alt+D) for a text box: paths, `%ENVVARS%`,
  `shell:Downloads`-style names, and a file path (opens its folder with the file selected). Esc cancels.
- **Back / Forward / Up** buttons, Alt+Left / Right / Up, mouse back / forward buttons, Backspace = up. Going up selects the
  folder you came from.
- **Filter box** (Ctrl+E / Ctrl+F): typing filters the current folder instantly (`*` and `?` work). Typing in the list goes
  there too (Settings: or jump to the name like Explorer).
- **Search** (Enter in the filter box): everything under the current folder whose name contains every word (or matches a
  wildcard). If **Hallow Find's index** (`%LOCALAPPDATA%\HallowFind\index.bin`) covers the folder it's read - read only, never
  locked or written - for instant results, and results that are no longer on disk are dropped (the index is saved every few
  minutes, so it can be a little behind). Otherwise the tree is walked at background priority (junctions never followed),
  results streaming in. Up to 20,000 results, with a Folder column. Esc / Back returns to the folder.
- **Search inside files (1.11)**: `content:words` (or Shift+Enter) - files whose text has every word, from Windows Search's index
  when it covers the folder, else read by Hallow in the background (binaries, files over 50 MB and online-only files skipped).

### Sidebar and Home
- **Home**: pinned folders (default: Desktop, Downloads, Documents, Pictures; "Pin to Home" on any folder), recent folders
  (the last 24 you opened in Hallow Files - kept only in `settings.json`), drives with free space.
- **Sidebar**: Home; Desktop, Downloads, Documents, Pictures, Music, Videos from `SHGetKnownFolderPath` (so OneDrive-redirected
  folders are where Windows says); **Hallow Captures** (Hallow Capture's save folder - its own setting, or
  `%USERPROFILE%\Hallow Captures` - shown when it exists); OneDrive; **drives** with free-space bars (red past 90%);
  **network locations** as Windows lists them (mapped drives and the Network Shortcuts folder) plus the shares you add with the
  **+** next to NETWORK (1.7) - nothing is scanned or browsed for. Drop files on a sidebar folder to copy / move them there;
  right-click shows its shell menu (a location you added has its own: Connect, Rename, Remove).

### File operations (Windows' copy engine)
- Copy, move, delete, rename and new folder all go through **`IFileOperation`** with `FOF_ALLOWUNDO` +
  `FOFX_ADDUNDORECORD` + `FOFX_SHOWELEVATIONPROMPT`: Windows shows its own progress dialog for long operations, its own
  "Replace or skip files" dialog, its own admin prompt for protected folders - and Explorer's Ctrl+Z knows about them.
- **Delete** = Recycle Bin (`FOFX_RECYCLEONDELETE`). **Shift+Delete** = permanent, without `FOF_NOCONFIRMATION`, so Windows
  asks first. Pasting into the same folder makes "name - Copy" (`FOF_RENAMEONCOLLISION`), like Explorer.
- **Hallow progress panel** (bottom right) from `IFileOperationProgressSink`: percent, items done, the current file, and a
  stop button (what's done stays done). Folder-size calculations show there too.
- **Undo** (Ctrl+Z, More menu): renames (bulk too), moves, new folders and copies (copies / new folders go to the Recycle Bin -
  never deleted outright). A delete can't be undone from Hallow Files - restore it from the Recycle Bin (or Explorer's undo).
- **New folder** (Ctrl+Shift+N) starts renaming it at once; **F2** renames in place (the name without its extension is
  selected); several selected = bulk rename.

### Right-click: the real shell menu
- **1.11**: Hallow's own short menu comes first (icon row Cut / Copy / Rename / Delete, the everyday entries, tags as dots);
  **Show more options** / Shift+F10 / Shift+right-click open the full menu described here.
- Items: the folder's `IShellFolder.GetUIObjectOf(IID_IContextMenu)`; background: `CreateViewObject` - so **Open with, Send
  to, 7-Zip, Git, antivirus scans, "Give access to", New >** and every other shell extension are there. Owner-drawn
  submenus get `WM_INITMENUPOPUP` / `WM_DRAWITEM` / `WM_MEASUREITEM` / `WM_MENUCHAR` via `IContextMenu2` / `IContextMenu3`.
  Shift+right-click adds the extended verbs.
- Hallow's own items on top: **Copy path** (Ctrl+Shift+C), **Open in Terminal** (Windows Terminal, else PowerShell), **Open in
  Hallow Find**, **Calculate folder size**, **Pin to Home**, Open in new tab, Bulk rename, Open the folder it's in (search
  results). The menu's own Rename / Delete / Cut / Copy / Paste go through Hallow's code (same undo and progress panel);
  everything else is invoked by the shell.

### Thumbnails and the preview pane
- **Icons view** with thumbnails (Ctrl+Shift+2; details Ctrl+Shift+6) - pictures, videos, PDFs, anything Windows has a
  thumbnail for.
- **Preview pane** (Alt+P): pictures (WPF / Windows Imaging codecs, so HEIC / WebP / AVIF work when Windows has the codec,
  else the shell thumbnail) with their dimensions; **text and code** in a monospace view (first 256 KB; binary files are
  detected); media details from the shell's property system (length, frame size, artist, bit rate, pages); and - when
  "Use Windows' preview handlers" is on - **PDFs, Office files and anything with a registered `IPreviewHandler`**, created
  out of process (`CLSCTX_LOCAL_SERVER`, the way Explorer's `prevhost.exe` does) so a broken handler can't take Hallow Files
  down. Online-only OneDrive files aren't previewed (that would download them).

### Folder sizes and "What's using space here"
- **Calculate folder size** (right-click, or the preview pane) adds up one folder in the background - result in a notice and
  the Size column, stop button in the progress panel.
- **Size column** (View menu): every folder in the list, one at a time, at Windows' background priority; cancelled when you
  leave the folder.
- **What's using space here** (View menu): biggest first, files and folders mixed, with each item's share of the folder.
- Sizes are real lengths (Explorer's "Size", not "Size on disk"); junctions and symbolic links count as nothing and are never
  followed.

### Bulk rename
- Find / replace (plain or **regular expression**, match case), **case** (lower / UPPER / Title), **numbering** with a pattern
  (`{name} {n}`, start, step, digits), with or without the extension.
- **Every row is previewed and checked** before anything changes: invalid characters, reserved names (CON, NUL...), trailing
  dots / spaces, two rows ending up with the same name, a name that's already taken. Red rows block Apply.
- Apply = one `IFileOperation` rename batch; names that swap (a -> b, b -> a) or shift go through temporary names first.
  **Ctrl+Z renames everything back.**

### Drag and drop, clipboard
- **Drag out** to Explorer, the desktop, mail, chat, editors: Windows gets the shell's own data object for the items
  (`CF_HDROP`, Shell IDList Array, ...).
- **Drop in** from anywhere that gives files (`CF_HDROP`): Explorer's rules - same drive moves, another drive copies, Ctrl
  copies, Shift moves; dropping on a folder row (or a sidebar folder) puts it there. Into its own folder / a folder into
  itself is refused.
- **Copy / cut / paste interoperate with Explorer** (`CF_HDROP` + `Preferred DropEffect`: cut in one, paste in the other).
  Clipboard content that isn't files (from a zip folder, a phone...) is pasted by the shell's own "paste" verb.

### Keyboard (Explorer-compatible)

| Key | Does |
|---|---|
| Enter / Ctrl+Enter | open / folders in a new tab |
| F2 | rename in place (several selected: bulk rename) |
| Ctrl+Shift+N | new folder (then rename it) |
| Alt+Enter | Properties (Explorer's own sheet, `SHObjectProperties`; several items: the shell's multi-item sheet) |
| Ctrl+C / Ctrl+X / Ctrl+V | copy / cut / paste (works with Explorer) |
| Delete / Shift+Delete | Recycle Bin / permanently (Windows asks) |
| Backspace, Alt+Up | up |
| Alt+Left / Alt+Right | back / forward |
| Ctrl+L, Alt+D | type a path |
| Ctrl+E, Ctrl+F | filter / search box (Enter searches subfolders) |
| Ctrl+T / Ctrl+W / Ctrl+Tab / Ctrl+Shift+T | tabs |
| Ctrl+N | new window |
| F4 | dual pane; then Tab switches pane, F5 copies, F6 moves to the other pane |
| F5 (single pane), Ctrl+R | refresh |
| Alt+P | preview pane |
| Space | quick look (then arrows move, Enter opens, Esc / Space close) |
| Ctrl+Shift+C | copy path |
| Ctrl+Shift+6 / Ctrl+Shift+2 | details / icons view |
| Ctrl+Z | undo the last rename / move / copy / new folder |
| Ctrl+Shift+Z | undo last delete (1.4): the newest items deleted together come back from the Recycle Bin - shown first |
| Esc | clear the filter, leave a search, clear the selection |
| Ctrl+K | command palette (1.3): every action, setting, tag, workspace and place |

### "Open folders with Hallow Files" (optional, off)
Windows has no "default file manager" setting. Settings > **Open folders with Hallow Files** explains what can be done and
has **one button the user presses** - nothing changes otherwise, ever. It writes per-user values only
(`HKCU\Software\Classes`, no admin), after saving whatever was there:

| Key | Value |
|---|---|
| `Directory\shell` | (Default) = `open` |
| `Directory\shell\open\command` | (Default) = `"<exe>" "%1"`, `DelegateExecute` = `""` |
| `Drive\shell`, `Drive\shell\open\command` | the same, for drive roots |
| optional: `CLSID\{52205fd8-...}\shell\opennewwindow\command` | Win+E and "This PC" |

`Folder\shell` is deliberately **not** touched: "Folder" also covers the Recycle Bin, Control Panel, phones, Libraries and
other virtual folders Hallow Files can't show - those keep opening in Explorer. **Undo - use Explorer again** restores exactly
the saved values and removes only the keys Hallow Files created; the uninstaller runs the same undo
(`HallowFiles.exe --undo-default-fm`) and then removes any remaining per-user command that still points at `HallowFiles.exe`.
Anything Hallow Files is handed that isn't a real folder (`::{CLSID}`, `shell:`) goes to Explorer. During development and in
tests this is only ever exercised against a fake registry.

## Honest limits (vs Explorer)

- **No general shell namespace browsing.** Hallow Files shows real folders on disks and network shares, zips (and, with 7-Zip
  installed, 7z / rar / tar / gz - read only), phones and cameras over MTP (read only) and the Recycle Bin. Not shown (they open in
  Explorer): Control Panel, Libraries, "This PC", Network browsing, FTP / WebDAV namespaces, cloud providers' virtual folders that
  aren't backed by a disk path. Without 7-Zip, 7z / rar / tar open with their own app.
- **Phones and cameras (1.3) are read only**: you can browse and copy files **off** a device, but not copy **to** it, rename, make
  folders or delete on it - writing through WPD couldn't be tested against a real phone for this release, so it isn't shipped
  (use Explorer for that). The WPD code was checked against a fake device layer in the tests; on this PC no portable device was
  connected for a real check, so the real-device listing / copy is the least-proven part of 1.3. Listing asks the device for each
  item's properties one by one (no bulk WPD calls), so a folder with thousands of photos fills in over several seconds (rows appear
  as they come). Two items with the same name in one device folder show once. A locked phone or one set to "charging only" shows
  an empty or "isn't connected" folder - unlock it and choose "File transfer". There's no live update while a device folder is open
  (F5 refreshes), search (Enter) doesn't look through devices, and files are previewed / opened from a temp copy (preview: up to
  32 MB, media 128 MB).
- **7z / rar / tar / gz (1.3)** need 7-Zip installed and are read only like zips; a `.tar.gz` / `.tgz` opens straight to its files up
  to 512 MB (1.12), a bigger one shows the `.tar` inside first. Extract progress is the size unpacked so far.
- **Passwords (1.12)** need 7-Zip too, also for zips. Tested with 7-Zip 25.01 and 26.01 on 7z and zip; protected `.rar` files weren't
  tested (nothing free can make one), and a very old 7-Zip may not take letters outside plain ASCII in a password. A file you open
  from a protected archive is an unprotected temp copy, like from any archive, and is cleared after at most 2 days. A zip with
  protected files can't be changed.
- **Two-way sync (1.12)**: a pair that isn't saved never deletes, it only copies. Junctions, links, online-only cloud files and hidden
  system files are left out (the list says which). A file renamed on one side is a deletion plus a new file. Hallow Files never
  empties `.hallow-sync-old` by itself; *Old copies...* in the sync window does (1.13), for good. It was tested on this PC's own drive with made-up missing, swapped and unreadable drives,
  not on a real NAS or FAT stick. Nothing runs by itself: a sync starts only when you press it.
- **Find duplicates (1.3)** compares contents only (names don't matter); it lists up to 400 groups in the window (the helpers mark
  all of them), skips online-only cloud files and protected OS files, and a whole-drive scan leaves out Windows / Program Files /
  ProgramData. Files changed between the scan and deleting aren't re-checked - scan again if you've been editing. Deleting is
  Recycle Bin only (files the Recycle Bin can't take - on some network shares - are refused by Windows' own dialog).
- **Media preview (1.3)** plays what Windows' Media Foundation can play (MP4 / H.264 / HEVC with the extension, MP3, AAC, WAV, WMA,
  FLAC on Windows 10+...); MKV / WebM / Opus may not play without codecs - then it says "can't play" and the media details still
  show.
- **Git column (1.3)** needs `git.exe` on PATH; the watcher only sees the open folder itself, so changes deeper down (or a commit made
  elsewhere) show after F5 or the next change in that folder. Deleted files have no row to badge. Network shares aren't searched
  for `.git`.
- **Workspaces (1.3)** keep folders, view and sort per tab - not searches, scroll position or selection; a workspace replaces the
  window's tabs (it doesn't open a new window).
- **Changing a zip (1.11) rewrites the whole zip** (every entry is unpacked and packed again into a new zip), so a big zip takes a
  while and needs room for a second copy in `%TEMP%`; only `.zip` files can be changed, the old zip has to be able to go to the
  Recycle Bin (not on network shares or drives without one), an encrypted entry stops the change, and a zip's comments aren't
  kept. 7z / rar / tar / gz stay read only. Encrypted zips and
  zips Windows' `System.IO.Compression` can't read show an error; a file opened from a zip is a temp copy (saving it doesn't
  change the zip). Search (Enter in the filter box) doesn't look inside zips; the filter does. Drag-and-drop out of a zip hands
  over temp copies (files up to 256 MB); files dropped into a zip (1.11) are copies - the originals stay.
- **Cloud status is from attributes only**: no sync progress, errors or "syncing" state (those live in the provider's own shell
  overlay, which Hallow Files doesn't load), and the "available on this device" check is shown only in OneDrive folders (from
  the `OneDrive*` environment variables) - other providers' folders show online-only / pinned states but no plain check. No
  other overlay icons (Git / Dropbox badges). "Always keep" / "Free up space" are the provider's own menu entries, so they're
  only there when the provider's shell extension offers them.
- **Recycle Bin**: restoring or emptying is Windows' own work (the items' Restore verb, `IFileOperation` on the bin's own items,
  `SHEmptyRecycleBin`); there's no live update while it's open (F5 refreshes; it also refreshes after Restore / Restore to / Undo
  last delete / Empty / the right-click menu / auto-clean). Items can be previewed (1.4) but not opened from there (restore them
  first), and searches (Enter) don't include it - the filter box and the bar's filters do.
- **Recycle Bin 1.4 limits**: the bin's restore / delete paths (Restore to..., Undo last delete, auto-clean) were **never run
  against the real Recycle Bin during development** - on purpose: every rule was tested on a fake bin with real `$R` / `$I` files in
  the test folder, and the real bin was only listed once, read only (counts). Restore to... relies on the Recycle Bin's shell folder
  accepting a move of its items (as it does for a drag out in Explorer). "Undo last delete" knows *when* things were deleted, not
  *who* deleted them, so it brings back the newest batch whoever made it, and two separate deletes less than 5 seconds apart count as
  one (the confirmation lists them). Items deleted on a network share or a drive with its bin turned off never reach the bin, so they
  can't come back. The big-delete warning covers Hallow's own deletes only (not Explorer's, and not Find duplicates, which asks
  anyway), and a huge folder is counted for at most 1.5 s ("at least ..."). Auto-clean needs Hallow Files open, uses the Recycle
  Bin's dates (a clock change can shift them), and won't run more than once in 24 hours even if you change the days. Windows' maximum
  size is shown only where the registry has a value for that volume; network shares show none. Previews of big deleted files follow
  the usual preview rules (text: the first 256 KB, quick look 512 KB).
- **Dimensions / Duration** come from Windows' property handlers: types Windows has no handler for stay blank, and sorting by them
  only orders rows whose values have been read (rows that have been on screen).
- **The short menu (1.11) is Hallow's own**, not Windows 11's (that menu isn't public API): other apps' entries (7-Zip, Git, the
  OneDrive "Always keep on this device" / "Free up space" entries ...) are under Show more options. Modern packaged-app entries that
  only exist in Windows' own compact menu (some Store apps' `IExplorerCommand` items) may be missing from both.
- **Search inside files (1.11)**: Windows Search's index only has the text of file types it has a filter for (code files without
  one aren't found through it - turn the index off in Settings to read the files instead) and matches whole words; Hallow's own
  reading finds any substring but skips binaries, files over 50 MB and online-only files, and doesn't look inside zips, PDFs or
  Office documents (they're compressed).
- **Columns**: Name, Tags (1.7), Status, Date modified, Date created, Type, Size, Dimensions, Duration (plus Folder in search results) - not
  Explorer's full property list, and no grouping. View memory is per folder path (a renamed or moved folder starts fresh).
- **Drops of virtual files** (Outlook attachments, items dragged out of a zip in Explorer, phone photos) aren't accepted - only
  real files (`CF_HDROP`). Pasting them works through the shell's own paste.
- **Undo** (Ctrl+Z) covers what Hallow Files did in this session; a delete is undone with **Undo last delete** (Ctrl+Shift+Z, 1.4),
  from the Recycle Bin, or Explorer's own Ctrl+Z, which sees Hallow's operations thanks to `FOFX_ADDUNDORECORD`.
- **Preview handlers** depend on what's installed (Office for Word / Excel / PowerPoint, Edge or a PDF reader for PDFs) and are
  hosted out of process only; a handler that only works in-process is not used. They can't be shown in `--snap` pictures.
- **Search** matches names only (not file contents or properties); the Hallow Find index can be a few minutes behind (results
  are checked against the disk, but files created since the last index save are only found by the walker).
- **Natural sort**: punctuation between names can order slightly differently from Explorer (letters and digits match).
- **Opening .lnk shortcuts** to folders navigates inside Hallow Files; other links open with Windows as usual.
- **"Open in Hallow Find"** scopes the search to the folder only with Hallow Find 1.1 or newer (`--in`); older versions just open,
  with a hint to add `in:<folder>` (Hallow Find deliberately takes no file names over its pipe - see below).
- **Tags (1.2)** follow a file by its ID on the same volume. Copying a file (or moving it to another drive) makes a new file
  without tags; some programs save by writing a new file and deleting the old one, which also drops the tag. Renames done in
  other apps are picked up when you open the tags (sidebar) or Hallow renames something, not instantly. FAT / exFAT drives give
  IDs that can change. Tags don't show in Explorer or other apps, and a tag view covers the folder the tagged items share (one
  drive at a time when they're spread over several). Your own tag names (1.7) are per PC (`settings.json`), seven at most - one per
  colour; there are no free-form tags.
- **Compare (1.2)** is by name, size and date (contents only when asked); it doesn't detect renames or moves, and lists up to
  200,000 items. "Copy newer" never deletes and replaces older files only after Windows' own "Replace or skip".
- **Mirror (1.7)** works from the last comparison (compare again if you changed things since); a file changed between the compare
  and Mirror is still replaced as listed. It's one direction at a time (no two-way merge). Removals need a Recycle Bin, so on a
  network share (which has none) nothing is removed or replaced - only new items are copied - and the skipped list says why. Undo
  restores through the Recycle Bin, so it can only bring back what's still there; the copies Undo takes away also go to the Recycle
  Bin (you may want to empty them later). Mirroring was tested on a fake Recycle Bin only (like Tidy up).
- **Network locations (1.7)** are SMB shares and mapped drives only - no FTP, SFTP or WebDAV (see What's new). Hallow never stores a
  password: a share that needs one shows an error until you Connect (Windows asks) or connect in Explorer. An unreachable share
  can take Windows a while to give up on when you open it (the folder shows its error then). The Connect prompt and Map Network
  Drive were never opened during development (tests can't reach them), only the path rules and the sidebar.
- **Zips** (1.1 / 1.7): Extract to... goes straight into the folder you pick (no extra subfolder - name one in the picker if you
  want one).
- **Resize (1.2)** writes only what Windows has encoders for (JPG, PNG, BMP, TIFF, GIF - not WebP / HEIC / AVIF), keeps the first
  frame of animated GIFs, and doesn't copy camera / GPS metadata or colour profiles.
- Not code-signed (like the rest of the family): SmartScreen may warn on first start.

## Privacy and safety

- **tags.json** (1.2) holds each tagged item's path, file ID and colours, on this PC only; `status.json` has only a count
  (`taggedItems`). Your tag names (1.7) are in `settings.json` (`TagNames`).
- **Network locations** (1.7): `settings.json` (`NetPlaces`) keeps each one's path and name - never a user name or password;
  passwords are Windows' own business (its prompt, its Credential Manager). `status.json` and the pipe never name a location.
- **Mirror** (1.7) writes what it copied and recycled (paths) to `tidy-history.json` (last 20), on this PC only, for Undo.
- **Two-way sync** (1.12): `sync-pairs.json` has the saved pairs (names and folders), `sync\<id>.txt` the names, sizes and dates of
  their files after the last sync - on this PC only, removed with *Forget pair*. **Archive passwords** (1.12) are never written anywhere.
- **Search inside files** (1.11) asks Windows Search (on this PC) one read-only question, or reads the files itself; nothing is
  saved and no word you search for is written anywhere. **Changing a zip** (1.11) builds the new zip in `%TEMP%\HallowFiles\stage`
  (removed straight after) and keeps the old one in the Recycle Bin; the Undo record lives in memory only.

- Nothing leaves this PC. `status.json` and the pipe carry **counts only** (windows, tabs, dual-pane windows, operations
  running / done, undo steps, whether Hallow Find's index exists, whether it opens folders) - never a file name, folder or
  path. Folders can come **in** over the pipe (`open <folder>`, used when a second `HallowFiles.exe` hands its folder over).
- Crash reports (`%APPDATA%\HallowFiles\crashes`, newest 20) have paths removed from error messages.
- Recent folders, recent files, pins and each folder's remembered view live in `settings.json` on this PC only. So do
  workspaces (1.3: the folders of their tabs). Phone folders aren't added to recent folders.
- Phones (1.3): files copied off a device go through `%TEMP%\HallowFiles\stage` (removed as soon as the copy is done) and are
  opened / previewed from `%TEMP%\HallowFiles\open`; nothing is written to the device. `status.json` gets no device count or name.
- Recycle Bin (1.4): previews read the bin's `$R` copies read only; Windows' maximum bin sizes are read from the registry, never
  written. Auto-clean is off until you turn it on, and its last run and one-line note are kept in `settings.json`
  (`AutoCleanLast`, `AutoCleanNote` - a count and a size, no names).
- Git (1.3) and 7-Zip (1.3) are only run locally, read only for git (`status`), with Hallow's own arguments - never a shell.
- Files opened from inside a zip are temp copies in `%TEMP%\HallowFiles\open` (removed after two days); extraction and
  compression staging (`%TEMP%\HallowFiles\stage`) is removed file by file as soon as the copy is done.

## Developer notes

- `.\build.ps1` builds `HallowFiles.exe` with Windows' own .NET Framework 4.8 `csc.exe` (C# 5, WPF built in code, `Theme.xaml`
  loaded at run time). `.\build.ps1 -Tests` also builds `tests\FilesTests.exe`; when `..\HallowFind\src\FileIndex.cs` exists,
  Hallow Find's own index writer is compiled into the tests (`FIND_WRITER`) so the reader is tested against the real format.
- `tests\FilesTests.exe` (or `--quick` for 20,000 files): 1124 checks (1.12: `tests\FilesTests112.cs`, `tests\FilesTests112s.cs`. 1.11: `tests\FilesTests111.cs` - content queries, encodings and skips, the grep on a made-up tree and stopping it, a fake Windows Search index plus one harmless read-only question to the real one, zip rewrites, swaps with the old zip going to a fake Recycle Bin and every failure path leaving the zip unchanged, Undo, the window's Delete / rename / New folder / add / drops, the compact menu's items and drawing. 1.7: `tests\FilesTests17.cs` - Extract to... from a zip made in the
  test folder (the selection, a whole subfolder, everything, a selected zip; a cancelled picker, a folder inside a zip and a missing
  folder refused; the zip byte-for-byte unchanged); tag names (both names work in `tag:`, tags.json untouched, clashes refused, saved),
  the Tags column, sorting and filtering by tag, the sidebar and palette; the compare filters; Mirror both ways on made-up folders -
  the plan (new / changed / type clash / extras, nothing done twice), the summary, No changing nothing, copies through the real
  `IFileOperation`, every removal into a **fake** Recycle Bin, no permanent delete, refusals skipped with their replacement, Undo
  (copies to the bin, originals restored, not twice) and 1.6 history files; network locations - the path rules (FTP / SFTP / WebDAV,
  user names, device paths, a server without a share, mapped drives through a fake drive check), settings, no password field, nothing
  in `status.json`, the sidebar order, the dialog and the palette, with made-up share names that are never looked up, and 1.6 settings
  files loading. 1.6: `tests\FilesTests16.cs` - Tidy up on a made-up PC and a fake bin. 1.4: `tests\FilesTests14.cs` - every Recycle Bin rule on a
  **fake** bin whose `$R` files and `$I` records (Windows' version-2 layout) are made in the test folder: the when / kind / size / from
  filters, the From choices, sorting by date deleted / size / original location in the view; the preview pane and quick look reading a
  fake `$R` text file, picture and folder - and that nothing was restored, the `$R` file is unchanged and no handle is left open;
  Restore to... into a test folder (original names, a clash kept as "a (2).txt", `$R` and `$I` gone, only the selection moved, a phone
  path and a cancelled picker refused); Undo last delete's batch rule, its confirmation (No restores nothing) and the restore back to the
  original folders; the big-delete measure (a generated folder, exactly-at-the-limit isn't big, "at least" on a timeout) and the
  Delete flow through a **fake** file-operation engine; auto-clean's choice (strictly older, never newer or undated, configurable
  days), once a day, a game before listing and just before deleting; per-drive sums with Windows' max; the palette's new commands and
  the settings' defaults. 1.3: `tests\FilesTests13.cs` - phones through a **fake** device
  layer: browse, storages, unsafe names, thumbnails, temp copies, Copy to PC through the real `IFileOperation`, a folder with
  everything inside, Replace / Skip / Keep both, stopping, F5 from a phone, and that the device layer has no write call; the palette's
  fuzzy ranking, shortcuts and running commands; the 7-Zip `-slt` parser (plus a real `7z.exe` run on an archive made in the test
  folder, only when 7-Zip is installed); duplicates - near misses, hard links, quick vs full hash, keep rules, stop, pause, and deleting
  through a **fake** Recycle Bin after the confirmation; the media preview muted and never playing; workspaces saved to settings.json
  and restored; the git porcelain parser and a real repository made inside the test folder, checking that `git status` didn't even
  touch its index; 1.2: `tests\FilesTests12.cs` - tags by file ID
  with renames / moves in and outside Hallow, the `tag:` filter and search, compare + copy newer through the real `IFileOperation`,
  resize / convert through staging, the Hallow Notes entry with a made-up exe, the new right-click entries) - see the top of `tests\FilesTests.cs` and
  `tests\FilesTests11.cs` (1.1: zip browse / extract / compress / zip slip in the test folder, cloud attribute mapping,
  Dimensions / Duration of a generated PNG and WAV and that only drawn rows are read, view memory and the column chooser, quick
  look navigation, the Recycle Bin view on a fake bin, `--in` arguments and the version check). Rules: every file the tests
  create, copy, move, rename or delete is inside `%TEMP%\HallowFilesTest<pid>` (Hallow's temp / staging folder moves inside it
  too); `HALLOW_FILES_TESTDIR` makes the app refuse any file operation outside that folder, never use the Recycle Bin (the
  Recycle Bin view always gets a fake bin) and never show a Windows dialog (`FOF_NO_UI`) or a notice; the registry is a fake;
  shell menu verbs are never invoked; the clipboard is never touched; cleanup deletes file by file.
  `FilesTests.exe --bench <folder>` times a real folder read-only (counts and times only). `FilesTests.exe --probe-mtp` looks
  once at the real connected portable devices, read only (opened with GENERIC_READ), and prints counts and kinds only - never a
  device or file name. `FilesTests.exe --probe-bin` (1.4) lists the real Recycle Bin once, read only, and prints counts, sizes and
  how many drives have a readable maximum - never a name; nothing is restored, emptied, deleted or opened.
- `HallowFiles.exe --snap <folder>`: every view in dark and light at 1280 and 900 px from made-up folders (1.2 adds tags in details
  and icons view with the sidebar's TAGS, the compare window and the resize dialog; generated pictures
  as thumbnails) - details, icons, dual pane, preview (text, image), progress panel, Home, bulk rename, Settings (general,
  "Open folders with Hallow Files"); 1.1 adds a zip browsed as a folder, the cloud Status column, the Dimensions / Duration
  columns, quick look (picture, text) and the Recycle Bin view; 1.3 adds a phone's camera folder (icons with thumbnails, and details
  with the preview), the command palette, a .7z browsed through 7-Zip, the Git column, a video in the preview pane, the WORKSPACES /
  PHONES AND CAMERAS sidebar sections and the duplicates window; 1.4 adds the Recycle Bin with its bar (per-drive sizes, filters,
  sort, auto-clean note) and a deleted picture in the preview pane, the bin filtered, quick look on a deleted item, the palette's
  Recycle Bin commands, the Undo last delete and big-delete confirmations, and the whole General settings page; 1.6 adds Tidy up
  (`tidy\`, or `--only tidy`); 1.7 adds `v17\` (or `--only v17`): the Tags column with your own tag names and a tag filter, the
  sidebar's NETWORK with +, a zip's Extract to..., the compare filters, the mirror summary and result with Undo, and Add a network
  location (also refusing SFTP) - dark / light, normal / narrow.
- `HallowFiles.exe --snap <folder> --only v111` (1.11): the short right-click menu over the window (a file, the background, an entry
  of a zip), a zip you can change with its bar, search-inside-files results and a hit's tooltip, and Settings > General - dark /
  light, normal / narrow (640 px). `tests\FilesTests.exe --only v111` runs just the 1.11 tests (`tests\FilesTests111.cs`).
- `HallowFiles.exe --snap <folder> --only v112` (1.12): a locked archive, the password dialog, the preview's note, and the two-way sync
  window with its summary. `tests\FilesTests.exe --only v112` runs just the 1.12 tests (`HALLOW_TEST_7Z` = a 7z.exe to test with).
- `HallowFiles.exe --cmd <line>`: talks to the running copy (`ping`, `status`, `open [home|downloads|settings|<folder>]`,
  `tab <folder>`, `menu`, `invoke <id>`, `quit`).
- Icons: `tools\gen-icons.ps1` copies Font Awesome path data from the sibling repos' `Icons.g.cs`; `tools\make-icon.ps1` draws
  `src\hallow.ico`.
- Data: `%APPDATA%\HallowFiles\` (`settings.json`, `session.json`, `status.json`, `crashes\`). Updates: GitHub releases of
  `Dom428/hallow-files` (asks first, checks the SHA-256).

### What Hub, Setup, Find and Remote need to add later (not done here)

- **Hallow Hub**
  - `src\Family.cs`: add `"Files"` to `FamilyTray.Newer` (it answers `menu` / `invoke`: New window, Downloads, Home, Settings).
    `Family.DataDir("Files")` is `%APPDATA%\HallowFiles` (the default roaming branch). Files has **no tray icon of its own**,
    so `tray-host` doesn't apply; Hub's menu is the only "hosting".
  - `src\FamilyPage.cs`: `FamilyBoard.Layout` - `"Files"` in the "Everyday" group; `Icon`: `"folder-open"`; `Blurb`: "A faster
    file manager: tabs, dual pane, previews, bulk rename"; `WithSettings`: add `"Files"` (`open settings`); privacy filter
    `Allowed`: `{ "Files", new[] { "running b", "windows n", "tabs n", "operationsRunning n", "defaultFileManager b", "findIndex b" } }`.
    Card actions: "New window" (`open`), "Downloads" (`open downloads`).
  - `FamilyRestart`: restart after updates **without** `--tray` (it's windowed; a plain start restores the last session).
    Send `quit` first - it saves the open tabs and waits for running copies.
- **Hallow Setup**
  - `src\Setup.cs` - `Apps`: `new HallowApp { Name = "Files", Icon = "folder-open", Desc = "A faster file manager: tabs, dual pane, the real right-click menu, previews, folder sizes, bulk rename" }`;
    repo `Dom428/hallow-files`; **no** start-with-Windows entry (it's not a background app).
  - `src\icons\files.png` for the catalogue. `Uninstall.cs`: before removing the files run `HallowFiles.exe --cmd quit`, then
    `HallowFiles.exe --undo-default-fm` (puts File Explorer back if the user had switched folders to Hallow Files), note:
    "Folders open in File Explorer again."
- **Hallow Find**
  - A way to start a search scoped to a folder without breaking Find's no-file-names-on-the-pipe rule: a command-line switch
    `HallowFind.exe --in "<folder>"` (local process start, nothing over the pipe). **Files 1.1 already uses it** when
    `HallowFind.exe`'s file version is 1.1 or newer (a drive root is passed as `--in "D:\\"`), so Find 1.1 just needs to
    accept it (and keep its file version in step).
  - Optional: a "Show in Hallow Files" action (Ctrl+Enter alternative) that runs `HallowFiles.exe "<folder>"`.
  - `index.bin` stays read-only for Hallow Files; if the format version ever changes, Hallow Files just falls back to walking
    (it checks the magic / version / sizes) - bump `FormatVersion` and Files' reader together.
- **Hallow Remote** - a "Files" card from `status.json`: windows / tabs open, a copy running (`operationsRunning`); actions
  "New window" (`open`) and "Downloads" (`open downloads`). There is deliberately no command that lists files or folders, so
  Remote can't browse the PC through Hallow Files.
