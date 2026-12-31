HALLOW FILES 1.14.1 - a faster file manager for Windows 11

HOW TO INSTALL
1. Right-click the zip > Properties > tick "Unblock" > OK
2. Right-click the zip > Extract All
3. Double-click INSTALL.bat (no admin needed)

NEW IN 1.14.1
- In the search box the cursor no longer sits on top of the grey hint.

NEW IN 1.14 - A NEW LOOK
- Neutral black or clean white, rounder corners and fewer lines. Nothing moved: every button, menu and shortcut is where
  it was.

NEW IN 1.13 - DRAG A BOX TO SELECT, CLEAN UP AFTER A SYNC
- Drag a box with the mouse to select files, then press Delete. Start on empty space or beside a file's name. Ctrl flips,
  Shift adds, Esc puts it back.
- A NAS or USB stick has no Recycle Bin, so syncs keep old copies there in .hallow-sync-old. The sync window now shows how much
  they take, with a button to delete the ones older than 90 or 30 days, or all of them. It asks first.

NEW IN 1.12 - ARCHIVES WITH A PASSWORD, TWO-WAY SYNC
- Protected 7z, rar and zip archives (with 7-Zip installed) ask for their password, say so when it's wrong and let you try
  again. Cancel leaves nothing half-extracted. The password is never saved.
- .tar.gz / .tgz files open straight to what's inside.
- Two-way sync: Compare folders > "Sync both ways...", or Ctrl+K. Changed files go either way, and a file changed on both
  sides is yours to decide. Save a pair by name to run it again and to carry deletions over. You see the list first,
  deleted and replaced files go to the Recycle Bin (or a .hallow-sync-old folder on a NAS or USB stick), and Undo puts
  everything back. A missing, empty or different drive stops the sync instead of counting as "everything deleted".
- Fixed: extracting 7z, rar and tar archives through 7-Zip never unpacked anything.
- Switches, tabs and option buttons work for screen readers and other accessibility tools.

NEW IN 1.11 - SEARCH INSIDE FILES, ZIPS YOU CAN CHANGE, A SHORT RIGHT-CLICK MENU
- Search inside files: type content:invoice 2026 in the filter box and press Enter (or type the words and press
  Shift+Enter). Finds the files under the folder you're in that contain every word; hover a result to see the line.
  Uses Windows Search's index when it covers the folder, otherwise reads the files in the background (skipping
  binaries, files over 50 MB and online-only OneDrive files). Leaving the search stops it.
- Zips you can change: inside a .zip, paste or drop files to add them, F2 renames, Delete removes, Ctrl+Shift+N makes
  a folder. Hallow writes a new zip, checks it, and the old zip goes to the Recycle Bin - Ctrl+Z puts it back. If
  anything fails the zip stays exactly as it was. 7z / rar stay read only.
- A short right-click menu like Windows 11's: Cut, Copy, Rename, Delete on top, the everyday entries, tags as dots, and
  "Show more options" (Shift+F10) for Windows' full menu. Shift+right-click opens the full menu straight away;
  Settings > "Short right-click menu first" turns it off.

NEW IN 1.10 - LIVE ON GLOAM BADGES
- A file that is "Not on Gloam yet" is checked again about every 30 seconds while its folder is on screen, so once
  Jellyfin has it the badge turns On Gloam by itself, with a short "Tulsa King S04E10 is on Gloam now" notice.
- Fixed: after restarting Hallow Files the badges sometimes never appeared. They now come within a few seconds.
- If the Jellyfin server is slow or asleep, the badges you already had stay, and it asks again after 20 seconds
  (it used to clear them all for a minute).

NEW IN 1.9.1
- On Gloam talks to Gloam's Jellyfin server (1.9 was still set up for Emby, which Gloam no longer uses). In Settings > Gloam
  enter Jellyfin's address (e.g. http://192.168.1.20:8096) and an API key from Jellyfin (Dashboard > API Keys > +).
  The library is looked up as an administrator, so no folder is left out.

