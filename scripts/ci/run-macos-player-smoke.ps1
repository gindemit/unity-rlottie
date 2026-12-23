[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $Player,
    [Parameter(Mandatory = $true)]
    [string] $LogFile,
    [Parameter(Mandatory = $true)]
    [ValidateSet('Gamma', 'Linear')]
    [string] $ExpectedColorSpace,
    [ValidateSet('BuiltIn', 'URP', 'HDRP')]
    [string] $ExpectedPipeline = 'BuiltIn',
    [int] $RunSeconds = 300,
    [ValidateRange(1, 10000)]
    [int] $LifecycleCycles = 12,
    # Control runs only: succeed when the player shows exactly the known Linear color
    # defect (raw sRGB values where decoded ones are expected) and nothing else fails.
    [switch] $ExpectColorDefect
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'assert-smoke-result.ps1')

$executables = @(Get-ChildItem -LiteralPath (Join-Path $Player 'Contents/MacOS') -File)
if ($executables.Count -ne 1) {
    throw "Expected one executable in $Player, found $($executables.Count)."
}
$LogFile = [IO.Path]::GetFullPath($LogFile, $PWD.Path)
$resultFile = "$LogFile.smoke.json"
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $LogFile) | Out-Null
foreach ($staleFile in $LogFile, $resultFile) {
    if (Test-Path -LiteralPath $staleFile -PathType Leaf) {
        Remove-Item -LiteralPath $staleFile -Force
    }
}

$process = Start-Process -FilePath $executables[0].FullName -PassThru -ArgumentList @(
    '-logFile', "`"$LogFile`"",
    '-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720',
    '-lottieSmokeResult', "`"$resultFile`"", '-lottieSmokeQuit',
    '-lottieLifecycleCycles', $LifecycleCycles
)
try {
    $exited = $process.WaitForExit($RunSeconds * 1000)
}
finally {
    if (-not $process.HasExited) {
        Stop-Process -Id $process.Id -Force
        $process.WaitForExit()
    }
}

if (-not $exited -or -not (Test-Path -LiteralPath $resultFile -PathType Leaf)) {
    if (Test-Path -LiteralPath $LogFile) { Get-Content -LiteralPath $LogFile -Tail 150 | Out-Host }
    $reason = if ($exited) { "exited with code $($process.ExitCode) without a result" }
        else { "did not finish within $RunSeconds seconds" }
    throw "RLottie player $reason. See $LogFile"
}

$json = Get-Content -Raw -LiteralPath $resultFile
Write-Host $json
$result = $json | ConvertFrom-Json

if ($ExpectedPipeline -eq 'HDRP') {
    # HDRP disables itself on an unsupported GPU. The texture checks could still pass
    # then, but the run would say nothing about HDRP.
    $unsupported = Select-String -LiteralPath $LogFile -Pattern 'not supported with HDRP',
        'Unable to compile Default Material', "don't support ComputeShaders"
    if ($unsupported) { throw "HDRP did not run on this GPU: $(@($unsupported)[0].Line)" }
}

$expectedExitCode = 0
if ($ExpectColorDefect) {
    $failed = @($result.checks | Where-Object { -not $_.passed })
    if ($failed.Count -eq 0) {
        throw 'Control run passed: the color defect did not reproduce, so this environment cannot validate the fix.'
    }
    if ($failed.Count -ne 1 -or $failed[0].name -ne 'exactColorCalibration' -or $result.error) {
        $details = @($result.error | Where-Object { $_ }) + @($failed | ForEach-Object { "$($_.name): $($_.details)" })
        throw "Control run failed for another reason:`n$($details -join "`n")"
    }
    # The first gray step is encoded as 36 and decodes to 4. Undecoded sampling returns 36.
    $signature = 'grayscaleStep=1 encoded=36 .*?actual=RGBA\((\d+), *(\d+), *(\d+), *255\)'
    if ($failed[0].details -notmatch $signature -or
        @($Matches[1, 2, 3] | Where-Object { [Math]::Abs([int] $_ - 36) -gt 3 }).Count -gt 0) {
        throw "Control run shows a different color error: $($failed[0].details)"
    }
    # Hold everything else to the normal assertions.
    $failed[0].passed = $true
    $result.passed = $true
    $expectedExitCode = 1
}

Assert-LottieSmokeResult -Result $result -Platform macOS -ExpectedGraphicsApi Metal `
    -ExpectedColorSpace $ExpectedColorSpace -ExpectedUploadBackend NativeExternalTexture `
    -MinimumSchemaVersion 5 -RequiredCheckNames exactColorCalibration `
    -ExpectedLifecycleCycles $LifecycleCycles -RequireGraphicsDeviceMetadata -RequireNativeUpload

if ($process.ExitCode -ne $expectedExitCode) {
    throw "RLottie player exited with code $($process.ExitCode), expected $expectedExitCode. See $LogFile"
}
[ordered]@{
    platform = 'macOS'; pipeline = $ExpectedPipeline; colorSpace = $result.colorSpace
    result = if ($ExpectColorDefect) { 'DefectReproduced' } else { 'Passed' }
    checks = $result.checks.Count; backend = $result.animatedImageUploadBackend; device = $result.graphicsDevice
} | ConvertTo-Json -Compress
