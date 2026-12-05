# Administer existing Poolshark tables using the already-configured relay secret.
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
[Net.ServicePointManager]::SecurityProtocol=[Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
$root='https://poolshark-relay.kaerlath.workers.dev/admin/tables'
$secret=Read-Host 'Poolshark admin secret' -AsSecureString
if($null -eq $secret -or $secret.Length -lt 32){throw 'Enter the existing POOLSHARK_ADMIN_KEY (at least 32 characters).'}
try {
    $credential=[System.Net.NetworkCredential]::new('',$secret)
    $headers=@{ Authorization="Bearer $($credential.Password)" }
    while($true){
        $tables=@((Invoke-RestMethod -Method Get -Uri $root -Headers $headers -TimeoutSec 20) | Where-Object {$_} | Sort-Object title,code)
        if($tables.Count -eq 0){Write-Host 'No tables are currently on this relay.';break}
        Write-Host ''
        for($i=0;$i -lt $tables.Count;$i++){
            $t=$tables[$i]
            $game=if([int]$t.options.game -eq 1){'9-ball'}else{'8-ball'}
            $visibility=if($t.public){'public'}else{'private'}
            Write-Host ("{0}. {1} [{2}, {3}]  {4}, {5} watching" -f ($i+1),$t.title,$game,$visibility,$t.phase,$t.spectators)
            foreach($p in $t.players){
                $status=if($p.connected){'connected'}elseif($p.claimed){'reserved, disconnected'}else{'open'}
                $display=if($p.name){$p.name}else{'-'}
                Write-Host ("   Player {0}: {1} ({2})" -f ([int]$p.seat+1),$display,$status)
            }
        }
        $number=Read-Host 'Table number, R to refresh, or Q to quit'
        if($number -eq 'q'){break}
        if($number -eq 'r'){continue}
        $index=0
        if(![int]::TryParse($number,[ref]$index) -or $index -lt 1 -or $index -gt $tables.Count){continue}
        $target=$tables[$index-1]
        if($target.code -notmatch '^[0-9a-f]{16}$'){throw 'Unexpected table code. Nothing was changed.'}
        $action=Read-Host 'END table, FREE a disconnected seat, FORCE a still-connected seat, or Enter to go back'
        if($action -eq 'end'){
            if((Read-Host 'Type END again to close this table and discard its current game') -eq 'end'){
                $null=Invoke-RestMethod -Method Delete -Uri "$root/$($target.code)" -Headers $headers -TimeoutSec 20
                Write-Host 'Table ended and removed from the lobby.' -ForegroundColor Green
            }
        } elseif($action -in @('free','force')) {
            $pick=Read-Host 'Player number (1 or 2)'
            if($pick -notmatch '^[12]$'){continue}
            $force=$action -eq 'force'
            $seat=[int]$pick-1
            if($force -and (Read-Host "Type FORCE again to disconnect and revoke Player $pick") -ne 'force'){continue}
            try {
                $uri="$root/$($target.code)/seats/$seat"
                if($force){ $uri+='?force=true' }
                $null=Invoke-RestMethod -Method Delete -Uri $uri -Headers $headers -TimeoutSec 20
                Write-Host 'Seat released. The board is intact and another player can take the seat.' -ForegroundColor Green
            } catch {
                if($_.ErrorDetails.Message){Write-Host $_.ErrorDetails.Message -ForegroundColor Yellow}
                else {Write-Host $_.Exception.Message -ForegroundColor Yellow}
            }
        }
    }
} finally {
    Remove-Variable headers,credential -ErrorAction SilentlyContinue
    $secret.Dispose()
}