NEW IN 1.9 - ON GLOAM
- Video files and release folders get a small Gloam badge: On Gloam, On Gloam in lower quality (with Gloam's resolution), or
  Not on Gloam yet. Hover it to see what it matched, e.g. "Tulsa King S04E08 - on Gloam (1080p)". Release names like
  Tulsa.King.S04E08.1080p... or "The Tunnel (2011) [1080p]" are understood; dots, punctuation and "and" / "&" don't matter.
- Off until you set it up in Settings > Gloam: the Jellyfin address (e.g. http://192.168.1.20:8096) and an API key from Jellyfin
  (Dashboard > API Keys > +). The key is stored encrypted with Windows' DPAPI and never shown again or logged.
  Test connection, Check again now. If the server can't be reached there are just no badges - no popups.

NEW IN 1.8.1
- Questions and messages (Empty the Recycle Bin, duplicates, Copy newer, updates ...) show as Hallow's own card over the
  window, light or dark, with clear buttons ("Delete for good" / "Cancel"), deleting in red, the safe choice focused.

NEW IN 1.8
- Sorted by date, folders and files are mixed by the date (today's downloads and today's folder together at the top), like
  Explorer, with Explorer's groups: Today, Yesterday, Earlier this week, Last week ... each earlier year, A long time ago.
  Click a group's header to fold it. View > Keep folders on top (Automatic / Always / Never) and View > Group by date.
- Hallow Torrents status (with Hallow Torrents 1.15): a badge on files it's downloading (with the percentage), paused, seeding
  or in error, an optional Torrent column, and Pause / Resume / Show in Hallow Torrents on right-click. Settings > Show Hallow
  Torrents status.

NEW IN 1.7.2
- Update prompts show the full version number (e.g. v1.4.1).

NEW IN 1.7.1
- Cleaner wording: Hallow's own names on everyday screens; the parts that power it are listed under Settings > About

NEW IN 1.7
- Zips: "Extract to..." puts the files you picked (or everything) into a folder you choose. Zips stay read only - Hallow Files
  never changes one; open, preview, copy files out or extract them.
- Tags: give the colours your own names (right-click a tag in the sidebar > Rename, e.g. Red = "Urgent"). A Tags column
  (right-click the column headers) that sorts by tag; filter a folder with tag:urgent or right-click a tag > Filter this folder.
- Compare folders: filters (only left, only right, changed, same) and Mirror - make one side exactly like the other. You see a
  summary first; extra files and the old copies of replaced files go to the Recycle Bin (never deleted for good - anything that
  can't go there is skipped and listed), and Undo puts everything back.
- Network: the + next to NETWORK in the sidebar adds a shared folder (\\server\share) or a mapped drive. Only the path and a name
  are kept - if it needs a password, Windows asks and remembers it (right-click > Connect). "Map network drive" opens Windows'
  own window. FTP and SFTP aren't supported.

NEW IN 1.6 - TIDY UP
- Tidy up (More > Tidy up..., the card on Home, or the "Tidy up..." bar above a crowded Downloads / Desktop) only SUGGESTS.
  You see everything with a tick box and its size, press Apply, say yes once more - and Undo puts it all back.
- Sort loose files: into Pictures, Videos, Music, Documents, Archives, Installers, Code and Other folders - or one folder per month.
  It never moves folders, your shortcuts, hidden files, files that are open, downloads still running, online-only OneDrive files,
  or anything in a code project / git folder. If a name is taken, the file gets " (2)" - nothing is ever replaced.
- Clear junk: old unfinished downloads and old installers in Downloads, and empty folders (ticked); duplicates, big files you
  haven't opened in 6 months and old temp files (not ticked - you decide).
- Nothing is deleted for good: everything goes to the Recycle Bin. If something can't go there (too big, or a drive without a
  Recycle Bin), it's skipped and you're told - it stays where it was.
- Windows, Program Files, other users, app data and game folders (Steam, Epic, Xbox ...) are never touched.
- History: the last 20 tidies, each with Undo.
- "Keep sorting new downloads" (off unless you turn it on): new downloads go into folders a minute after they finish, with a
  small notice and Undo. Never while you're playing a game.

NEW IN 1.5 - A CLEANER, CALMER LOOK
- A cleaner, calmer look matching Hallow Hub: fewer lines and boxes, quiet buttons, the accent only where it matters. Nothing removed.
- Toolbar: New folder, Cut, Copy, Paste, Rename, Delete, then Sort and View menus; on the right Preview, More (...) and Settings.
  More has Undo, Bulk rename, Compress, Compare folders, Find duplicates and the Ctrl+K command box.
- Tabs with an underline on the open one, a lighter sidebar with quiet rows, a calmer file list and details pane.
- The Recycle Bin has a page title with Restore as the main button. Copy / move progress is a slim bar at the bottom.

NEW IN 1.4 - A BETTER RECYCLE BIN
- Filter the Recycle Bin: type a name, or choose when it was deleted (today, this week, older), what kind (pictures, video,
  documents, archives, folders...), how big, and which drive or folder it came from. Sort by date deleted, size or original place.
- Preview deleted files in the preview pane or with Space (quick look) - without restoring them.
- Restore to...: put deleted items into a folder you choose instead of where they came from.
- Undo last delete (Ctrl+Shift+Z): brings back the last thing you deleted - also from Explorer. It shows what will come back first.
- Big deletes ask first: moving more than 1,000 items or 10 GB to the Recycle Bin from Hallow Files shows how much (Settings).
- Auto-clean (off unless you turn it on, Settings): empties items deleted more than 30 days ago, at most once a day, never while
  you're playing a game, and never anything newer. It tells you what it removed.
- The top of the Recycle Bin shows how many items and how much space each drive's bin holds, and Windows' limit for it.
- All of it is in the Ctrl+K command box too.

NEW IN 1.3
- Phones and cameras: plug one in (unlocked, "File transfer") and it shows under PHONES AND CAMERAS in the sidebar. Browse it,
  see its photos' thumbnails, and copy files to the PC (Copy to PC, F5 to the other pane, or drag out). If a file is already
  there, Hallow asks: Replace, Skip or Keep both. Phones are read only here - copying TO a phone or deleting on it is not in 1.3.
- Ctrl+K: a command box for everything - type a few letters ("nf" = New folder, "docs" = Documents), Enter runs it.
- .7z, .rar, .tar and .gz files open like folders (read only) when 7-Zip is installed. Without 7-Zip they open with their own app.
- Find duplicates (toolbar): identical files in this folder or on a drive, grouped, with "keep newest / oldest / the ones in
  this folder". Extra copies go to the Recycle Bin only after you confirm. It runs quietly and pauses while you play a game.
- Videos and music play in the preview pane and quick look - paused and muted until you press play / unmute.
- Workspaces: save your open tabs (both panes) with the + next to WORKSPACES in the sidebar, and get them back in one click.
- Git column: in folders inside a Git repository (with Git installed) a column shows M / A / ?? badges for changed files.

NEW IN 1.2
- Colour tags: right-click > Tags. They stay on a file when it's renamed or moved on the same drive (also in Explorer).
  Type tag:red in the filter box, or click a colour under TAGS in the sidebar, to see what has that tag.
- Compare folders: open the dual pane (F4) and press the compare button - see what's newer or missing on each side and
  copy the newer files across in one go (nothing is ever deleted).
- Resize or convert pictures: right-click some pictures - smaller copies (JPG, PNG ...) go into a "Resized" folder next to them.
- "Open in Hallow Notes" in the right-click menu when Hallow Notes is installed.

WHAT IT DOES
- Opens big folders fast (100,000 files show in well under a second), sorts naturally ("file2" before "file10"), and stays
  current as files change.
- Tabs (Ctrl+T, Ctrl+W, drag to reorder; your tabs come back next time) and a dual pane (F4: F5 copies and F6 moves to the
  other side).
- Copy, move, delete and rename go through Windows' own copy engine: the Recycle Bin, "Replace or skip" questions, admin
  prompts and Windows' progress dialog are Windows' own. Delete = Recycle Bin; Shift+Delete deletes permanently and Windows
  asks first. Ctrl+Z undoes renames, moves, new folders and copies.
- Right-click shows Windows' real menu ("Open with", "Send to", 7-Zip, Git...) plus Copy path, Open in Terminal, Calculate
  folder size, Pin to Home.
- Thumbnails, a preview pane (Alt+P) for pictures, text and code, media details, and PDFs / Office files where Windows has a
  preview handler for them.
- Folder sizes (one folder, or the Size column button), "What's using space here", bulk rename with a preview, search inside
  a folder tree (instant with Hallow Find's index).

NEW IN 1.1
- Zip files open like folders (read only): browse, preview, open a file, Extract all / Extract here. Compress to .zip from the
  toolbar or right-click.
- OneDrive status: a Status column shows which files are online only, always kept, or on this device; "Always keep on this
  device" and "Free up space" sit at the top of the right-click menu.
- More columns: Date created, Dimensions, Duration - right-click the column headers to choose. Each folder remembers its view,
  sort and columns.
- Quick look: press Space for a big preview; arrows move through the folder, Esc closes.
- Recycle Bin in the sidebar: see what's there, Restore, or Empty (asks first).
- Ctrl+click or middle-click a part of the address bar to open it in a new tab; recently opened files on Home.

KEYS (like Explorer)
  F2 rename (several selected: bulk rename)   Ctrl+Shift+N new folder   Alt+Enter properties   Ctrl+C / X / V
  Delete / Shift+Delete   Enter open   Backspace up   Alt+Left / Right back / forward   Ctrl+L address bar
  Ctrl+E or Ctrl+F filter / search   Ctrl+T / Ctrl+W tabs   Ctrl+N new window   F4 dual pane   Alt+P preview   Ctrl+Z undo   Ctrl+Shift+Z undo last delete   Ctrl+K commands
  Space quick look

OPEN FOLDERS WITH HALLOW FILES (optional)
Folders keep opening in File Explorer unless you press the button in Settings > "Open folders with Hallow Files". It
explains exactly what it changes (per-user only), and its Undo - or uninstalling - puts Explorer back.

PRIVACY
Everything stays on this PC (recent files and each folder's view are kept in your settings file only). Other Hallow apps only see counts (windows, tabs, whether a copy is running) - never a file
name, folder or path.

UNINSTALL
Windows Settings > Apps > Hallow Files > Uninstall. Folders open in File Explorer again.

Icons: Font Awesome Free by Fonticons, Inc. (CC BY 4.0) - see FontAwesome-LICENSE.txt.
