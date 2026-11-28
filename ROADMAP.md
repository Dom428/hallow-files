# Hallow Files roadmap

## Done

| Version | What it added |
|---|---|
| **1.0** | Fast listing (`FindFirstFileEx` basic + large fetch on a background thread, sorted off the UI thread; 100,000 files: first rows painted in ~60 ms, all loaded in ~270 ms), recycling virtualization in details and icons view, natural sort, `FileSystemWatcher` live updates. Tabs (drag to reorder, Ctrl+T / W / Shift+T, session restore) and dual pane (F4, F5 copy / F6 move). Breadcrumb address bar with sibling-folder arrows and typed paths, Back / Forward / Up, type-to-filter, search (Hallow Find's index read only, else a background walk). Sidebar: Home (pins, recent), known folders incl. OneDrive redirection, Hallow Captures, drives with free space, Windows-listed network locations. All file operations through `IFileOperation` (Recycle Bin, Windows' dialogs and elevation, Explorer undo record) + Hallow progress panel + undo for renames / moves / copies / new folders. The real shell context menu (IContextMenu2/3) with Hallow items. Icons and thumbnails via `SHGetFileInfo` / `IShellItemImageFactory` off the UI thread; preview pane (images, text / code, media details, out-of-process preview handlers). Folder sizes (one, the Size column, "What's using space here") with cancel. Bulk rename with checked preview and undo. Drag and drop both ways, Explorer-compatible clipboard. Explorer keyboard shortcuts. Optional, button-only "Open folders with Hallow Files" with exact Undo. Family: pipe, status.json (counts only), theme.json, crash reports, updater, `--snap` |

## Ideas

| Idea | Notes |
|---|---|
| Shell namespace browsing | Phones (MTP), Recycle Bin, Libraries, "This PC", zip as a folder: `IShellFolder::EnumObjects` + PIDL-based tabs instead of paths. Big change - every feature assumes a file-system path today |
| Cloud status overlays | `IShellIconOverlayIdentifier` order is per machine and limited to 15; the cheap route is the attributes (`RECALL_ON_DATA_ACCESS`, `PINNED`) as a small Hallow badge |
| More columns | Column chooser from the property system (dimensions, duration, authors...), per-folder view memory |
| Compact context menu | Show Hallow's own short menu first with "Show more options" for the shell's, like Windows 11 |
| Accept virtual drops | `CFSTR_FILEDESCRIPTOR` / `CFSTR_FILECONTENTS` (Outlook attachments, zip contents) through the folder's own `IDropTarget` |
| Search contents | Windows Search (`SystemIndex`) for indexed folders, a background grep otherwise |
| Archive folders | Browse .zip like a folder (read only) with `System.IO.Compression` |
| Undo for deletes | Restore from the Recycle Bin through its shell folder (`$Recycle.Bin` + the `$I` records) |
| Per-monitor DPI windows | WPF per-monitor DPI needs an app manifest next to the exe (same as the rest of the family) |
| Hub / Setup / Find / Remote integration | See README "What Hub, Setup, Find and Remote need to add later" |
