# Extract ONLY the H723 and motor MCU OTA firmware needed for real RE.
# Usage:
# powershell -NoProfile -ExecutionPolicy Bypass -File .\extract_driveboard_otas.ps1 -ArchivePath "C:\...\Luba-VS_1_30_31_19.zip"
# Does not modify the manufacturer archive; avoids extracting ~282 MB unnecessarily.
param(
    [Parameter(Mandatory=$true)]
    [string]$ArchivePath,
    [string]$OutputDirectory = ".\LUBA_driveboard_RE_OTA"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$resolved = (Resolve-Path -LiteralPath $ArchivePath).Path
if (([IO.Path]::GetExtension($resolved)).ToLowerInvariant() -ne ".zip") {
    throw "Expected a manufacturer ZIP, got: $resolved"
}
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$targetDir = (Resolve-Path -LiteralPath $OutputDirectory).Path

$zip = [System.IO.Compression.ZipFile]::OpenRead($resolved)
try {
    $matches = @($zip.Entries | Where-Object {
        $_.Name -match '^(luba_motor_v|luba2_chassis_v).+\.ota$'
    })
    if ($matches.Count -ne 2) {
        Write-Host "Archive candidates:" -ForegroundColor Yellow
        $zip.Entries |
            Where-Object { $_.Name -match 'motor|chassis|\.ota$' } |
            Select-Object FullName, Length |
            Format-Table -AutoSize
        throw "Expected exactly two OTA files (motor + H723 chassis). Found $($matches.Count)."
    }

    foreach ($entry in $matches) {
        $out = Join-Path $targetDir $entry.Name
        # All output names come from basename; no directory traversal.
        $stream = $entry.Open()
        $file = [IO.File]::Create($out)
        try { $stream.CopyTo($file) }
        finally {
            $file.Dispose()
            $stream.Dispose()
        }
        $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $out).Hash.ToLowerInvariant()
        Write-Host "EXTRACTED $($entry.Name)"
        Write-Host "  bytes: $((Get-Item -LiteralPath $out).Length)"
        Write-Host "  sha256: $hash"
    }
    Write-Host "Upload ONLY these two .ota files for motor/Hall/encoder producer analysis."
}
finally { $zip.Dispose() }
