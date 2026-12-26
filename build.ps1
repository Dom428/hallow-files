# Builds HallowFiles.exe with the C# compiler that ships with Windows (.NET Framework 4.8) - nothing to install.
#   .\build.ps1          the app
#   .\build.ps1 -Tests   also tests\FilesTests.exe (listing speed on a generated 100,000-file folder, natural sort, the watcher,
#                        tabs / session, dual-pane copy / move through IFileOperation, bulk rename + undo, folder sizes + cancel,
#                        the Hallow Find index reader, the shell context menu, "default file manager" on a FAKE registry,
#                        pipe / status contents; 1.2: tags by file ID, folder compare + copy newer, resize / convert, the
#                        Hallow Notes entry; 1.3: phones through a fake device layer, the palette, the 7-Zip parser, duplicates with a
#                        fake Recycle Bin, the media preview, workspaces, git status in a repo made in the test folder; 1.4: the Recycle
#                        Bin's filters, preview, Restore to, Undo last delete, big-delete warning, auto-clean and per-drive sizes - all
#                        on a FAKE bin; 1.6: Tidy up - sort / junk rules, never-touch lists, clashes, Recycle-Bin-only removal and
#                        Undo on a made-up PC and a FAKE bin; 1.7: Extract to, tag names / Tags column, compare filters and mirror
#                        with a FAKE bin, network locations with made-up shares that are never looked up; 1.8: date sorting / groups for
#                        every column and Keep folders on top choice, a 12,000-item temp folder, Hallow Torrents badges on a FAKE Torrents
#                        pipe - never the real one; 1.9: release-name parsing and "On Gloam" badges against a FAKE Jellyfin on 127.0.0.1 (1.9.1) -
#                        never the real Gloam server, never a real API key; 1.11: search inside files on a made-up tree and a FAKE
#                        Windows Search index, zip changes swapped in with the old zip going to a FAKE Recycle Bin, the compact menu;
#                        1.12: archive passwords on a FAKE 7-Zip (and a real one where there is one), two-way sync on temp folders with a FAKE bin).
#                        Every file the tests
#                        touch is inside a generated temp folder.
param([switch]$Tests)
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$src = Join-Path $PSScriptRoot 'src'
$out = Join-Path $PSScriptRoot 'HallowFiles.exe'
$refs = "$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll", "$wpf\UIAutomationProvider.dll", "$wpf\UIAutomationTypes.dll", "$fw\System.Xaml.dll",
    "$fw\System.Windows.Forms.dll", "$fw\System.Drawing.dll", "$fw\System.Runtime.Serialization.dll", "$fw\System.Core.dll", "$fw\System.IO.Compression.dll", "$fw\System.IO.Compression.FileSystem.dll",
    "$fw\System.Web.Extensions.dll", "$fw\System.Security.dll",   # 1.9: System.Security = DPAPI for the Gloam API key
    "$fw\System.Data.dll", "$fw\System.Xml.dll"   # 1.11: OLE DB (Windows Search's SystemIndex, read only) for searches inside files
$common = @('/nologo', '/optimize+', "/win32icon:$src\hallow.ico", "/resource:$src\Theme.xaml,HallowFiles.Theme.xaml", "/resource:$src\hallow.ico,HallowFiles.hallow.ico") + ($refs | ForEach-Object { "/reference:$_" })
$files = Get-ChildItem $src -Filter *.cs | ForEach-Object FullName
& "$fw\csc.exe" @($common + @('/target:winexe', "/out:$out", '/main:HallowFiles.Program') + $files)
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
"Built $out ($([math]::Round((Get-Item $out).Length / 1KB)) KB)"
if ($Tests) {
    $t = Join-Path $PSScriptRoot 'tests\FilesTests.exe'
    $testFiles = @(Get-ChildItem (Join-Path $PSScriptRoot 'tests') -Filter *.cs | ForEach-Object FullName)
    $defines = @()
    # Hallow Find's own index writer, compiled in when the sibling repo is next to this one (else the tests write the format themselves)
    $findIndex = Join-Path $PSScriptRoot '..\HallowFind\src\FileIndex.cs'
    if (Test-Path $findIndex) { $testFiles += (Resolve-Path $findIndex).Path; $defines = @('/define:FIND_WRITER') }
    & "$fw\csc.exe" @($common + $defines + @('/target:exe', "/out:$t", '/main:HallowFiles.Tests.Run') + $files + $testFiles)
    if ($LASTEXITCODE -ne 0) { throw "Test build failed" }
    "Built $t"
}
