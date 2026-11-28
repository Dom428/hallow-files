# Hallow Files

A faster, better file manager for Windows 11 - tabs, a dual pane, the real Windows right-click menu, thumbnails and a preview
pane, folder sizes, bulk rename and search - that does every copy, move, delete and rename through **Windows' own copy engine**
(`IFileOperation`), so the Recycle Bin, conflict dialogs, admin prompts and Explorer's undo all behave exactly like Explorer.
Runs as you: no admin, no driver, no service. Part of the Hallow family (the family pipe, `status.json`, `theme.json` light /
dark + accent, crash reports on this PC, updates from GitHub that ask first, `--snap`).

It's a normal windowed app - as many windows as you like, no tray icon. The first `HallowFiles.exe` is the "server": it owns
every window and answers the family pipe; starting it again (or opening a folder with it) just asks that process for a new
window.

## Speed

Numbers from `tests\FilesTests.exe` on a generated folder of **100,000 files + 50 folders** (this PC, NVMe, warm cache):

| What | Median | p95 |
|---|---|---|
| `FindFirstFileEx` walker: first batch | 32 ms | 37 ms |
| `FindFirstFileEx` walker: all 100,050 entries | 92 ms | 100 ms |
| Folder model: first rows on the UI thread | 47 ms | 49 ms |
| Folder model: everything listed, natural-sorted, shown | 215 ms | 235 ms |
| **Window: first rows painted** | **62 ms** | **67 ms** |
| **Window: all 100,050 rows loaded** | **266 ms** | **283 ms** |
| Longest the UI thread was busy during a load | 40 ms | 70 ms |
| Jump to the last row | 2.5 ms | |
| Re-sort 100,000 by date / size / name; type-to-filter | 40 / 55 / 49 ms; 11 ms | |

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

### Sidebar and Home
- **Home**: pinned folders (default: Desktop, Downloads, Documents, Pictures; "Pin to Home" on any folder), recent folders
  (the last 24 you opened in Hallow Files - kept only in `settings.json`), drives with free space.
- **Sidebar**: Home; Desktop, Downloads, Documents, Pictures, Music, Videos from `SHGetKnownFolderPath` (so OneDrive-redirected
  folders are where Windows says); **Hallow Captures** (Hallow Capture's save folder - its own setting, or
  `%USERPROFILE%\Hallow Captures` - shown when it exists); OneDrive; **drives** with free-space bars (red past 90%);
  **network locations only as Windows lists them** (mapped drives and the Network Shortcuts folder - nothing is scanned or
  browsed for). Drop files on a sidebar folder to copy / move them there; right-click shows its shell menu.

### File operations (Windows' copy engine)
- Copy, move, delete, rename and new folder all go through **`IFileOperation`** with `FOF_ALLOWUNDO` +
  `FOFX_ADDUNDORECORD` + `FOFX_SHOWELEVATIONPROMPT`: Windows shows its own progress dialog for long operations, its own
  "Replace or skip files" dialog, its own admin prompt for protected folders - and Explorer's Ctrl+Z knows about them.
- **Delete** = Recycle Bin (`FOFX_RECYCLEONDELETE`). **Shift+Delete** = permanent, without `FOF_NOCONFIRMATION`, so Windows
  asks first. Pasting into the same folder makes "name - Copy" (`FOF_RENAMEONCOLLISION`), like Explorer.
- **Hallow progress panel** (bottom right) from `IFileOperationProgressSink`: percent, items done, the current file, and a
  stop button (what's done stays done). Folder-size calculations show there too.
- **Undo** (Ctrl+Z, toolbar): renames (bulk too), moves, new folders and copies (copies / new folders go to the Recycle Bin -
  never deleted outright). A delete can't be undone from Hallow Files - restore it from the Recycle Bin (or Explorer's undo).
- **New folder** (Ctrl+Shift+N) starts renaming it at once; **F2** renames in place (the name without its extension is
  selected); several selected = bulk rename.

### Right-click: the real shell menu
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
- **Size column** (toolbar): every folder in the list, one at a time, at Windows' background priority; cancelled when you
  leave the folder.
- **What's using space here** (toolbar): biggest first, files and folders mixed, with each item's share of the folder.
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
| Ctrl+Shift+C | copy path |
| Ctrl+Shift+6 / Ctrl+Shift+2 | details / icons view |
| Ctrl+Z | undo the last rename / move / copy / new folder |
| Esc | clear the filter, leave a search, clear the selection |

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

- **No shell namespace extensions.** Hallow Files shows real folders on disks and network shares only. Not shown (they open in
  Explorer): **phones / cameras over MTP**, the Recycle Bin, Control Panel, Libraries, "This PC", Network browsing, zip files
  as folders (a zip opens with whatever Windows opens zips with - Explorer by default), FTP / WebDAV namespaces, cloud
  providers' virtual folders that aren't backed by a disk path.
