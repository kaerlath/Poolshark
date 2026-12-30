[CmdletBinding()]
param([string]$Relay='https://poolshark-relay.kaerlath.workers.dev',[switch]$PokerTimer,[switch]$Quips,[switch]$Dominion,[switch]$Trivia,[switch]$GuildLarge,[switch]$Pool26,[switch]$Bowling33,[switch]$All)
$ErrorActionPreference='Stop'
if($All){
    if(([uri]$Relay).Host -eq 'poolshark-relay.kaerlath.workers.dev'){
        for($attempt=1;$attempt -le 4;$attempt++){
            try{
                $status=Invoke-RestMethod -Method Post -Uri "$Relay/ready" -TimeoutSec 40
                if($status.protocol -ne 'poolshark.v4' -or !$status.build){throw 'No server build returned.'}
                Write-Host "Running game server build $($status.build)"
                if($status.build -eq '0.34.2.0'){break}
                throw "Expected 0.34.2.0 but found $($status.build)."
            }catch{
                Write-Warning "Server startup check $attempt of 4 failed. $($_.Exception.Message) $($_.ErrorDetails)"
                if($attempt -eq 4){throw}
                Start-Sleep -Seconds (5*$attempt)
            }
        }
    }
    & $PSCommandPath -Relay $Relay -Pool26
    & $PSCommandPath -Relay $Relay -Bowling33
    & $PSCommandPath -Relay $Relay -GuildLarge
    & $PSCommandPath -Relay $Relay -Trivia
    & $PSCommandPath -Relay $Relay -Dominion
    & $PSCommandPath -Relay $Relay -Quips
    & $PSCommandPath -Relay $Relay -PokerTimer
    & $PSCommandPath -Relay $Relay
    return
}
$hostTicket=$null
$sockets=[Collections.Generic.List[Net.WebSockets.ClientWebSocket]]::new()
$cts=[Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(75))
function Open-CheckSocket($ticket){
    $socket=[Net.WebSockets.ClientWebSocket]::new()
    $sockets.Add($socket)
    $socket.Options.AddSubProtocol('poolshark.v4')
    $socket.Options.SetRequestHeader('Authorization',('Bearer '+$ticket.token))
    foreach($name in @('Board','Classics','Wyrm-Adventure','Poker','Quips','Dominion','Skyline-Trial','Guild','Guild-Large','Flexible-Board','Pool26','Cards29','Bowling33')){$socket.Options.SetRequestHeader("X-Poolshark-$name",'1')}
    $wsUri=[UriBuilder]::new($Relay)
    $wsUri.Scheme=if($wsUri.Scheme -eq 'https'){'wss'}else{'ws'}
    $wsUri.Path="/tables/$($ticket.code)/ws"
    $socket.ConnectAsync($wsUri.Uri,$cts.Token).GetAwaiter().GetResult()|Out-Null
    return $socket
}
function Read-CheckNotice($socket){
    $buffer=[byte[]]::new(16384)
    $stream=[IO.MemoryStream]::new()
    try{
        do{
            $frame=$socket.ReceiveAsync([ArraySegment[byte]]::new($buffer),$cts.Token).GetAwaiter().GetResult()
            if($frame.MessageType -eq 'Close'){throw 'Test socket closed.'}
            $stream.Write($buffer,0,$frame.Count)
        }until($frame.EndOfMessage)
        return ConvertFrom-Json -InputObject ([Text.Encoding]::UTF8.GetString($stream.ToArray()))
    }finally{$stream.Dispose()}
}
function Read-CheckFrame($socket){
    while($true){
        $notice=Read-CheckNotice $socket
        if($notice.kind -eq 'rejected'){throw 'The relay rejected the verification action.'}
        $property=$notice.PSObject.Properties['frame']
        if($null -ne $property -and $null -ne $property.Value){return $property.Value}
    }
}
function Get-CheckProperty($object,[string]$name){
    if($null -eq $object){return $null}
    $property=$object.PSObject.Properties[$name]
    if($null -ne $property){return $property.Value}
    return $null
}
try{
    if($Bowling33){
        $hostTicket=Invoke-RestMethod -Method Post -Uri "$Relay/lobby" -ContentType 'application/json' -Body (@{
            name='Lane check';title='Temporary Baker check';supportsBowling=$true;supportsBowling33=$true
            options=@{bowling=3;laneMode=3;oil=2;lane=1}
        }|ConvertTo-Json -Compress -Depth 4) -TimeoutSec 40
        if(!(Get-CheckProperty $hostTicket 'bowling33')){throw 'Server is missing the new lane physics.'}
        $a=Open-CheckSocket $hostTicket
        $frame=Read-CheckFrame $a
        if($frame.options.laneMode -ne 3 -or $frame.options.oil -ne 2 -or $frame.bowling.rolls.Count -ne 2){throw 'Baker doubles settings did not verify.'}
        Write-Host 'Verified Baker doubles, shared scorecards and lane settings.' -ForegroundColor Green
        return
    }
    if($Pool26){
        $oldRelay='The game server is still missing Poolshark 0.26 support. Let active games finish and check private tables and tournaments as well as the public lobby. Once the relay is idle, run .\Distribute-Poolshark.ps1 -ResumeAfterRelay. Do not skip verification.'
        try{
            $hostTicket=Invoke-RestMethod -Method Post -Uri "$Relay/lobby" -ContentType 'application/json' -Body (@{
                name='Pool check 1';title='Temporary pool verification';supportsPool26=$true
                options=@{game=4;poolPlayers=3;cloth=2;pockets=2}
            }|ConvertTo-Json -Compress -Depth 4) -TimeoutSec 40
        }catch{
            # Older relays reject game 4 before returning a ticket. Only on a
            # definitive 400, ask for a compatible ticket to check capability.
            # Keep it in hostTicket so the outer finally closes it on any exit.
            $rejection=$_
            $response=Get-CheckProperty $_.Exception 'Response'
            if([int](Get-CheckProperty $response 'StatusCode') -ne 400){throw}
            try{
                $hostTicket=Invoke-RestMethod -Method Post -Uri "$Relay/lobby" -ContentType 'application/json' -Body (@{
                    name='Pool check 1';title='Temporary relay version check';supportsPool26=$true
                    options=@{game=0}
                }|ConvertTo-Json -Compress -Depth 4) -TimeoutSec 20
            }catch{
                throw "The three-player pool check returned HTTP 400, and the 8-ball version check failed. $($_.Exception.Message)"
            }
            if((Get-CheckProperty $hostTicket 'owner') -eq $true -and !(Get-CheckProperty $hostTicket 'pool26')){throw $oldRelay}
            # A valid 8-ball ticket never counts as a successful 0.26 test.
            throw $rejection
        }
        if(!(Get-CheckProperty $hostTicket 'pool26')){throw $oldRelay}
        if(!(Get-CheckProperty $hostTicket 'euchre')){throw 'The running relay lacks Euchre support. Retry with -ResumeAfterRelay after the container updates.'}
        if(!(Get-CheckProperty $hostTicket 'cards29')){throw 'The running server is older than 0.29. Finish tables and tournaments and retry with -ResumeAfterRelay.'}
        $a=Open-CheckSocket $hostTicket
        foreach($number in 2..3){
            $peer=Invoke-RestMethod -Method Post -Uri "$Relay/lobby/$($hostTicket.code)/join" -ContentType 'application/json' -Body (@{
                name="Pool check $number";supportsPool26=$true
            }|ConvertTo-Json -Compress) -TimeoutSec 15
            $null=Open-CheckSocket $peer
        }
        do{$frame=Read-CheckFrame $a}until(!$frame.session.waitingForPlayers)
        if($frame.options.cloth -ne 2 -or $frame.options.pockets -ne 2 -or $frame.state.lives.Count -ne 3){throw 'Unexpected pool settings or roster.'}
        $body=@{kind='shoot';seq=$frame.seq;angle=0;speed=0.15}|ConvertTo-Json -Compress
        $bytes=[Text.Encoding]::UTF8.GetBytes($body)
        $a.SendAsync([ArraySegment[byte]]::new($bytes),[Net.WebSockets.WebSocketMessageType]::Text,$true,$cts.Token).GetAwaiter().GetResult()|Out-Null
        do{$frame=Read-CheckFrame $a}until($frame.poolShotId -gt 0 -and !$frame.moving)
        if($frame.state.lives[0] -ne 2 -or $frame.state.shooter -ne 1 -or $frame.statistics[0].shots -ne 1){throw 'The relay did not resolve the opening shot correctly.'}
        Write-Host 'Verified Last Cue Standing, table settings, turn change and pool statistics.' -ForegroundColor Green
        return
    }
    if($GuildLarge){
        $hostTicket=Invoke-RestMethod -Method Post -Uri "$Relay/lobby" -ContentType 'application/json' -Body (@{
            name='Guild check 1';title='Temporary Guild & Gild verification for eight players';supportsBoard=$true;supportsGuild=$true;supportsGuildLarge=$true;
            options=@{boardGame=4;boardSeats=8;guildRounds=8}
        }|ConvertTo-Json -Compress -Depth 4) -TimeoutSec 40
        $a=Open-CheckSocket $hostTicket
        foreach($number in 2..8){
            $peer=Invoke-RestMethod -Method Post -Uri "$Relay/lobby/$($hostTicket.code)/join" -ContentType 'application/json' -Body (@{
                name="Guild check $number";supportsBoard=$true;supportsGuild=$true;supportsGuildLarge=$true
            }|ConvertTo-Json -Compress) -TimeoutSec 15
            if($peer.seat -ne $number-1){throw 'Guild relay allocated an unexpected seat.'}
            $null=Open-CheckSocket $peer
        }
        $viewer=Invoke-RestMethod -Method Post -Uri "$Relay/lobby/$($hostTicket.code)/join" -ContentType 'application/json' -Body (@{
            name='Guild spectator';spectate=$true;supportsBoard=$true;supportsGuild=$true;supportsGuildLarge=$true
        }|ConvertTo-Json -Compress) -TimeoutSec 15
        $watch=Open-CheckSocket $viewer
        do{$frame=Read-CheckFrame $a;$guild=Get-CheckProperty (Get-CheckProperty $frame 'board') 'guild';$session=Get-CheckProperty $frame 'session'}until($session -and !$session.waitingForPlayers -and $guild -and @($frame.guests|Where-Object {$_.seat -lt 0 -and $_.connected}).Count -gt 0)
        if($guild.gold.Count -ne 8 -or $guild.position.Count -ne 8 -or $guild.tokens.Count -ne 8){throw 'Guild & Gild did not initialize eight merchants.'}
        $heartbeat=Invoke-WebRequest -UseBasicParsing -Uri "$Relay/tables/$($hostTicket.code)/heartbeat" -Headers @{Authorization=('Bearer '+$hostTicket.token)} -TimeoutSec 15
        if([int]$heartbeat.StatusCode -ne 204){throw 'Relay connection heartbeat did not verify.'}
        $body=@{kind='board-act';seq=$frame.seq;board=@{kind='roll';diceStyle=@{skin=19;pips='constellation';texture='elemental'}}}|ConvertTo-Json -Compress -Depth 5
        $bytes=[Text.Encoding]::UTF8.GetBytes($body)
        $split=[int]($bytes.Length/2)
        $a.SendAsync([ArraySegment[byte]]::new($bytes,0,$split),[Net.WebSockets.WebSocketMessageType]::Text,$false,$cts.Token).GetAwaiter().GetResult()|Out-Null
        $a.SendAsync([ArraySegment[byte]]::new($bytes,$split,$bytes.Length-$split),[Net.WebSockets.WebSocketMessageType]::Text,$true,$cts.Token).GetAwaiter().GetResult()|Out-Null
        do{$frame=Read-CheckFrame $watch;$board=Get-CheckProperty $frame 'board';$guild=Get-CheckProperty $board 'guild';$roll=Get-CheckProperty $board 'diceRoll'}until($guild -and $roll -and $roll.seat -eq 0)
        if($roll.faces.Count -ne 2 -or $roll.style.skin -ne 19){throw 'The Guild spectator did not receive the accepted styled dice roll.'}
        Write-Host 'Verified live: Guild & Gild accepts eight merchants, connection heartbeats, fragmented messages, long room names and shared styled dice.' -ForegroundColor Green
        return
    }
    if($Trivia){
        $hostTicket=Invoke-RestMethod -Method Post -Uri "$Relay/lobby" -ContentType 'application/json' -Body (@{
            name='Trivia check A';title='Temporary Bright Trial library verification';supportsBoard=$true;supportsSkylineTrial=$true;supportsFlexibleBoardLobby=$true;
            options=@{boardGame=6;boardSeats=6;flexibleBoardLobby=$true}
        }|ConvertTo-Json -Compress -Depth 4) -TimeoutSec 40
        $peer=Invoke-RestMethod -Method Post -Uri "$Relay/lobby/$($hostTicket.code)/join" -ContentType 'application/json' -Body (@{
            name='Trivia check B';supportsBoard=$true;supportsSkylineTrial=$true;supportsFlexibleBoardLobby=$true
        }|ConvertTo-Json -Compress) -TimeoutSec 15
        $a=Open-CheckSocket $hostTicket
        $b=Open-CheckSocket $peer
        if(!(Get-CheckProperty $hostTicket 'flexibleBoardLobby')){throw 'The live relay does not support flexible board game lobbies.'}
        do{$frame=Read-CheckFrame $a;$session=Get-CheckProperty $frame 'session';$waiting=Get-CheckProperty $session 'boardLobby'}until($waiting -and $waiting.connected -eq 2)
        if(!$waiting.recruiting -or !$session.waitingForPlayers -or $waiting.capacity -ne 6){throw 'The board game lobby started before the host requested it.'}
        $body=@{kind='board-start';seq=$session.rack}|ConvertTo-Json -Compress
        $bytes=[Text.Encoding]::UTF8.GetBytes($body)
        $a.SendAsync([ArraySegment[byte]]::new($bytes),[Net.WebSockets.WebSocketMessageType]::Text,$true,$cts.Token).GetAwaiter().GetResult()|Out-Null
        do{$frame=Read-CheckFrame $a;$session=Get-CheckProperty $frame 'session';$trial=Get-CheckProperty (Get-CheckProperty $frame 'board') 'brightTrial'}until($session -and !$session.waitingForPlayers -and $trial)
        if($frame.board.seatCount -ne 2 -or $session.boardLobby.recruiting){throw 'The relay did not start with the connected two-player roster.'}
        Start-Sleep -Milliseconds 120
        $count=Get-CheckProperty $trial 'librarySize'
        if($count -lt 3249){throw "The live relay has not loaded the expanded Bright Trial library. Close existing tables and use -ResumeAfterRelay."}
        function Send-TrialMove($socket,$seq,$kind,$value=0){
            $body=@{kind='board-act';seq=$seq;board=@{kind=$kind;value=$value}}|ConvertTo-Json -Compress -Depth 4
            $bytes=[Text.Encoding]::UTF8.GetBytes($body)
            $socket.SendAsync([ArraySegment[byte]]::new($bytes),[Net.WebSockets.WebSocketMessageType]::Text,$true,$cts.Token).GetAwaiter().GetResult()|Out-Null
        }
        Send-TrialMove $a $frame.seq 'trial-roll'
        do{$frame=Read-CheckFrame $a;$trial=Get-CheckProperty (Get-CheckProperty $frame 'board') 'brightTrial'}until($trial -and $trial.phase -eq 'move')
        Start-Sleep -Milliseconds 120
        Send-TrialMove $a $frame.seq 'trial-move' $trial.destinations[0]
        do{$frame=Read-CheckFrame $a;$trial=Get-CheckProperty (Get-CheckProperty $frame 'board') 'brightTrial'}until($trial -and $trial.phase -in @('answer','category'))
        if($trial.phase -eq 'category'){
            Start-Sleep -Milliseconds 120
            Send-TrialMove $a $frame.seq 'trial-category' 0
            do{$frame=Read-CheckFrame $a;$trial=Get-CheckProperty (Get-CheckProperty $frame 'board') 'brightTrial'}until($trial -and $trial.phase -eq 'answer')
        }
        $answerMs=Get-CheckProperty $trial 'answerMs'
        if(!$answerMs -or $answerMs -lt 16000 -or $answerMs -gt 20000){throw 'The live relay has not loaded the 20-second Bright Trial answer timer.'}
        do{$other=Read-CheckFrame $b;$otherTrial=Get-CheckProperty (Get-CheckProperty $other 'board') 'brightTrial'}until($otherTrial -and $otherTrial.phase -eq 'answer')
        if($otherTrial.question.text -ne $trial.question.text -or !(Get-CheckProperty $otherTrial 'answerMs')){throw 'The other player did not receive the same timed question.'}
        do{$frame=Read-CheckFrame $a;$trial=Get-CheckProperty (Get-CheckProperty $frame 'board') 'brightTrial';$last=Get-CheckProperty $trial 'lastAnswer'}until($last -and (Get-CheckProperty $last 'timedOut') -eq $true)
        if($frame.board.turn -ne 1 -or $last.correct -or $last.sealAwarded){throw 'Bright Trial answer expiration did not advance the turn.'}
        Write-Host "Verified live: flexible start with two of six seats; The Bright Trial library contains $count questions, both players see the 20-second timer, and timeout advances the turn." -ForegroundColor Green
        return
    }
    if($Dominion){
        $hostTicket=Invoke-RestMethod -Method Post -Uri "$Relay/lobby" -ContentType 'application/json' -Body (@{
            name='Dominion check A';title='Temporary Crystal Dominion verification';supportsBoard=$true;supportsDominion=$true;
            options=@{boardGame=14;boardSeats=4}
        }|ConvertTo-Json -Compress -Depth 4) -TimeoutSec 40
        $a=Open-CheckSocket $hostTicket
        foreach($number in 2..4){
            $peer=Invoke-RestMethod -Method Post -Uri "$Relay/lobby/$($hostTicket.code)/join" -ContentType 'application/json' -Body (@{
                name="Dominion check $number";supportsBoard=$true;supportsDominion=$true
            }|ConvertTo-Json -Compress) -TimeoutSec 15
            $null=Open-CheckSocket $peer
        }
        $watcher=Invoke-RestMethod -Method Post -Uri "$Relay/lobby/$($hostTicket.code)/join" -ContentType 'application/json' -Body (@{
            name='Dominion spectator';spectate=$true;supportsBoard=$true;supportsDominion=$true
        }|ConvertTo-Json -Compress) -TimeoutSec 15
        $watch=Open-CheckSocket $watcher
        do{$frame=Read-CheckFrame $a;$session=Get-CheckProperty $frame 'session';$board=Get-CheckProperty $frame 'board';$game=Get-CheckProperty $board 'dominion'}until($session -and !$session.waitingForPlayers -and $game -and @($frame.guests|Where-Object {$_.seat -lt 0 -and $_.connected}).Count -gt 0)
        if($game.pieces.Count -ne 49 -or $game.walls.Count -ne 84 -or $game.breaks.Count -ne 4){throw 'Crystal Dominion returned an unexpected game state.'}
        $body=@{kind='board-act';seq=$frame.seq;board=@{kind='dominion-place';value=0}}|ConvertTo-Json -Compress -Depth 4
        $bytes=[Text.Encoding]::UTF8.GetBytes($body)
        $a.SendAsync([ArraySegment[byte]]::new($bytes),[Net.WebSockets.WebSocketMessageType]::Text,$true,$cts.Token).GetAwaiter().GetResult()|Out-Null
        do{$frame=Read-CheckFrame $watch;$game=Get-CheckProperty (Get-CheckProperty $frame 'board') 'dominion'}until($game -and $game.pieces[0] -eq 0)
        Write-Host 'Verified live: Crystal Dominion accepts four players and shares the board with spectators.' -ForegroundColor Green
        return
    }
    if($Quips){
        $hostTicket=Invoke-RestMethod -Method Post -Uri "$Relay/lobby" -ContentType 'application/json' -Body (@{
            name='Quip check A';title='Temporary Cards Against Eorzea verification';supportsBoard=$true;supportsQuips=$true;
            options=@{boardGame=13;boardSeats=10;quipPacks=15;quipTarget=3;quipTimer=0}
        }|ConvertTo-Json -Compress -Depth 4) -TimeoutSec 40
        $a=Open-CheckSocket $hostTicket
        foreach($number in 2..10){
            $name="Quip check $number"
            $peer=Invoke-RestMethod -Method Post -Uri "$Relay/lobby/$($hostTicket.code)/join" -ContentType 'application/json' -Body (@{
                name=$name;supportsBoard=$true;supportsQuips=$true
            }|ConvertTo-Json -Compress) -TimeoutSec 15
            $null=Open-CheckSocket $peer
        }
        do{$frame=Read-CheckFrame $a;$session=Get-CheckProperty $frame 'session';$board=Get-CheckProperty $frame 'board';$party=Get-CheckProperty $board 'quips'}until($session -and !$session.waitingForPlayers -and $party)
        if($party.hand.Count -ne 10 -or $party.submitted.Count -ne 10 -or $party.target -ne 3){throw 'Cards Against Eorzea relay returned an unexpected game state.'}
        if((Get-CheckProperty (Get-CheckProperty $frame 'options') 'gameLabel') -ne 'Cards Against Eorzea'){throw 'The relay still reports the previous game name. Close existing tables and use -ResumeAfterRelay.'}
        Write-Host 'Verified live: Cards Against Eorzea accepts ten players and deals private hands.' -ForegroundColor Green
        return
    }
    if($PokerTimer){
        $hostTicket=Invoke-RestMethod -Method Post -Uri "$Relay/lobby" -ContentType 'application/json' -Body (@{
            name='Poker timer check A';title='Temporary poker timer verification';supportsPoker=$true;supportsCards29=$true;
            options=@{poker=2;variant=3}
        }|ConvertTo-Json -Compress -Depth 4) -TimeoutSec 40
        $peer=Invoke-RestMethod -Method Post -Uri "$Relay/lobby/$($hostTicket.code)/join" -ContentType 'application/json' -Body (@{
            name='Poker timer check B';supportsPoker=$true;supportsCards29=$true
        }|ConvertTo-Json -Compress) -TimeoutSec 15
        $a=Open-CheckSocket $hostTicket
        $b=Open-CheckSocket $peer
        do{$frame=Read-CheckFrame $a;$poker=Get-CheckProperty $frame "poker"}until($poker -and $poker.hand -gt 0 -and $poker.actor -ge 0)
        if($poker.variant -ne 3 -or $poker.hole.Count -ne 3){throw 'Expected Seven Card Stud opening deal.'}
        foreach($seat in $poker.seats){
            if($seat -and ($seat.revealed.Count -ne 3 -or $seat.revealed[0] -ne -1 -or $seat.revealed[1] -ne -1 -or $seat.revealed[2] -lt 0)){throw 'Stud visibility check failed.'}
        }
        $first=Get-CheckProperty $poker "actionMs"
        do{$frame=Read-CheckFrame $b;$poker=Get-CheckProperty $frame "poker"}until($poker -and $poker.hand -gt 0 -and $poker.actor -ge 0)
        $second=Get-CheckProperty $poker "actionMs"
        if($first -le 40000 -or $first -gt 45000 -or $second -le 40000 -or $second -gt 45000){
            throw "The live poker timer returned $first / $second ms instead of 45 seconds. Close open tables and unfinished tournaments before retrying."
        }
        Write-Host 'Verified live: both poker players receive the 45-second play timer.' -ForegroundColor Green
        return
    }
    $hostTicket=Invoke-RestMethod -Method Post -Uri "$Relay/lobby" -ContentType 'application/json' -Body (@{
        name='Dice share check A';title='Temporary dice share verification';supportsBoard=$true;supportsClassicGames=$true;supportsWyrmAdventure=$true;
        options=@{boardGame=12;boardSeats=2;guildRounds=12}
    }|ConvertTo-Json -Compress -Depth 4) -TimeoutSec 40
    $peer=Invoke-RestMethod -Method Post -Uri "$Relay/lobby/$($hostTicket.code)/join" -ContentType 'application/json' -Body (@{
        name='Dice share check B';supportsBoard=$true;supportsClassicGames=$true;supportsWyrmAdventure=$true
    }|ConvertTo-Json -Compress) -TimeoutSec 15
    $a=Open-CheckSocket $hostTicket
    $b=Open-CheckSocket $peer
    do{$frame=Read-CheckFrame $a;$session=Get-CheckProperty $frame "session"}until($session -and $session.waitingForPlayers -eq $false)
    $body=@{kind='board-act';seq=$frame.seq;board=@{kind='wyrm-roll';diceStyle=@{skin=19;pips='constellation';texture='elemental'}}}|ConvertTo-Json -Compress -Depth 5
    $bytes=[Text.Encoding]::UTF8.GetBytes($body)
    $a.SendAsync([ArraySegment[byte]]::new($bytes),[Net.WebSockets.WebSocketMessageType]::Text,$true,$cts.Token).GetAwaiter().GetResult()|Out-Null
    do{$frame=Read-CheckFrame $b;$board=Get-CheckProperty $frame "board";$wyrms=Get-CheckProperty $board "wyrms"}until($wyrms -and $wyrms.rollNumber -gt 0)
    $opponent=Get-CheckProperty $board "diceRoll"
    do{$frame=Read-CheckFrame $a;$board=Get-CheckProperty $frame "board";$wyrms=Get-CheckProperty $board "wyrms"}until($wyrms -and $wyrms.rollNumber -gt 0)
    $roller=Get-CheckProperty $board "diceRoll"
    if(!$opponent -or !$roller -or $opponent.style.skin -ne 19 -or $opponent.style.pips -ne 'constellation' -or
       $opponent.style.texture -ne 'elemental' -or $opponent.seed -ne $roller.seed -or $opponent.seat -ne 0){
        throw 'The running relay did not share the dice appearance. If the new image has been deployed, close the remaining tables and finish or cancel unfinished tournaments, then rerun this check.'
    }
    Write-Host 'Verified live: both players received the same roller appearance and animation seed.' -ForegroundColor Green
}finally{
    foreach($socket in $sockets){$socket.Dispose()}
    if($hostTicket){
        try{
            Invoke-RestMethod -Method Post -Uri "$Relay/lobby/$($hostTicket.code)/end" -Headers @{Authorization=('Bearer '+$hostTicket.token)} -TimeoutSec 15|Out-Null
            Write-Host 'Temporary verification table closed.'
        }catch{Write-Warning 'Temporary verification table could not be closed and will expire when idle.'}
    }
    $cts.Dispose()
}
