# Hallow Files roadmap

## Done

| Version | What it added |
|---|---|
| **1.0** | Fast listing (`FindFirstFileEx` basic + large fetch on a background thread, sorted off the UI thread; 100,000 files: first rows painted in ~60 ms, all loaded in ~270 ms), recycling virtualization in details and icons view, natural sort, `FileSystemWatcher` live updates. Tabs (drag to reorder, Ctrl+T / W / Shift+T, session restore) and dual pane (F4, F5 copy / F6 move). Breadcrumb address bar with sibling-folder arrows and typed paths, Back / Forward / Up, type-to-filter, search (Hallow Find's index read only, else a background walk). Sidebar: Home (pins, recent), known folders incl. OneDrive redirection, Hallow Captures, drives with free space, Windows-listed network locations. All file operations through `IFileOperation` (Recycle Bin, Windows' dialogs and elevation, Explorer undo record) + Hallow progress panel + undo for renames / moves / copies / new folders. The real shell context menu (IContextMenu2/3) with Hallow items. Icons and thumbnails via `SHGetFileInfo` / `IShellItemImageFactory` off the UI thread; preview pane (images, text / code, media details, out-of-process preview handlers). Folder sizes (one, the Size column, "What's using space here") with cancel. Bulk rename with checked preview and undo. Drag and drop both ways, Explorer-compatible clipboard. Explorer keyboard shortcuts. Optional, button-only "Open folders with Hallow Files" with exact Undo. Family: pipe, status.json (counts only), theme.json, crash reports, updater, `--snap` |
| **1.1** | Zips as read-only folders (`System.IO.Compression`: list, open a temp copy, preview / quick look, Extract all / here / selection through staging + `IFileOperation`, zip-slip names skipped) and Compress to .zip. Cloud status from attributes (online only / always keep / free up space / available) as a Status column and an icons-view badge, with the provider's own "Always keep" / "Free up space" entries moved to the top of the menu. Date created, Dimensions and Duration columns (property system, worker thread, only drawn rows), column chooser on the header, per-folder view memory (view, sort, columns). Quick look (Space; arrows, Enter, Esc). Recycle Bin view through the shell namespace with Restore (shell verb) and Empty (asks first). Ctrl / middle-click breadcrumbs open new tabs, recent files on Home, "Open in Hallow Find" uses `--in` with Find 1.1+ |
| **1.2** | Colour tags (7 colours, several per item) in tags.json keyed by file ID (FILE_ID_INFO), so they survive renames / moves - Hallow's at once, other apps' via OpenFileById; dots in both views, `tag:` filter and search, TAGS in the sidebar. Compare the two panes' folders by name / size / date (optional SHA-256, subfolders) with one-way "copy newer" through IFileOperation, never deleting. Batch resize / convert pictures (WIC; never bigger; EXIF rotation) into a subfolder via staging + IFileOperation. "Open in Hallow Notes" when it's installed. Fix: view-memory trimming tie |

## Ideas

| Idea | Notes |
|---|---|
| Shell namespace browsing | Phones (MTP), Libraries, "This PC": `IShellFolder::EnumObjects` + PIDL-based tabs instead of paths (1.1 did the Recycle Bin as a special list). Big change - most features assume a file-system path |
| Sync overlays | Syncing / error states need the provider's `IShellIconOverlayIdentifier` (per machine, limited to 15) or the Storage Provider status API; 1.1 shows the attribute states only |
| More property columns | Authors, title, camera, bit rate... from the property system's own column list; grouping |
| Writable zips | Add / delete / rename inside a zip (rewrite to a temp zip, swap through `IFileOperation`); 7z / tar via a reader |
| Compact context menu | Show Hallow's own short menu first with "Show more options" for the shell's, like Windows 11 |
| Accept virtual drops | `CFSTR_FILEDESCRIPTOR` / `CFSTR_FILECONTENTS` (Outlook attachments, zip contents) through the folder's own `IDropTarget` |
| Search contents | Windows Search (`SystemIndex`) for indexed folders, a background grep otherwise (Hallow Find 1.2 has `content:` for chosen folders) |
| Tags: more | Your own tag names, a tag column / sort, tags in Hallow Find, keeping tags on copies |
| Compare: two-way sync | Both directions at once with a preview and (opt-in) mirroring deletes - 1.2 is one-way and never deletes, on purpose |

| Undo for deletes | Restore from the Recycle Bin through its shell folder (`$Recycle.Bin` + the `$I` records) |
| Per-monitor DPI windows | WPF per-monitor DPI needs an app manifest next to the exe (same as the rest of the family) |
| Hub / Setup / Find / Remote integration | See README "What Hub, Setup, Find and Remote need to add later" |
