$ErrorActionPreference='Stop'
$wrangler = "$env:USERPROFILE\Documents\Codex\EventHorizon\relay\cloudflare\node_modules\.bin\wrangler.cmd"
if(!(Test-Path -LiteralPath $wrangler)) {throw 'Wrangler was not found in the Event Horizon folder.'}
$config=Join-Path $PSScriptRoot 'wrangler.jsonc'
Push-Location -LiteralPath $PSScriptRoot
try {
    $manifest=Get-Content (Join-Path $PSScriptRoot 'repo.json') -Raw | ConvertFrom-Json
    $releaseBuild=@($manifest)[0].AssemblyVersion
    if($releaseBuild -notmatch '^\d+\.\d+\.\d+\.\d+$'){throw 'Invalid relay release version.'}
    $deploymentConfig=Get-Content $config -Raw | ConvertFrom-Json
    $deploymentConfig.vars | Add-Member -NotePropertyName POOLSHARK_RELAY_BUILD -NotePropertyValue $releaseBuild -Force
    [IO.File]::WriteAllText($config,($deploymentConfig|ConvertTo-Json -Depth 16),[Text.UTF8Encoding]::new($false))
    & $wrangler deploy --config $config
    if($LASTEXITCODE -ne 0){throw 'Deploy did not finish. Check that Docker is running and Wrangler is signed in.'}
    $health=Invoke-RestMethod 'https://poolshark-relay.kaerlath.workers.dev/health' -TimeoutSec 15
    if($health.protocol -ne 'poolshark.v4' -or !$health.configured){throw 'Worker health did not verify.'}
    $health | Format-List
    Write-Host 'Worker is responding. Checking eight-player Guild & Gild, the expanded Bright Trial library, Crystal Dominion, Cards Against Eorzea, the poker timer and shared dice on the actual container.'
    & (Join-Path $PSScriptRoot 'Verify-Poolshark-DiceShare.ps1') -GuildLarge
    & (Join-Path $PSScriptRoot 'Verify-Poolshark-DiceShare.ps1') -Trivia
    & (Join-Path $PSScriptRoot 'Verify-Poolshark-DiceShare.ps1') -Dominion
    & (Join-Path $PSScriptRoot 'Verify-Poolshark-DiceShare.ps1') -Quips
    & (Join-Path $PSScriptRoot 'Verify-Poolshark-DiceShare.ps1') -PokerTimer
    & (Join-Path $PSScriptRoot 'Verify-Poolshark-DiceShare.ps1')
} finally { Pop-Location }
