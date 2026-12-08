# Registers Screen Ruler for the current user: desktop + Start menu shortcuts and an Installed apps entry.
# -Uninstall removes those plus the exe and settings. The source code in src\ is kept.
param([switch]$Uninstall)
$ErrorActionPreference = 'Stop'
$dir = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $dir 'ScreenRuler.exe'
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\ScreenRuler'
$links = 'Desktop', 'Programs' | ForEach-Object { Join-Path ([Environment]::GetFolderPath($_)) 'Screen Ruler.lnk' }
if ($Uninstall) {
    Get-Process ScreenRuler -ErrorAction SilentlyContinue | Where-Object Path -eq $exe | ForEach-Object { $_.Kill(); [void]$_.WaitForExit(3000) }
    foreach ($f in $links + $exe + (Join-Path $env:LOCALAPPDATA 'ScreenRuler\settings.txt')) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f } }
    if (Test-Path $key) { Remove-Item $key }
    return
}
$sh = New-Object -ComObject WScript.Shell
foreach ($l in $links) {
    $s = $sh.CreateShortcut($l)
    $s.TargetPath = $exe; $s.WorkingDirectory = $dir; $s.IconLocation = "$exe,0"; $s.Description = 'True-size on-screen ruler'
    $s.Save()
}
New-Item $key -Force | Out-Null
$ps = "powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Uninstall"
@{ DisplayName = 'Screen Ruler'; DisplayVersion = '1.1.0'; Publisher = 'finn-1o8'; DisplayIcon = $exe; InstallLocation = $dir; UninstallString = $ps }.GetEnumerator() |
    ForEach-Object { Set-ItemProperty $key $_.Key $_.Value }
Set-ItemProperty $key NoModify 1 -Type DWord; Set-ItemProperty $key NoRepair 1 -Type DWord
Set-ItemProperty $key EstimatedSize ([int]((Get-Item $exe).Length / 1KB)) -Type DWord
