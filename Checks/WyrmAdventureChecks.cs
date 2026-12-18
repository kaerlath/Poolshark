using System.Reflection;
using Poolshark.Core;

static class WyrmAdventureChecks
{
    private static void Require(bool condition,string text){if(!condition)throw new Exception(text);}
    private static T Field<T>(BoardGame game,string name)=>(T)typeof(BoardGame).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(game)!;
    private static void NextCard(BoardGame game,WyrmAdventureEffect effect)
    {
        var deck=Field<List<WyrmAdventureCard>>(game,"wyrmDeck");
        var card=deck.First(c=>c.Effect==effect);deck.Remove(card);deck.Add(card);
    }
    public static void Run()
    {
        Require(BoardGame.WyrmAdventureCards.Count==30,"Thirty adventure cards");
        var game=new BoardGame(BoardGameKind.Wyrms,3);
        var positions=Field<int[]>(game,"wyrmPositions");
        NextCard(game,WyrmAdventureEffect.Bravery);
        Require(game.RollWyrms(0,3),"Roll draws adventure");
        var a=game.View(-1).Wyrms!.Adventure!;
        Require(a.Bravery[0]&&a.Remaining==29&&a.Discarded==1&&!a.Pending,"Potion applies immediately and is discarded");
        positions[1]=12;positions[2]=10;
        Require(game.RollWyrms(1,1)&&game.RollWyrms(2,1),"Non-triggering rolls");
        positions[0]=17;
        Require(game.RollWyrms(0,1),"Protected wyrm roll");
        Require(positions[0]==18&&!game.View(-1).Wyrms!.Adventure!.Bravery[0]&&game.View(-1).Wyrms!.BraverySpent,"Gold protection prevents one slide and expires");
        Require(game.RollWyrms(1,1)&&game.RollWyrms(2,1),"Advance back to protected player");
        positions[0]=17;Require(game.RollWyrms(0,1)&&positions[0]==6,"Next wyrm slides after protection consumed");
        var chooser=new BoardGame(BoardGameKind.Wyrms,3);
        var loc=Field<int[]>(chooser,"wyrmPositions");loc[0]=10;loc[1]=45;loc[2]=60;
        NextCard(chooser,WyrmAdventureEffect.OpponentRetreat);
        Require(chooser.RollWyrms(0,3),"Target card drawn");
        var pending=chooser.View(-1).Wyrms!.Adventure!;
        Require(pending.Pending&&chooser.Turn==0&&pending.Remaining==29&&pending.Discarded==0,"Target choice locks turn");
        Require(!chooser.Apply(0,new("wyrm-roll"),out _)&&!chooser.Apply(1,new("wyrm-target",2),out _)&&!chooser.Apply(0,new("wyrm-target",0),out _),"Cannot skip or misuse target choice");
        Require(chooser.Apply(0,new("wyrm-target",2),out _),"Mandatory target resolves");
        var resolved=chooser.View(-1).Wyrms!.Adventure!;
        Require(!resolved.Pending&&resolved.Target==2&&resolved.Discarded==1&&resolved.Movements.Single().Seat==2&&chooser.Turn==1,"Opponent motion replicated with discard");
        var swap=new BoardGame(BoardGameKind.Wyrms,3);var sp=Field<int[]>(swap,"wyrmPositions");sp[0]=10;sp[1]=45;sp[2]=65;
        NextCard(swap,WyrmAdventureEffect.Swap);Require(swap.RollWyrms(0,3)&&swap.Apply(0,new("wyrm-target",2),out _),"Swap resolves");
        Require(sp[0]==65&&sp[2]==13&&swap.View(-1).Wyrms!.Adventure!.Movements.Length==2,"Swap publishes both movements");
        var exhausted=new BoardGame(BoardGameKind.Wyrms,2);
        var reset=Field<int[]>(exhausted,"wyrmPositions");
        for(int i=0;i<31;i++)
        {
            Array.Fill(reset,1);
            Require(exhausted.RollWyrms(exhausted.Turn,3),"Card draw throughout a complete deck");
            if(exhausted.View(-1).Wyrms!.Adventure!.Pending)Require(exhausted.Apply(exhausted.Turn,new("wyrm-target",1-exhausted.Turn),out _),"Target resolves on each draw");
            var v=exhausted.View(-1).Wyrms!.Adventure!;
            Require(v.Remaining+v.Discarded==30,"Every resolved card conserved in deck/discard");
        }
        Require(exhausted.View(-1).Wyrms!.Adventure!.Remaining==29,"Discard pile automatically reshuffled");
        var guild=new BoardGame(BoardGameKind.Guild,2,12,new Random(42));
        Require(guild.Apply(0,new("guild-token",11),out _)&&guild.View(-1).Guild!.Tokens![0]==11,"Guild figurine visible to spectators");
        Require(guild.Apply(0,new("roll"),out _)&&!guild.Apply(0,new("guild-token",2),out _),"Guild figurine locks on first roll");
        var room=new Room(["a","b"],"view",CancellationToken.None,"Wyrms",new(BoardGame:BoardGameKind.Wyrms));
        var guest=room.Claim("Adventurer",false,CueStyle.Maple,owner:true)!;
        Require(room.Join(0,guest.GuestId,boardAware:true,classicAware:true) is null,"Old clients cannot enter Adventure rooms");
        Require(room.Join(0,guest.GuestId,boardAware:true,classicAware:true,wyrmAdventureAware:true) is not null,"Updated clients can enter Adventure rooms");
        Console.WriteLine("PASS Wyrms immediate cards, protection, targeting, swap, 30-card reshuffle and Guild figurines");
    }
}
