[CmdletBinding()]
param(
    [string]$Repository = "MichuytDev/CLI-dl"
)

$ErrorActionPreference = "Stop"
$installDirectory = Join-Path $env:LOCALAPPDATA "Programs\CLI-dl"
$executablePath = Join-Path $installDirectory "clidl.exe"
$temporaryPath = Join-Path $env:TEMP "clidl-download.exe"

Write-Host "Finding the latest CLI-dl release..."
$headers = @{ "User-Agent" = "CLI-dl-Installer" }
$release = Invoke-RestMethod "https://api.github.com/repos/$Repository/releases/latest" -Headers $headers
$asset = $release.assets | Where-Object { $_.name -eq "clidl.exe" } | Select-Object -First 1
if (-not $asset) {
    throw "The latest GitHub release does not contain clidl.exe."
}

New-Item -ItemType Directory -Path $installDirectory -Force | Out-Null
Write-Host "Downloading CLI-dl $($release.tag_name)..."
Invoke-WebRequest $asset.browser_download_url -Headers $headers -OutFile $temporaryPath
Move-Item -LiteralPath $temporaryPath -Destination $executablePath -Force

$userPath = [Environment]::GetEnvironmentVariable("Path", "User")
$pathEntries = @($userPath -split ";" | Where-Object { $_ })
$normalizedDirectory = $installDirectory.TrimEnd("\")
$alreadyOnPath = $pathEntries | Where-Object {
    $_.Trim().TrimEnd("\") -ieq $normalizedDirectory
}
if (-not $alreadyOnPath) {
    $newUserPath = if ($userPath) { "$userPath;$installDirectory" } else { $installDirectory }
    [Environment]::SetEnvironmentVariable("Path", $newUserPath, "User")
}

Write-Host ""
Write-Host "CLI-dl is installed. Open a new CMD or PowerShell window and type: clidl"
Write-Host "On first run, CLI-dl can install Python and yt-dlp if they are missing."
