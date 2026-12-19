# sopi-devkit Installer (Windows) — lädt das Release-ZIP für diese Plattform,
# prüft die SHA-256 gegen die Release-Prüfsummen und installiert nach
# %LOCALAPPDATA%\devkit (überschreibbar). devkit aktualisiert sich später selbst
# über `devkit update` (ADR 0004).
#
#   irm https://raw.githubusercontent.com/SoftwarePioniere/sopi-devkit/main/install.ps1 | iex
#   .\install.ps1 -Version v0.1.1 -Dir D:\tools\devkit
[CmdletBinding()]
param(
    [string] $Version = "",
    [string] $Dir = (Join-Path $env:LOCALAPPDATA "devkit"),
    [switch] $NoPath
)

$ErrorActionPreference = "Stop"
$repo = "SoftwarePioniere/sopi-devkit"
$api = "https://api.github.com/repos/$repo"

if (-not $Version) {
    $latest = Invoke-RestMethod -Uri "$api/releases/latest" -Headers @{ "User-Agent" = "sopi-devkit-install" }
    if (-not $latest.tag_name) { throw "Kein Release gefunden." }
    $Version = $latest.tag_name
}

$arch = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture
$rid = switch ($arch) {
    ([System.Runtime.InteropServices.Architecture]::X64) { "win-x64" }
    ([System.Runtime.InteropServices.Architecture]::Arm64) { "win-arm64" }
    default { throw "Nicht unterstützte Architektur: $arch" }
}

$asset = "devkit-$rid-$Version.zip"
$assetUrl = "https://github.com/$repo/releases/download/$Version/$asset"
$sumsUrl = "https://github.com/$repo/releases/download/$Version/SHA256SUMS.txt"

$tmp = Join-Path $env:TEMP ("devkit-install-" + [guid]::NewGuid().ToString("n").Substring(0, 8))
New-Item -ItemType Directory -Path $tmp | Out-Null

try {
    Write-Host "Plattform: $rid · Version: $Version"
    Write-Host "Lade $asset …"
    $zip = Join-Path $tmp $asset
    Invoke-WebRequest -Uri $assetUrl -OutFile $zip -UseBasicParsing

    Write-Host "Lade Prüfsummen …"
    $sumsFile = Join-Path $tmp "SHA256SUMS.txt"
    Invoke-WebRequest -Uri $sumsUrl -OutFile $sumsFile -UseBasicParsing

    $expected = $null
    foreach ($line in Get-Content $sumsFile) {
        $parts = $line -split "\s+", 2
        if ($parts.Count -eq 2 -and $parts[1].TrimStart("./") -eq $asset) {
            $expected = $parts[0]
            break
        }
    }
    if (-not $expected) { throw "Keine Prüfsumme für $asset im Release." }

    $actual = (Get-FileHash -Path $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $expected.ToLowerInvariant()) {
        throw "SHA-256 stimmt nicht: erwartet $expected, erhalten $actual"
    }
    Write-Host "SHA-256 ok"

    $pkg = Join-Path $tmp "pkg"
    Expand-Archive -Path $zip -DestinationPath $pkg -Force
    if (-not (Test-Path (Join-Path $pkg "devkit.exe"))) { throw "devkit im ZIP nicht gefunden." }

    if (Test-Path $Dir) { Remove-Item $Dir -Recurse -Force }
    New-Item -ItemType Directory -Path $Dir -Force | Out-Null
    Copy-Item -Path (Join-Path $pkg "*") -Destination $Dir -Recurse -Force

    if (-not $NoPath) {
        $userPath = [Environment]::GetEnvironmentVariable("Path", "User")
        $parts = @()
        if ($userPath) { $parts = $userPath -split ";", 0, "SimpleMatch" | Where-Object { $_ } }
        if ($parts -notcontains $Dir) {
            [Environment]::SetEnvironmentVariable("Path", (($parts + $Dir) -join ";"), "User")
            $env:Path = "$env:Path;$Dir"
            Write-Host "PATH (Benutzer) ergänzt: $Dir — neue Terminals nutzen 'devkit' direkt."
        }
    }

    Write-Host "Installiert unter $Dir"
    & (Join-Path $Dir "devkit.exe") version
    Write-Host ""
    Write-Host "Nächster Schritt: in ein Config-Repo wechseln (devkit.yaml) und 'devkit' starten."
}
finally {
    Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
}