- **No cloud status overlays** (the OneDrive / Dropbox sync icons) and no overlay icons at all (Git / Dropbox badges). Online-only
  files are only marked in the preview pane ("online only"), and opening them downloads them through OneDrive as usual.
- **No Windows 11 compact context menu** - that menu isn't public API; Hallow Files shows the full menu ("Show more options").
  Modern packaged-app menu entries that only exist in the compact menu (some Store apps' `IExplorerCommand` items) may be missing.
- **No columns beyond Name / Date modified / Type / Size** (no Explorer column chooser, no per-folder view memory beyond each
  tab's view and sort, no grouping).
- **Drops of virtual files** (Outlook attachments, items dragged out of a zip in Explorer, phone photos) aren't accepted - only
  real files (`CF_HDROP`). Pasting them works through the shell's own paste.
- **Undo** covers what Hallow Files did in this session; a delete is undone from the Recycle Bin (or Explorer's own Ctrl+Z,
  which sees Hallow's operations thanks to `FOFX_ADDUNDORECORD`).
- **Preview handlers** depend on what's installed (Office for Word / Excel / PowerPoint, Edge or a PDF reader for PDFs) and are
  hosted out of process only; a handler that only works in-process is not used. They can't be shown in `--snap` pictures.
- **Search** matches names only (not file contents or properties); the Hallow Find index can be a few minutes behind (results
  are checked against the disk, but files created since the last index save are only found by the walker).
- **Natural sort**: punctuation between names can order slightly differently from Explorer (letters and digits match).
- **Opening .lnk shortcuts** to folders navigates inside Hallow Files; other links open with Windows as usual.
- **"Open in Hallow Find"** opens Hallow Find but can't yet tell it which folder (Hallow Find deliberately takes no file names
  over its pipe - see below).
- Not code-signed (like the rest of the family): SmartScreen may warn on first start.

## Privacy and safety

- Nothing leaves this PC. `status.json` and the pipe carry **counts only** (windows, tabs, dual-pane windows, operations
  running / done, undo steps, whether Hallow Find's index exists, whether it opens folders) - never a file name, folder or
  path. Folders can come **in** over the pipe (`open <folder>`, used when a second `HallowFiles.exe` hands its folder over).
- Crash reports (`%APPDATA%\HallowFiles\crashes`, newest 20) have paths removed from error messages.
- Recent folders and pins live in `settings.json` on this PC only.

## Developer notes

- `.\build.ps1` builds `HallowFiles.exe` with Windows' own .NET Framework 4.8 `csc.exe` (C# 5, WPF built in code, `Theme.xaml`
  loaded at run time). `.\build.ps1 -Tests` also builds `tests\FilesTests.exe`; when `..\HallowFind\src\FileIndex.cs` exists,
  Hallow Find's own index writer is compiled into the tests (`FIND_WRITER`) so the reader is tested against the real format.
- `tests\FilesTests.exe` (or `--quick` for 20,000 files): 112 checks - see the top of `tests\FilesTests.cs`. Rules: every file
  the tests create, copy, move, rename or delete is inside `%TEMP%\HallowFilesTest<pid>`; `HALLOW_FILES_TESTDIR` makes the
  app refuse any file operation outside that folder, never use the Recycle Bin and never show a Windows dialog
  (`FOF_NO_UI`); the registry is a fake; shell menu verbs are never invoked; the clipboard is never touched; cleanup deletes
  file by file. `FilesTests.exe --bench <folder>` times a real folder read-only (counts and times only).
- `HallowFiles.exe --snap <folder>`: every view in dark and light at 1280 and 900 px from made-up folders (generated pictures
  as thumbnails) - details, icons, dual pane, preview (text, image), progress panel, Home, bulk rename, Settings (general,
  "Open folders with Hallow Files").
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
  - A way to start a search scoped to a folder without breaking Find's no-file-names-on-the-pipe rule: e.g. a command-line
    switch `HallowFind.exe --in "<folder>"` (local process start, nothing over the pipe), which "Open in Hallow Find" would use.
  - Optional: a "Show in Hallow Files" action (Ctrl+Enter alternative) that runs `HallowFiles.exe "<folder>"`.
  - `index.bin` stays read-only for Hallow Files; if the format version ever changes, Hallow Files just falls back to walking
    (it checks the magic / version / sizes) - bump `FormatVersion` and Files' reader together.
- **Hallow Remote** - a "Files" card from `status.json`: windows / tabs open, a copy running (`operationsRunning`); actions
  "New window" (`open`) and "Downloads" (`open downloads`). There is deliberately no command that lists files or folders, so
  Remote can't browse the PC through Hallow Files.
