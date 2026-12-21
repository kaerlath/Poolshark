$ErrorActionPreference='Stop'
$wrangler = "$env:USERPROFILE\Documents\Codex\EventHorizon\relay\cloudflare\node_modules\.bin\wrangler.cmd"
if(!(Test-Path -LiteralPath $wrangler)) {throw 'Wrangler was not found in the Event Horizon folder.'}
$config=Join-Path $PSScriptRoot 'wrangler.jsonc'
Push-Location -LiteralPath $PSScriptRoot
try {
    & $wrangler deploy --config $config
    if($LASTEXITCODE -ne 0){throw 'Deploy did not finish. Check that Docker is running and Wrangler is signed in.'}
    $health=Invoke-RestMethod 'https://poolshark-relay.kaerlath.workers.dev/health' -TimeoutSec 15
    if($health.protocol -ne 'poolshark.v4' -or !$health.configured){throw 'Worker health did not verify.'}
    $health | Format-List
    Write-Host 'Worker is responding. Checking Crystal Dominion, Cards Against Eorzea, the poker timer and shared dice on the actual container.'
    & (Join-Path $PSScriptRoot 'Verify-Poolshark-DiceShare.ps1') -Dominion
    & (Join-Path $PSScriptRoot 'Verify-Poolshark-DiceShare.ps1') -Quips
    & (Join-Path $PSScriptRoot 'Verify-Poolshark-DiceShare.ps1') -PokerTimer
    & (Join-Path $PSScriptRoot 'Verify-Poolshark-DiceShare.ps1')
} finally { Pop-Location }
