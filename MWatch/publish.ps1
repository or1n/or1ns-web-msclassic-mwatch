# Builds MWatch and installs it for the current user (no admin prompt): %LOCALAPPDATA%\Programs\MWatch\MWatch.exe
# with a Start menu shortcut. "Start with Windows" is a switch inside the app.
#   .\publish.ps1             build and install, then start it
#   .\publish.ps1 -BuildOnly  build into dist\ only
param([switch]$BuildOnly)
$ErrorActionPreference = "Stop"
$here = $PSScriptRoot
$out = Join-Path $here "dist"
$log = Join-Path $here "dist-build.log"
"Building MWatch..."
dotnet publish "$here\MWatch.csproj" -c Release -r win-x64 -p:Platform=x64 -o $out *> $log
if ($LASTEXITCODE -ne 0) { Get-Content $log | Select-String ": error " | Select-Object -First 10; throw "build failed, see $log" }
# The installed app cannot find the hub's data folder by itself: leave its path (never the token) beside the program.
$repo = (Resolve-Path (Join-Path $here "..\..\..\..")).Path
$data = $env:MSC_DATA_ROOT
if (-not $data) {
    $conf = Join-Path $repo "shared\storage.json"
    if (Test-Path $conf) { $data = (Get-Content $conf -Raw | ConvertFrom-Json).local.root }
}
if (-not $data) { $data = Join-Path (Split-Path $repo -Parent) "userdata" }
Set-Content (Join-Path $out "data-root.txt") $data -Encoding utf8
if ($BuildOnly) { "Built: $out\MWatch.exe"; return }
$dest = Join-Path $env:LOCALAPPDATA "Programs\MWatch"
Get-Process MWatch -ErrorAction SilentlyContinue | Where-Object { -not $_.Path -or $_.Path -like "$dest*" } | Stop-Process -Force
Start-Sleep -Milliseconds 800
New-Item -ItemType Directory -Force $dest | Out-Null
Copy-Item "$out\*" $dest -Recurse -Force
$sh = New-Object -ComObject WScript.Shell
$l = $sh.CreateShortcut((Join-Path ([Environment]::GetFolderPath("Programs")) "MWatch.lnk"))
$l.TargetPath = Join-Path $dest "MWatch.exe"; $l.WorkingDirectory = $dest; $l.IconLocation = Join-Path $dest "Assets\mwatch.ico"
$l.Description = "MWatch: companion window for Maple Watch"; $l.Save()
Start-Process (Join-Path $dest "MWatch.exe")
"Installed and started: $dest\MWatch.exe (Start menu: MWatch)"
