using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;
namespace Poolshark;

internal sealed partial class TableWindow
{
    private static readonly BoardLauncherGame[] CardTitles=[
        new(BoardGameKind.Hearts,"Hearts","","Keep your score low or capture all 26 penalty points to shoot the moon.","4 players · Lowest score wins",
            ["Pass three cards left, right, across, then hold on the fourth deal.","Lead the two of clubs. Follow suit and avoid points on the first trick when possible.","Hearts cost one each and the queen of spades costs 13. Break hearts before leading them unless forced."]),
        new(BoardGameKind.Spades,"Spades","","Bid tricks with the player opposite you. Spades are always trump.","4 players · Two teams of two",
            ["Seats 1 and 3 play against 2 and 4. Bid individually, then meet the combined contract.","Follow suit. Lead spades only after they break or when forced.","Make your bid for ten per trick plus one per extra. Miss and lose ten per bid trick. Nil means taking no tricks."]),
        new(BoardGameKind.Euchre,"Euchre","","Call trump and win at least three of five tricks with your partner, or go alone for a bigger reward.","4 players · Partners opposite",
            ["Order up the exposed suit and the dealer takes the card and discards one. If all pass, choose a different suit.","Follow suit. The trump jack ranks highest, followed by the same-color jack, which also belongs to trump.","Win 3 or 4 for one point. Sweep for two, or four alone. Defenders earn two if they stop the call."]),
        new(BoardGameKind.Blackjack,"Blackjack","","Beat the dealer across ten hands. Standard stake 10 play chips.","1–7 players · Dealer stands on 17",
            ["Hit or stand to get close to 21 without going over.","Double on two cards or split a matching pair once.","A natural pays 3 to 2. Highest net winnings take the table."]),
        new(BoardGameKind.GoFish,"Go Fish","","Collect matching sets of four ranks.","2–6 players · Private hands",
            ["Ask another player for a rank you hold.","Take every match or draw. A match earns another request.","The most completed books wins."]),
        new(BoardGameKind.War,"War","","Turn over the top cards together. High card takes the pile.","2–4 players · Up to 200 battles",
            ["Aces are high. Tied leaders put up to three cards down and flip again.","Win all the cards or hold the most after 200 battles.","With three players one card is set aside."])];
    private BoardLauncherGame[] FeaturedGames=>feature==5?CardTitles:BoardTitles;
    private BoardLauncherGame[] BoardLauncherGames=>BoardGame.IsCardGame(selectedBoardGame)?CardTitles:BoardTitles;
    private int askSeat=-1;
    private static void CardStrip(int[] cards,float unit)
    {
        if(cards.Length==0)return;
        float width=ImGui.GetContentRegionAvail().X;
        int cols=Math.Max(1,(int)(width/(67*unit)));
        float step=Math.Min(99*unit,width/Math.Min(cols,cards.Length));
        var p=ImGui.GetCursorScreenPos();var dl=ImGui.GetWindowDrawList();
        var size=new Vector2(width,step*1.44f*((cards.Length+cols-1)/cols)+14*unit);
        dl.AddRectFilled(p,p+size,0xff374423,10*unit);
        dl.AddRect(p,p+size,0xff638675,10*unit);
        for(int i=0;i<cards.Length;i++)
            PokerDrawCard(dl,p+new Vector2((i%cols+.05f)*step,7*unit+i/cols*step*1.44f),step*.90f,cards[i]);
        ImGui.Dummy(size);
    }
    private void DrawCards(BoardGameView state,int viewer,bool act,float unit,Func<int,string> player,Action<BoardMove> send)
    {
        var v=state.CardTable!;
        bool show=ImGui.BeginChild("##playingCards",Vector2.Zero,false);
        try{
            if(!show)return;
            if(v.Trick!=null){TrickTable(state,viewer,act,unit,player,send);return;}
            if(state.Kind==BoardGameKind.War){
                DisplayHeading($"Battle {v.Round} / 200");
                if(act&&CyanButton("Flip cards",new(184*unit,42*unit)))send(new("flip"));
                foreach(int i in v.Owners.Distinct()){
                    ImGui.TextUnformatted(player(i));
                    CardStrip(v.Center.Where((_,j)=>v.Owners[j]==i).ToArray(),unit);
                }
                return;
            }
            if(state.Kind==BoardGameKind.Blackjack){
                DisplayHeading($"Dealer   /   Hand {v.Round} of 10");
                CardStrip(v.Center,unit);
                if(v.Hand.Length>0){
                    DisplayHeading($"Your hand   ·   {BoardGame.Total21(v.Hand)}");
                    CardStrip(v.Hand,unit);
                }
                if(v.FirstHand!=null){ImGui.TextUnformatted("Other split hand");CardStrip(v.FirstHand,unit);}
                if(!act)return;
                if(v.Settled){if(CyanButton("Next hand"))send(new("next"));return;}
                if(CyanButton("Stand"))send(new("stand"));
                if(BoardGame.Total21(v.Hand)<21){
                    ImGui.SameLine();if(ImGui.Button("Hit"))send(new("hit"));
                    if(v.Hand.Length==2){ImGui.SameLine();if(ImGui.Button("Double"))send(new("double"));}
                }
                if(v.Hand.Length==2&&v.FirstHand==null&&v.Hand[0]%13==v.Hand[1]%13){
                    ImGui.SameLine();if(ImGui.Button("Split"))send(new("split"));
                }
                return;
            }
            DisplayHeading($"Go Fish   /   {v.Remaining} in the pond");
            CardStrip(v.Hand.OrderBy(c=>c%13).ToArray(),unit);
            var targets=Enumerable.Range(0,state.SeatCount).Where(i=>i!=viewer&&!state.Conceded[i]&&v.Counts[i]>0).ToArray();
            if(!act||targets.Length==0)return;
            if(!targets.Contains(askSeat))askSeat=targets[0];
            ImGui.TextUnformatted("Choose a player");
            foreach(int i in targets)if(NavTab($"{player(i)} · {v.Counts[i]} cards##fish{i}",askSeat==i,unit))askSeat=i;
            ImGui.TextUnformatted("Choose a rank to request");
            foreach(int rank in v.Hand.Select(c=>c%13).Distinct().Order()){
                if(CyanButton(BoardGame.RankLabel(rank),new(42*unit,38*unit)))send(new("ask",rank,Color:askSeat));
                if(ImGui.GetContentRegionAvail().X>0&&ImGui.GetItemRectMax().X+60*unit<ImGui.GetWindowPos().X+ImGui.GetWindowSize().X)ImGui.SameLine();
            }
            ImGui.NewLine();
        }finally{ImGui.EndChild();}
    }
    private static PokerGame PickPoker(PokerGame selected)
    {
        ImGui.SetNextItemWidth(185*ImGui.GetFontSize()/16);
        if(ImGui.BeginCombo("Poker format",selected.Title())){
            foreach(var variant in Enum.GetValues<PokerGame>())
                if(ImGui.Selectable(variant.Title(),variant==selected))selected=variant;
            ImGui.EndCombo();
        }
        return selected;
    }
}
