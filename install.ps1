[CmdletBinding()]
param(
    [string]$Repository = "Majkelek2563/CLI-dl"
)

$ErrorActionPreference = "Stop"
$installDirectory = Join-Path $env:LOCALAPPDATA "Programs\CLI-dl"
$executablePath = Join-Path $installDirectory "clidl.exe"
$temporaryPath = Join-Path $env:TEMP "clidl-windows-x64.zip"

Write-Host "Finding the latest CLI-dl release..."
$headers = @{ "User-Agent" = "CLI-dl-Installer" }
$release = Invoke-RestMethod "https://api.github.com/repos/$Repository/releases/latest" -Headers $headers
$asset = $release.assets | Where-Object { $_.name -eq "clidl-windows-x64.zip" } | Select-Object -First 1
if (-not $asset) {
    throw "The latest GitHub release does not contain clidl-windows-x64.zip."
}

New-Item -ItemType Directory -Path $installDirectory -Force | Out-Null
Write-Host "Downloading CLI-dl $($release.tag_name)..."
Invoke-WebRequest $asset.browser_download_url -Headers $headers -OutFile $temporaryPath
Expand-Archive -LiteralPath $temporaryPath -DestinationPath $installDirectory -Force
Remove-Item -LiteralPath $temporaryPath -Force
if (-not (Test-Path -LiteralPath $executablePath)) {
    throw "The release archive does not contain clidl.exe."
}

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
Write-Host "FFmpeg is bundled. On first run, CLI-dl can install Python and yt-dlp if they are missing."
