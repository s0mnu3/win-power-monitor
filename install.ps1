[CmdletBinding()]
param([switch]$AutoStart,[switch]$NoLaunch)
$ErrorActionPreference = "Stop"
$source = $PSScriptRoot
if (-not (Test-Path -LiteralPath (Join-Path $source 'WattTray.exe'))) {
    $source = Join-Path $PSScriptRoot 'dist\WattTray'
}
if (-not (Test-Path -LiteralPath (Join-Path $source 'WattTray.exe'))) { throw 'Extract the entire release or run build.ps1 first.' }
$target = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs\WattTray'
$exe = Join-Path $target 'WattTray.exe'
if (Get-Process -Name WattTray -ErrorAction SilentlyContinue) {
    try {
        $ev = [System.Threading.EventWaitHandle]::OpenExisting('Local\WattTray.Exit')
        [void]$ev.Set()
        $ev.Dispose()
        for ($i = 0; $i -lt 15 -and (Get-Process -Name WattTray -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 200 }
    } catch { }
}
if (Get-Process -Name WattTray -ErrorAction SilentlyContinue) { throw 'Exit WattTray from its tray menu first.' }
if ([IO.Path]::GetFullPath($source) -ne [IO.Path]::GetFullPath($target)) {
    New-Item -ItemType Directory -Path $target -Force | Out-Null
    foreach($file in Get-ChildItem -LiteralPath $source -File) {
        if ($file.Extension -in '.dll','.md','.ps1' -or $file.Name -in 'WattTray.exe','WattTray.exe.config') {
            Copy-Item -LiteralPath $file.FullName -Destination $target -Force
        }
    }
    New-Item -ItemType Directory -Path (Join-Path $target 'licenses') -Force | Out-Null
    Copy-Item -Path (Join-Path $source 'licenses\*.txt') -Destination (Join-Path $target 'licenses') -Force
}
$menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'WattTray.lnk'
$shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut($menu)
$shortcut.TargetPath = $exe
$shortcut.WorkingDirectory = $target
$shortcut.IconLocation = "$exe,0"
$shortcut.Save()
if($AutoStart) {
    $hasTask = $false
    try {
        $p = Start-Process -FilePath 'schtasks.exe' -ArgumentList '/Query','/TN','WattTray' -WindowStyle Hidden -PassThru -Wait -ErrorAction SilentlyContinue
        if ($p -and $p.ExitCode -eq 0) { $hasTask = $true }
    } catch { }
    if (-not $hasTask) {
        $key = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('Software\Microsoft\Windows\CurrentVersion\Run')
        try { $key.SetValue('WattTray','"'+$exe+'" --tray') } finally { $key.Dispose() }
    }
}
if(-not $NoLaunch){ Start-Process -FilePath $exe -WorkingDirectory $target -ArgumentList '--tray' -WindowStyle Hidden }
Write-Output "Installed $exe"
Write-Output "Start menu $menu"
