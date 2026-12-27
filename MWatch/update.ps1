# Downloads the newest MWatch release from GitHub and puts it over the installed copy. MWatch starts it on launch
# when a newer release exists. The download is used only when its SHA-256 matches the one GitHub lists for it.
param([string]$Dest = $PSScriptRoot, [switch]$Tray)
$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
$work = Join-Path ([IO.Path]::GetTempPath()) ("mwatch-update-" + [guid]::NewGuid().ToString("N"))
try {
    "1/4 Looking up the newest release..."
    $release = Invoke-RestMethod "https://api.github.com/repos/or1n/or1ns-web-msclassic-mwatch/releases/latest" -Headers @{ "User-Agent" = "MWatch" }
    $asset = $release.assets | Where-Object { $_.name -match '^MWatch-\d+\.\d+\.\d+-win-x64\.zip$' } | Select-Object -First 1
    if (-not $asset -or $asset.digest -notmatch '^sha256:[0-9a-f]{64}$') { throw "the release has no app download with a checksum" }
    New-Item -ItemType Directory -Force $work | Out-Null
    $zip = Join-Path $work $asset.name
    "2/4 Downloading $($asset.name) ($([math]::Round($asset.size / 1MB)) MB)..."
    Invoke-WebRequest $asset.browser_download_url -OutFile $zip -UseBasicParsing -Headers @{ "User-Agent" = "MWatch" }
    if ((Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant() -ne $asset.digest.Substring(7)) { throw "the download does not match its checksum" }
    "3/4 Unpacking..."
    $new = Join-Path $work "app"
    Expand-Archive $zip $new
    "4/4 Installing..."
    while ($true) {
        try { Get-Process MWatch -ErrorAction SilentlyContinue | Where-Object { -not $_.Path -or $_.Path -like "$Dest*" } | Stop-Process -Force; break }
        # an MWatch running as administrator cannot be stopped from here
        catch { $null = Read-Host "Close MWatch from its tray icon (it runs as administrator), then press Enter" }
    }
    Start-Sleep -Milliseconds 800
    Copy-Item "$new\*" $Dest -Recurse -Force
    "Updated to $($release.tag_name)."
}
catch {
    "Update failed, the installed version is unchanged: $_"
    $null = Read-Host "Press Enter to close"
}
finally {
    if (Test-Path $work) { Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue }
}
$exe = Join-Path $Dest "MWatch.exe"
if (-not (Get-Process MWatch -ErrorAction SilentlyContinue)) { if ($Tray) { Start-Process $exe -ArgumentList "--tray" } else { Start-Process $exe } }
