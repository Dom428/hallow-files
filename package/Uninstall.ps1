# Hallow Files uninstaller (run from Windows Settings > Apps, or directly).
# First puts File Explorer back as the app that opens folders (if you had switched that on), then removes the app.
# Your settings (pins, recent folders, open tabs) are kept only if you say so.
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Hallow Files'
Add-Type -AssemblyName System.Windows.Forms
$keep = [System.Windows.Forms.MessageBox]::Show("Uninstall Hallow Files?`n`nKeep your settings (pinned and recent folders, open tabs) in case you reinstall?`n`nFolders will open in File Explorer again either way.", 'Uninstall Hallow Files', 'YesNoCancel', 'Question')
if ($keep -eq 'Cancel') { return }
$exe = Join-Path $dest 'HallowFiles.exe'
if ((Get-Process HallowFiles -ErrorAction SilentlyContinue) -and (Test-Path $exe)) { & $exe --cmd quit | Out-Null; Start-Sleep -Seconds 2 }
Get-Process HallowFiles -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 600
# "Open folders with Hallow Files": the app's own Undo puts back exactly what was there before
if (Test-Path $exe) { $p = Start-Process $exe -ArgumentList '--undo-default-fm' -PassThru -Wait -WindowStyle Hidden }
# belt and braces: any per-user "open" command that still points at HallowFiles.exe is removed (only those)
foreach ($k in 'Directory', 'Drive') {
    $cmd = "HKCU:\Software\Classes\$k\shell\open\command"
    $v = (Get-ItemProperty $cmd -ErrorAction SilentlyContinue).'(default)'
    if ($v -and $v -like '*HallowFiles.exe*') {
        Remove-Item "HKCU:\Software\Classes\$k\shell\open" -Recurse -ErrorAction SilentlyContinue
        $def = (Get-ItemProperty "HKCU:\Software\Classes\$k\shell" -ErrorAction SilentlyContinue).'(default)'
        if ($def -eq 'open') { Remove-ItemProperty "HKCU:\Software\Classes\$k\shell" -Name '(default)' -ErrorAction SilentlyContinue }
    }
}
$winE = 'HKCU:\Software\Classes\CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}\shell\opennewwindow\command'
$v = (Get-ItemProperty $winE -ErrorAction SilentlyContinue).'(default)'
if ($v -and $v -like '*HallowFiles.exe*') { Remove-Item 'HKCU:\Software\Classes\CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}' -Recurse -ErrorAction SilentlyContinue }
foreach ($dir in [Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop')) { Remove-Item (Join-Path $dir 'Hallow Files.lnk') -ErrorAction SilentlyContinue }
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\HallowFiles' -Recurse -ErrorAction SilentlyContinue
if ($keep -eq 'No') { Remove-Item (Join-Path $env:APPDATA 'HallowFiles') -Recurse -Force -ErrorAction SilentlyContinue }
# the folder holds this script, so remove it a moment after we exit
Start-Process cmd.exe -ArgumentList "/c timeout /t 2 /nobreak >nul & rmdir /s /q `"$dest`"" -WindowStyle Hidden
[System.Windows.Forms.MessageBox]::Show('Hallow Files is uninstalled. Folders open in File Explorer.', 'Hallow Files') | Out-Null
