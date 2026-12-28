using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;
namespace Poolshark;

internal sealed partial class TableWindow
{
    private TrickRules heartsSettings,spadesSettings,euchreSettings;
    private TrickRules SelectedTrickRules=>selectedBoardGame switch{
        BoardGameKind.Euchre=>euchreSettings,BoardGameKind.Hearts=>heartsSettings,BoardGameKind.Spades=>spadesSettings,_=>0};
    private readonly HashSet<int> passSelection=[];
    private string trickScene="";
    private long trickSince;
    private void TrickSetup()
    {
        boardSeats=boardCapacity=4;
        bool spades=selectedBoardGame==BoardGameKind.Spades;
        ImGui.TextWrapped(spades||selectedBoardGame==BoardGameKind.Euchre?"Four seats · 1 & 3 vs 2 & 4":"Four seats · Individual scoring");
        var rules=SelectedTrickRules;
        void Toggle(string label,TrickRules flag){
            bool value=rules.HasFlag(flag);
            if(ImGui.Checkbox(label,ref value))rules^=flag;
        }
        if(selectedBoardGame==BoardGameKind.Euchre){
            Toggle("Short match (5 instead of 10)",TrickRules.Short);
            Toggle("Stick the dealer (must call after seven passes)",TrickRules.StickDealer);
            euchreSettings=rules;
            return;
        }
        Toggle(spades?"Short match (250)":"Short match (50)",TrickRules.Short);
        if(spades){
            Toggle("Disable nil bids",TrickRules.NoNil);
            Toggle("Disable bag penalties",TrickRules.NoBags);
            spadesSettings=rules;
        }else{
            Toggle("Jack of diamonds (-10)",TrickRules.JackBonus);
            Toggle("Shoot the moon subtracts 26",TrickRules.SubtractMoon);
            heartsSettings=rules;
        }
    }
    private void TrickTable(BoardGameView state,int viewer,bool act,float u,Func<int,string> name,Action<BoardMove> send)
    {
        var v=state.CardTable!;
        var t=v.Trick!;
        bool spades=state.Kind==BoardGameKind.Spades;
        string scene=$"{boardDraftKey}/{v.Round}/{state.ActionRevision}/{v.Hand.Length}";
        if(scene!=trickScene){trickScene=scene;trickSince=Environment.TickCount64;passSelection.Clear();}
        float age=Environment.TickCount64-trickSince;
        float width=Math.Max(1,ImGui.GetContentRegionAvail().X);
        DisplayHeading($"HAND {v.Round}   /   {t.Phase.ToString().ToUpperInvariant()}   ·   {t.Goal} points");
        if(t.Euchre is {} e){
            string[] suits=["Clubs","Diamonds","Hearts","Spades"];
            for(int team=0;team<2;team++){
                ImGui.TextColored(team==0?new Vector4(.42f,.92f,1,1):new Vector4(1,.78f,.42f,1),
                    $"Team {team+1}    {state.Totals[team]} pts    ·    {t.Taken[team]+t.Taken[team+2]} tricks");
                ImGui.TextWrapped($"{name(team)}   +   {name(team+2)}");
            }
            ImGui.TextWrapped($"Dealer  {name(e.Dealer)}"+(t.Rules.HasFlag(TrickRules.StickDealer)?"   ·   Stick the dealer":""));
            if(e.Trump>=0){
                AccentText($"TRUMP   /   {suits[e.Trump].ToUpperInvariant()}");
                ImGui.TextWrapped($"{name(e.Maker)} called"+(e.Alone?$" alone   ·   {name(e.SittingOut)} sits out":" with partner"));
                ImGui.TextWrapped($"Right bower   J of {suits[e.Trump]}    ·    Left bower   J of {suits[3-e.Trump]}");
                if(t.Phase==TrickPhase.Discard&&act)AccentText("Select one card below to discard privately.");
            }else{
                bool order=t.Phase==TrickPhase.Order;
                if(order)CardStrip([e.UpCard],u);
                ImGui.TextWrapped(order?$"Order up {suits[e.UpCard/13]} or pass.":$"{suits[e.UpCard/13]} turned down. Choose a different suit.");
                if(act){
                    if(order){
                        if(CyanButton("Order up"))send(new("order"));
                        ImGui.SameLine();
                        if(ImGui.Button("Order alone"))send(new("order",Alone:true));
                    }else for(int s=0;s<4;s++){
                        if(s==e.UpCard/13)continue;
                        if(CyanButton(suits[s],new(110*u,32*u)))send(new("name",s));
                        ImGui.SameLine();
                        if(ImGui.Button($"Alone##alone{s}",new(90*u,32*u)))send(new("name",s,Alone:true));
                    }
                    if(order||viewer!=e.Dealer||!t.Rules.HasFlag(TrickRules.StickDealer)){
                        if(ImGui.Button("Pass",new(110*u,32*u)))send(new("pass"));
                    }else ImGui.TextWrapped("Dealer must choose trump.");
                }
            }
        }else if(spades){
            for(int team=0;team<2;team++){
                string Side(int i)=>$"{name(i)} [{(t.Bids[i]<0?"-":t.Bids[i]==0?"Nil":t.Bids[i].ToString())} / {t.Taken[i]}]";
                ImGui.TextColored(team==0?new Vector4(.42f,.92f,1,1):new Vector4(1,.78f,.42f,1),
                    $"Team {team+1}   {state.Totals[team]} pts   ·   {t.Bags[team]} bags");
                ImGui.TextWrapped($"{Side(team)}   +   {Side(team+2)}    (bid / won)");
            }
            ImGui.TextWrapped((t.Rules.HasFlag(TrickRules.NoNil)?"Nil off":"Nil ±100 · failed nil tricks do not count toward contract")+
                (t.Rules.HasFlag(TrickRules.NoBags)?" · Bags off":" · 10 bags cost 100"));
        }else{
            ImGui.TextWrapped(string.Join("    /    ",Enumerable.Range(0,4).Select(i=>$"{name(i)}   +{t.Points[i]}")));
            ImGui.TextWrapped((t.Rules.HasFlag(TrickRules.SubtractMoon)?"Moon -26":"Moon +26 to others")+
                (t.Rules.HasFlag(TrickRules.JackBonus)?" · Jack of diamonds -10":""));
        }
        if(t.Phase==TrickPhase.Play||v.Settled){
            bool previous=v.Center.Length==0&&t.LastCards.Length>0;
            int[] pile=previous?t.LastCards:v.Center, owners=previous?t.LastOwners:v.Owners;
            AccentText(previous?$"LAST TRICK   /   {name(t.Winner)} wins":t.Euchre!=null?$"TRICK {t.Taken.Sum()+1} / 5":$"TRICK {t.Taken.Sum()+1}   /   {(spades?"Spades":"Hearts")} {(t.Broken?"broken":"unbroken")}");
            var dl=ImGui.GetWindowDrawList();var p=ImGui.GetCursorScreenPos();
            float w=Math.Min(102*u,width/5),step=w*1.17f;
            var area=new Vector2(width,w*1.64f);
            dl.AddRectFilled(p,p+area,0xff364422,12*u);
            dl.AddRect(p,p+area,0xff809a74,12*u);
            int places=t.Euchre?.Alone==true?3:4;
            for(int j=0;j<places;j++){
                var pos=p+new Vector2(width/2-places*.5f*step+j*step+.085f*w,w*.12f);
                if(j>=pile.Length){PokerDrawCard(dl,pos,w,-2);continue;}
                if(j==pile.Length-1){
                    float k=Math.Clamp(1-age/300,0,1);
                    double a=(owners[j]-Math.Max(0,viewer))*Math.PI/2;
                    pos+=new Vector2((float)Math.Sin(a),(float)Math.Cos(a))*w*.8f*k*k;
                }
                PokerDrawCard(dl,pos,w,pile[j]);
                if(previous&&owners[j]==t.Winner)dl.AddRect(pos,pos+new Vector2(w,w*1.39f),Gold,5*u,0,3*u);
            }
            ImGui.Dummy(area);
            ImGui.TextWrapped(string.Join("   •   ",owners.Select((s,j)=>$"{j+1}. {name(s)}")));
            if(!previous&&t.Winner>=0&&ImGui.CollapsingHeader($"Previous trick won by {name(t.Winner)}##lastTrick")){
                CardStrip(t.LastCards,u);
                ImGui.TextWrapped(string.Join("   /   ",t.LastOwners.Select(i=>name(i))));
            }
        }
        if(v.Settled){
            ImGui.TextWrapped(string.Join("   /   ",Enumerable.Range(0,spades||t.Euchre!=null?2:4).Select(i=>$"{(spades||t.Euchre!=null?$"Team {i+1}":name(i))} {t.Delta[i]:+0;-0;0}")));
            if(act&&CyanButton("Deal next hand"))send(new("next"));
            return;
        }
        if(v.Hand.Length==0||state.Finished)return;
        if(t.Phase==TrickPhase.Pass){
            ImGui.TextWrapped($"Pass three {(t.Direction==1?"left":t.Direction==3?"right":"across")} to {name((viewer+t.Direction)%4)}.");
            ImGui.BeginDisabled(!act||passSelection.Count!=3);
            if(CyanButton($"Pass cards   {passSelection.Count}/3"))send(new("pass-three",Choices:[..passSelection]));
            ImGui.EndDisabled();
        }else if(t.Phase==TrickPhase.Bid&&act){
            for(int n=t.Rules.HasFlag(TrickRules.NoNil)?1:0;n<=13;n++){
                if(CyanButton(n==0?"Nil":n.ToString(),new(43*u,34*u)))send(new("bid",n));
                if(n<13&&ImGui.GetItemRectMax().X+55*u<ImGui.GetWindowPos().X+ImGui.GetWindowSize().X)ImGui.SameLine();
            }
        }
        AccentText(act&&t.Phase==TrickPhase.Play?"YOUR HAND   /   Choose a highlighted card":"YOUR HAND");
        int cols=Math.Clamp((int)(width/(63*u)),1,13);
        float slot=Math.Min(110*u,width/cols);
        var start=ImGui.GetCursorScreenPos();var draw=ImGui.GetWindowDrawList();
        ImGui.InvisibleButton("##trickHand",new Vector2(width,slot*1.42f*((v.Hand.Length+cols-1)/cols)+14*u));
        var mouse=ImGui.GetIO().MousePos;
        for(int j=0;j<v.Hand.Length;j++){
            int c=v.Hand[j];
            bool enabled=act&&(t.Phase is TrickPhase.Pass or TrickPhase.Discard||t.Legal.Contains(c));
            var at=start+new Vector2((j%cols+.04f)*slot,j/cols*slot*1.42f+12*u);
            var size=new Vector2(.92f*slot,1.279f*slot);
            bool hover=enabled&&ImGui.IsItemHovered()&&mouse.X>=at.X&&mouse.X<at.X+size.X&&mouse.Y>=at.Y-10*u&&mouse.Y<at.Y+size.Y;
            if(passSelection.Contains(c)||hover)at.Y-=10*u;
            if((v.Hand.Length==13||t.Phase==TrickPhase.Order)&&t.Taken.Sum()==0&&v.Center.Length==0&&age<410)
                at.Y+=Math.Clamp(1-(age-14*j)/220,0,1)*10*u;
            PokerDrawCard(draw,at,size.X,c);
            if(enabled)draw.AddRect(at,at+size,passSelection.Contains(c)||hover?Gold:CircuitCyan,5*u,0,3*u);
            else if(act&&t.Phase==TrickPhase.Play)draw.AddRectFilled(at,at+size,0x870f1017,5*u);
            if(hover&&ImGui.IsItemClicked()){
                if(t.Phase==TrickPhase.Pass){if(!passSelection.Remove(c)&&passSelection.Count<3)passSelection.Add(c);}
                else send(new(t.Phase==TrickPhase.Discard?"discard":"play",c));
                continue;
            }
        }
    }
}
