# Start a temporary private table and show tickets in this console only.
[CmdletBinding()]
param([ValidateRange(1024,65535)][int]$Port=5078)
$ErrorActionPreference='Stop'
$assembly=Join-Path $PSScriptRoot 'Poolshark.Relay.dll'
if (!(Test-Path -LiteralPath $assembly)) { throw 'Extract the relay host archive before starting it.' }
$address="http://127.0.0.1:$Port"
$poolsharkPreviousAdmin=$env:POOLSHARK_ADMIN_KEY
$poolsharkAdmin=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$proc=$null
try {
    $env:POOLSHARK_ADMIN_KEY=$poolsharkAdmin
    $proc=Start-Process -FilePath (Get-Command dotnet -ErrorAction Stop).Source -WindowStyle Hidden -PassThru -ArgumentList @('"' + $assembly + '"','--urls',$address)
    $env:POOLSHARK_ADMIN_KEY=$poolsharkPreviousAdmin
    $table=$null
    for($attempt=0; $attempt -lt 30 -and !$table; $attempt++) {
        if($proc.HasExited) { throw 'Relay exited. Check that ASP.NET Core 10 is installed and the port is free.' }
        try {
            $table=Invoke-RestMethod "$address/tables" -Method Post -Headers @{Authorization="Bearer $poolsharkAdmin"} -TimeoutSec 1
        } catch {
            if($attempt -eq 29) { throw }
            Start-Sleep -Milliseconds 180
        }
    }
    Write-Host ""
    Write-Host "Relay URL  ws://127.0.0.1:$Port"
    Write-Host "Table ID   $($table.table)"
    Write-Host "Player 1   $($table.playerOne)"
    Write-Host "Player 2   $($table.playerTwo)"
    Write-Host "Spectator  $($table.spectator)"
    Write-Host ""
    Write-Host 'Keep this window open. Ctrl+C stops the relay and clears the room.'
    while(!$proc.HasExited) { Start-Sleep -Milliseconds 500 }
} finally {
    $env:POOLSHARK_ADMIN_KEY=$poolsharkPreviousAdmin
    if($null -ne $proc -and !$proc.HasExited) { Stop-Process -Id $proc.Id }
}
