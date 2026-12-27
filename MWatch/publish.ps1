# Builds MWatch and installs it for the current user (no admin prompt): %LOCALAPPDATA%\Programs\MWatch\MWatch.exe
# with a Start menu shortcut. "Start with Windows" is a switch inside the app.
#   .\publish.ps1             build and install, then start it
#   .\publish.ps1 -BuildOnly  build into dist\ only
#   .\publish.ps1 -Package x.zip  also write the download for a GitHub release
param([switch]$BuildOnly, [string]$Package)
$ErrorActionPreference = "Stop"
$here = $PSScriptRoot
$out = Join-Path $here "dist"
$log = Join-Path $here "dist-build.log"
"Building MWatch..."
# no debug symbols: they would carry this PC's source paths into a public download
dotnet publish "$here\MWatch.csproj" -c Release -r win-x64 -p:Platform=x64 -p:DebugType=none -p:DebugSymbols=false -o $out *> $log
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
Copy-Item (Join-Path $here "update.ps1") $out -Force
if ($Package) {
    # the download never carries this PC's data folder path, symbols or logs
    $files = Get-ChildItem $out | Where-Object { $_.Name -ne "data-root.txt" -and $_.Extension -notin ".pdb", ".log" }
    $notes = "LICENSE", "NOTICE", "CREDITS.md" | ForEach-Object { Join-Path $here "..\$_" } | Where-Object { Test-Path $_ }
    Compress-Archive -Path (@($files.FullName) + @($notes)) -DestinationPath $Package -Force
    "Packaged: $Package"
}
if ($BuildOnly) { "Built: $out\MWatch.exe"; return }
$dest = Join-Path $env:LOCALAPPDATA "Programs\MWatch"
try { Get-Process MWatch -ErrorAction SilentlyContinue | Where-Object { -not $_.Path -or $_.Path -like "$dest*" } | Stop-Process -Force }
catch { throw "MWatch runs as administrator: close it from its tray icon, then run publish.ps1 again" }
Start-Sleep -Milliseconds 800
New-Item -ItemType Directory -Force $dest | Out-Null
Copy-Item "$out\*" $dest -Recurse -Force
$sh = New-Object -ComObject WScript.Shell
$l = $sh.CreateShortcut((Join-Path ([Environment]::GetFolderPath("Programs")) "MWatch.lnk"))
$l.TargetPath = Join-Path $dest "MWatch.exe"; $l.WorkingDirectory = $dest; $l.IconLocation = Join-Path $dest "Assets\mwatch.ico"
$l.Description = "MWatch: companion window for Maple Watch"; $l.Save()
Start-Process (Join-Path $dest "MWatch.exe")
"Installed and started: $dest\MWatch.exe (Start menu: MWatch)"
