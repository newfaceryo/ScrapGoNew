# Rebuild the actual Windows player, check camera output, then run two peer processes.
[CmdletBinding()]
param(
    [string]$Editor = 'C:\Program Files\Tuanjie\Hub\Editor\2022.3.62t2\Editor\Tuanjie.exe',
    [switch]$SkipBuild,
    [string]$PlayerPath
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$outDir = Join-Path $root 'Artifacts'
$player = Join-Path $outDir 'Windows\ScrapGo.exe'
if ($PlayerPath) {
    if (!$SkipBuild) { throw 'Supply -SkipBuild to check a previously unpacked build.' }
    $player = (Resolve-Path -LiteralPath $PlayerPath).Path
}
$probe = Join-Path $outDir 'bin\ScrapGo.Probe\Release\net8.0\ScrapGo.Probe.dll'
if (!(Test-Path -LiteralPath $probe)) { throw 'Run python -B Tests/verify.py first.' }
$baseline = & dotnet $probe arena
if ($LASTEXITCODE -ne 0 -or $baseline -notmatch '^OK ([0-9A-F]{64})$') { throw 'Reference simulation failed.' }
$expected = $Matches[1]

function Start-ScrapGoCheck {
    param([string]$Program, [string[]]$Options, [string]$Name)
    $log = Join-Path $outDir "$Name.log"
    $arguments = @($Options) + @('-logFile', $log)
    $quoted = foreach ($argument in $arguments) { '"' + $argument + '"' }
    $process = Start-Process -FilePath $Program -ArgumentList $quoted -WorkingDirectory (Split-Path $Program) -WindowStyle Hidden -PassThru
    return [pscustomobject]@{ Process = $process; Log = $log }
}

function Confirm-ScrapGoCheck {
    param($Check, [string]$Marker, [int]$Seconds = 85, [string]$Digest = $expected)
    if (!$Check.Process.WaitForExit(1000 * $Seconds)) {
        throw "Process $($Check.Process.Id) has not finished. Check $($Check.Log)"
    }
    $lines = Get-Content -LiteralPath $Check.Log -Encoding UTF8
    $lines | Where-Object { $_ -match '^SCRAPGO_' } | Write-Output
    if ($Check.Process.ExitCode -ne 0 -or !($lines -match $Marker) -or
        !($lines -match "^SCRAPGO_.*CHECK_OK .* $Digest$") -or
        ($lines -match '^(?:Unhandled Exception|NullReferenceException|InvalidOperationException|MissingReferenceException|SCRAPGO_BLANK_FRAME)')) {
        throw "Check failed. See $($Check.Log)"
    }
}

function Test-ScrapGoPort {
    $endpoints = [System.Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners()
    return [bool]($endpoints | Where-Object { $_.Port -eq 28732 })
}

if (!$SkipBuild) {
    $client = Join-Path $root 'Client'
    if (Test-Path -LiteralPath (Join-Path $client 'Temp\UnityLockfile')) { throw 'Close this project in the editor before building.' }
    $editorTest = Start-ScrapGoCheck $Editor @('-batchmode', '-nographics', '-quit', '-projectPath', $client,
        '-executeMethod', 'ScrapGo.Editor.BuildCheck.Windows') 'editor-m2'
    Confirm-ScrapGoCheck $editorTest '^SCRAPGO_BUILD_OK ' 300
}

foreach ($resolution in @(@(1280,720), @(1440,900))) {
    $render = Start-ScrapGoCheck $player @('-batchmode','-screen-fullscreen','0','-screen-width',
        $resolution[0],'-screen-height',$resolution[1],'-scrapgoCheck') "window-$($resolution[0])"
    Confirm-ScrapGoCheck $render '^SCRAPGO_PLAYER_CHECK_OK A '
    foreach ($frame in 'deal','plan','help','report','events','finish','host','invite','join','review','special','overcharge') {
        $size = "$($resolution[0])x$($resolution[1])"
        if (!(Select-String -LiteralPath $render.Log -Pattern "^SCRAPGO_FRAME $frame $size " -Quiet)) {
            throw "Missing $frame frame at $size"
        }
    }
}

if (Test-ScrapGoPort) { throw 'The local test port 28732 is already occupied.' }
$left = Start-ScrapGoCheck $player @('-batchmode','-nographics','-scrapgoPeerA') 'peer-a'
$deadline = [DateTime]::UtcNow.AddSeconds(30)
while (!(Test-ScrapGoPort)) {
    if ([DateTime]::UtcNow -gt $deadline -or $left.Process.HasExited) { throw 'Peer A failed to listen.' }
    Start-Sleep -Milliseconds 125
}
$right = Start-ScrapGoCheck $player @('-batchmode','-nographics','-scrapgoPeerB') 'peer-b'
Confirm-ScrapGoCheck $left '^SCRAPGO_PLAYER_CHECK_OK A '
Confirm-ScrapGoCheck $right '^SCRAPGO_PLAYER_CHECK_OK B '
Write-Output "PASS Windows player, camera and two peers. Reference $expected"

# Only pass a local test port and the public deal seed, never a network address.
$testId = [Guid]::NewGuid().ToString('N').Substring(0,8)
$hostCheck = Start-ScrapGoCheck $player @('-batchmode','-scrapgoInviteA') "invite-a-$testId"
$deadline = [DateTime]::UtcNow.AddSeconds(35)
do {
    if ([DateTime]::UtcNow -gt $deadline -or $hostCheck.Process.HasExited) {
        throw "Test invitation was not created. See $($hostCheck.Log)"
    }
    Start-Sleep -Milliseconds 100
    if (Test-Path -LiteralPath $hostCheck.Log) {
        $created = Select-String -LiteralPath $hostCheck.Log -Pattern '^SCRAPGO_TEST_ROOM ([0-9]{4,5}) ([0-9]{8})$'
        if ($created) { break }
    }
} while ($true)
$port = $created.Matches[0].Groups[1].Value
$seed = $created.Matches[0].Groups[2].Value
$guestCheck = Start-ScrapGoCheck $player @('-batchmode','-scrapgoInviteB',$port,$seed) "invite-b-$testId"
$reference = & dotnet $probe seeded-arena $seed
if ($LASTEXITCODE -ne 0 -or $reference -notmatch '^OK ([0-9A-F]{64})$') { throw 'Invitation reference failed.' }
$digest = $Matches[1]
Confirm-ScrapGoCheck $hostCheck '^SCRAPGO_PLAYER_CHECK_OK A ' -Digest $digest
Confirm-ScrapGoCheck $guestCheck '^SCRAPGO_PLAYER_CHECK_OK B ' -Digest $digest
Write-Output "PASS invitation via two Windows players on loopback. Seed $seed, reference $digest"
