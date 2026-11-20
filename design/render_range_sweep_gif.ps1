$ErrorActionPreference = 'Stop'
$designDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$source = Join-Path $designDir 'stress_test_range_sweep.svg'
$output = Join-Path $designDir 'stress_test_range_sweep.gif'
$edge = 'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'
if (!(Test-Path -LiteralPath $edge)) { throw 'Microsoft Edge is required for SVG rendering.' }
if (!(Test-Path -LiteralPath $source)) { throw 'Generate the range-sweep SVG first.' }

$renderRoot = Join-Path $env:TEMP ('luba_stress_range_' + $PID)
New-Item -ItemType Directory -Path $renderRoot -Force | Out-Null
$renderSvg = Join-Path $renderRoot 'preview.svg'
Copy-Item -LiteralPath $source -Destination $renderSvg -Force
$renderUri = 'file:///' + ($renderSvg -replace '\\', '/')
$gifFrames = [System.Collections.Generic.List[string]]::new()
Add-Type -AssemblyName System.Drawing

foreach ($ms in 150..8150 | Where-Object { ($_ - 150) % 500 -eq 0 }) {
    $png = Join-Path $renderRoot ("frame_$ms.png")
    $gif = Join-Path $renderRoot ("frame_$ms.gif")
    $profile = Join-Path $renderRoot ("edge_$ms")
    $arguments = @(
        '--headless=new', '--disable-gpu', '--no-sandbox',
        "--user-data-dir=$profile", '--window-size=1649,928',
        "--virtual-time-budget=$ms", "--screenshot=$png", $renderUri)
    $process = Start-Process -FilePath $edge -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $png)) {
        throw "Edge failed to render frame at $ms ms."
    }
    $bitmap = [System.Drawing.Bitmap]::FromFile($png)
    try { $bitmap.Save($gif, [System.Drawing.Imaging.ImageFormat]::Gif) }
    finally { $bitmap.Dispose() }
    $gifFrames.Add($gif)
    Write-Host "Rendered $($gifFrames.Count)/17"
}

& python (Join-Path $designDir 'assemble_gif.py') $output @gifFrames
if ($LASTEXITCODE -ne 0) { throw 'GIF assembly failed.' }
$image = [System.Drawing.Image]::FromFile($output)
try {
    $frameCount = $image.GetFrameCount([System.Drawing.Imaging.FrameDimension]::Time)
    if ($frameCount -ne 17) { throw "Expected 17 GIF frames, found $frameCount." }
    Write-Host "Verified $frameCount frames, $((Get-Item -LiteralPath $output).Length) bytes"
}
finally { $image.Dispose() }
