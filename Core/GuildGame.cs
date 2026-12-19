using System.Security.Cryptography;

namespace Poolshark.Core;

public sealed record GuildSpace(int X,int Y,string Name,int Price,string District);
public sealed record GuildDeed(int Owner,int Level,bool Pledged,int Rent);
public sealed record GuildTrade(int Buyer,int Seller,int Target,int Gold,int[] Deeds,long Id=0);
public sealed record GuildView(string Phase,int[] Gold,int[] Position,GuildDeed[] Deeds,int[] Dice,int[][] Routes,
    int[] Detained,int[] EscapeCards,int Round,int RoundLimit,int Actor,int AuctionHigh,int AuctionLeader,
    int Debt,string? Encounter,GuildTrade? Trade,string[] Contracts,string[] Feed,long MoveNumber,int[] LastRoute,int Mover,int Doubles,int MoveOrigin,
    int[]? Tokens=null,bool[]? TokenLocked=null);

public sealed partial class BoardGame
{
    public const string GuildTitle="Guild & Gild";
    public static IReadOnlyList<GuildSpace> GuildSpaces {get;}=Array.AsReadOnly(CreateGuildSpaces());
    private const int GuildGate=0,FaeRing=22;
    private static readonly int[] rentRates=[1,3,6,10,15,21];
    private static GuildSpace[] CreateGuildSpaces()
    {
        string[] outer=["Guild Gate","Harbor Office","Pearl Wharf","North Passage","Guild Favor","Netmaker Row","Ember Forge","Bellows Yard","Tide Tax","Copper Quay","Lighthouse","Caravan Rest","Masons Walk","Anvil Row","Ledger Hall","Old Barracks","Road Encounter","Mapmaker Lane","Lantern Inn","Wayfarer Post","Toll House","Starlit Stables","Fae Ring","Moonwell Garden","Spice Arbor","Glasshouse","Guild Favor","Amber Steps","Silk Exchange","Pavilion","Moonbridge","Crown Arcade","Market Levy","Watchtower","Baker Row","Briar Terrace","Road Encounter","Potters Lane","North Orchard","River Mill","Lease Office","Saltglass Pier","Fishmarket","Sponsor Hall"];
        string[] inner=["Guild Council","North Passage","East Archive","Chandlery","Enchanters Row","Rune Foundry","Guild Favor","High Court","Threadneedle","Apothecary","Crystal Arcade","Road Encounter","Griffin Yard","Sapphire Hall","South Arcade","Tea Garden","Artists Court","Mint House","Guild Favor","Astral Library","Moonlit Court","Guild Watch","Leather Lane","Silver Smith","Herbal Court","Weavers Loft","Guild Garden","Glass Studio"];
        string[] special=["Guild Gate","North Passage","Guild Favor","Road Encounter","Tide Tax","Market Levy","Toll House","Fae Ring","Caravan Rest","Guild Council","South Arcade"];
        var list=new List<GuildSpace>();
        foreach(var (names,lo,hi) in new[]{(outer,1,12),(inner,3,10)})
        {
            var coordinates=new List<(int X,int Y)>();
            for(int x=lo;x<hi;x++)coordinates.Add((x,lo));
            for(int y=lo;y<hi;y++)coordinates.Add((hi,y));
            for(int x=hi;x>lo;x--)coordinates.Add((x,hi));
            for(int y=hi;y>lo;y--)coordinates.Add((lo,y));
            for(int i=0;i<names.Length;i++)
            {
                string name=names[i];
                var p=coordinates[i];
                list.Add(new(p.X,p.Y,name,special.Contains(name)?0:name=="Ember Forge"?160:(lo==1?80:180)+i*5,""));
            }
        }
        list.Add(new(4,2,"Passage",0,""));
        list.Add(new(7,11,"Passage",0,""));
        int[] ember=[6,7,13];
        foreach(int id in ember)list[id]=list[id] with {District="Emberworks"};
        string[][] districts=[["Saltglass Quays","Lamplight Row","Caravan Ward","Lantern Gardens","Silk Quarter","Orchard Market","Crown Arcade","River Market","Briar Ward","Market Heights","Harbor Ward","Copper Ward"],
            ["Guild Archives","Runeforge","Griffin Ward","Merchant Court","Silver Quarter","Astral Ward","Glass District","Garden Ward","Moonwell Ward"]];
        for(int ring=0;ring<2;ring++)
        {
            var properties=Enumerable.Range(ring==0?0:44,ring==0?44:28).Where(i=>list[i].Price>0&&list[i].District.Length==0).ToArray();
            for(int i=0,group=0;i<properties.Length;group++)
            {
                int count=properties.Length-i==4?2:Math.Min(3,properties.Length-i);
                for(int j=0;j<count;j++,i++)list[properties[i]]=list[properties[i]] with {District=districts[ring][group]};
            }
        }
        return [..list];
    }

    private int[] guildGold=[],guildPosition=[],detained=[],escapeCards=[],guildTokens=[];
    private bool[] guildTokenLocked=[];
    private readonly int[] guildOwner=Enumerable.Repeat(-1,74).ToArray(),guildLevel=new int[74];
    private readonly bool[] pledged=new bool[74];
    private readonly List<string> guildFeed=[];
    private HashSet<string>[] builtDistricts=[];
    private bool[] roadResolved=[];
    private bool buildingContract,roadContract;
    private int guildRound=1,guildRoundLimit,guildDoubles,auctionHigh,auctionLeader=-1,auctionActor=-1;
    private readonly HashSet<int> bidders=[];
    private int guildDebt,debtCreditor=-1;
    private string guildPhase="roll";
    private int[] guildDice=[0,0],lastGuildRoute=[];
    private int guildMover=-1,guildMoveOrigin;
    private long guildMoveNumber;
    private int[][] guildRoutes=[];
    private GuildTrade? guildTrade;
    private int guildCard=-1;
    private static readonly string[] guildCards=["Festival Commission","Masterwright Test","Escape the Fae","Broken Wagon","Lost Courier","A Fae Invitation","Bridge Toll"];

    private Random? guildRandom;
    private int GuildRandom(int min,int max)=>guildRandom?.Next(min,max)??RandomNumberGenerator.GetInt32(min,max);

    private void InitializeGuild(int roundLimit,Random? random)
    {
        guildRoundLimit=roundLimit;guildRandom=random;
        guildGold=Enumerable.Repeat(900,seats).ToArray();
        guildPosition=new int[seats];
        guildTokens=Enumerable.Range(0,seats).ToArray();guildTokenLocked=new bool[seats];
        detained=new int[seats];
        escapeCards=new int[seats];
        roadResolved=new bool[seats];
        builtDistricts=Enumerable.Range(0,seats).Select(_=>new HashSet<string>()).ToArray();
    }

    public bool GuildAuctionActive=>kind==BoardGameKind.Guild&&!finished&&guildPhase=="auction";
    private int GuildActor=>guildPhase=="auction"?auctionActor:turn;
    private int GuildRent(int id)
    {
        if(pledged[id])return 0;
        int basic=Math.Max(1,(GuildSpaces[id].Price+5)/10);
        return basic*(guildLevel[id]==0&&OwnDistrict(guildOwner[id],id)?2:rentRates[guildLevel[id]]);
    }

    private IEnumerable<int> District(int id)=>Enumerable.Range(0,74).Where(i=>GuildSpaces[i].District==GuildSpaces[id].District);
    private bool OwnDistrict(int seat,int id)=>seat>=0&&GuildSpaces[id].Price>0&&District(id).All(i=>guildOwner[i]==seat);
    private int BuildCost(int id)=>id<44?55:75;
    private int PledgeValue(int id)=>GuildSpaces[id].Price/2;
    private int Worth(int seat)=>guildGold[seat]+Enumerable.Range(0,74).Where(i=>guildOwner[i]==seat)
        .Sum(i=>GuildSpaces[i].Price-(pledged[i]?RedeemCost(i):0)+(guildLevel[i]==5?6:guildLevel[i])*BuildCost(i));
    private int RedeemCost(int id)=>(PledgeValue(id)*11+9)/10;

    private GuildView GuildSnapshot(int viewer)=>new(guildPhase,[..guildGold],[..guildPosition],
        Enumerable.Range(0,74).Select(i=>new GuildDeed(guildOwner[i],guildLevel[i],pledged[i],GuildSpaces[i].Price==0?0:GuildRent(i))).ToArray(),
        [..guildDice],guildRoutes.Select(route=>route.ToArray()).ToArray(),[..detained],[..escapeCards],guildRound,guildRoundLimit,
        GuildActor,auctionHigh,auctionLeader,guildDebt,guildCard<0?null:guildCards[guildCard],guildTrade is { } offer&&(offer.Buyer==viewer||offer.Seller==viewer)?offer:null,
        [buildingContract?"Festival Supplier · Claimed":"Festival Supplier · Improve properties in two districts (+120 gold)",
         roadContract?"Back Before Dusk · Claimed":"Back Before Dusk · Resolve a road encounter, then reach Guild Gate (+90 gold)"],
        [..guildFeed],guildMoveNumber,[..lastGuildRoute],guildMover,guildDoubles,guildMoveOrigin,[..guildTokens],[..guildTokenLocked]);

    private void GuildNote(string text)
    {
        message=text;
        guildFeed.Add(text);
        if(guildFeed.Count>18)guildFeed.RemoveAt(0);
    }

    private static int Forward(int node)=>node switch {43=>0,71=>44,_=>node+1};
    private static int OtherRing(int node)=>node switch {3 or 45=>72,27 or 61=>73,_=>-1};

    private int[][] GuildPaths(int start,int steps)
    {
        var results=new List<int[]>();
        Walk(start,-1,steps,[]);
        return [..results];

        void Walk(int node,int prior,int left,int[] path)
        {
            if(left==0){results.Add(path);return;}
            if(node>=72)
            {
                var (a,b)=node==72?(3,45):(27,61);
                foreach(int exit in new[]{a,b})
                    if(exit!=prior)Walk(exit,node,left-1,[..path,exit]);
                return;
            }
            Walk(Forward(node),node,left-1,[..path,Forward(node)]);
            int link=OtherRing(node);
            if(link>=0&&link!=prior)Walk(link,node,left-1,[..path,link]);
        }
    }

    private void UpdateGuildScores()
    {
        for(int i=0;i<seats;i++)scores[i]=Worth(i);
        if(guildTrade is { } offer&&!ValidTrade(offer))
        {
            guildTrade=null;
            GuildNote("The trade offer expired because the holdings changed.");
        }
    }

    private void EndGuildTurn()
    {
        guildPhase="roll";
        guildCard=-1;guildDebt=0;debtCreditor=-1;guildRoutes=[];
        guildDice=[0,0];
        if(Enumerable.Range(0,seats).Count(Active)<2){finished=true;return;}
        int prior=turn;
        AdvanceTurn();
        if(turn<=prior&&guildRoundLimit>0&&guildRound>=guildRoundLimit){finished=true;return;}
        if(turn<=prior)guildRound++;
        guildDoubles=0;
        if(detained[turn]>0)guildPhase="fae";
        GuildNote($"Seat {turn+1} to play.");
    }

    private void SendToFae()
    {
        guildPosition[turn]=FaeRing;detained[turn]=3;guildDoubles=0;
        GuildNote($"Seat {turn+1} was sent to the Fae Ring.");
        EndGuildTurn();
    }

    private void ChargeGuild(int amount,int creditor=-1)
    {
        if(guildGold[turn]<amount){guildDebt=amount;debtCreditor=creditor;guildPhase="debt";return;}
        guildGold[turn]-=amount;
        if(creditor>=0)guildGold[creditor]+=amount;
        guildPhase="manage";
    }

    private void ArriveGuild(int id)
    {
        guildPhase="manage";
        var space=GuildSpaces[id];
        if(space.Price>0)
        {
            if(guildOwner[id]<0)guildPhase="buy";
            else if(guildOwner[id]!=turn)ChargeGuild(GuildRent(id),guildOwner[id]);
        }
        else if(space.Name is "Guild Favor" or "Road Encounter")guildPhase="draw";
        else if(space.Name is "Tide Tax" or "Market Levy" or "Toll House")ChargeGuild(space.Name=="Market Levy"?60:40);
    }

    private bool Transferable(int id,int seat)=>id is >=0 and <74&&guildOwner[id]==seat&&!pledged[id]&&District(id).All(i=>guildLevel[i]==0);
    private bool ValidTrade(GuildTrade offer)=>Active(offer.Buyer)&&Active(offer.Seller)&&offer.Buyer!=offer.Seller&&
        offer.Gold>=0&&offer.Gold<=guildGold[offer.Buyer]&&offer.Deeds.Length<=74&&offer.Deeds.Distinct().Count()==offer.Deeds.Length&&
        (offer.Gold>0||offer.Deeds.Length>0)&&Transferable(offer.Target,offer.Seller)&&offer.Deeds.All(id=>Transferable(id,offer.Buyer));

    private bool GuildTradeMove(int seat,BoardMove move)
    {
        if(move.Kind=="offer"&&guildTrade is null&&move.Trade is { } offer&&offer.Buyer==seat&&offer.Deeds is not null&&ValidTrade(offer))
        {guildTrade=offer with {Deeds=[..offer.Deeds],Id=actionRevision+1};GuildNote($"Seat {seat+1} sent a trade offer.");return true;}
        if(guildTrade is not { } active)return false;
        if(move.Kind=="withdraw"&&seat==active.Buyer||move.Kind=="decline"&&seat==active.Seller)
        {guildTrade=null;GuildNote("The trade offer was closed.");return true;}
        if(move.Kind!="accept"||seat!=active.Seller||!ValidTrade(active))return false;
        guildGold[active.Buyer]-=active.Gold;guildGold[active.Seller]+=active.Gold;
        guildOwner[active.Target]=active.Buyer;
        foreach(int id in active.Deeds)guildOwner[id]=active.Seller;
        guildTrade=null;GuildNote("The deed trade was completed.");return true;
    }

    private bool GuildAssetMove(int seat,BoardMove move)
    {
        int id=move.Value;
        if(id is <0 or >=74||guildOwner[id]!=seat)return false;
        var district=District(id).ToArray();
        switch(move.Kind)
        {
            case "pledge" when !pledged[id]&&district.All(i=>guildLevel[i]==0):
                pledged[id]=true;guildGold[seat]+=PledgeValue(id);break;
            case "redeem" when pledged[id]&&guildGold[seat]>=RedeemCost(id):
                pledged[id]=false;guildGold[seat]-=RedeemCost(id);break;
            case "sell" when guildLevel[id]>0&&guildLevel[id]==district.Max(i=>guildLevel[i]):
                guildGold[seat]+=BuildCost(id)*(guildLevel[id]==5?2:1)/2;guildLevel[id]--;break;
            case "build" when guildPhase!="debt"&&OwnDistrict(seat,id)&&district.All(i=>!pledged[i])&&
                guildLevel[id]<5&&guildLevel[id]==district.Min(i=>guildLevel[i]):
                int cost=BuildCost(id)*(guildLevel[id]==4?2:1);
                if(guildGold[seat]<cost)return false;
                guildGold[seat]-=cost;guildLevel[id]++;
                builtDistricts[seat].Add(GuildSpaces[id].District);
                if(!buildingContract&&builtDistricts[seat].Count>=2)
                {buildingContract=true;guildGold[seat]+=120;}
                break;
            default:return false;
        }
        GuildNote($"Seat {seat+1}: {move.Kind} · {GuildSpaces[id].Name}.");
        return true;
    }

    private void NextBidder(int prior)
    {
        if(bidders.Count==0||(auctionLeader>=0&&bidders.All(i=>i==auctionLeader)))
        {
            if(auctionLeader>=0)
            {
                guildGold[auctionLeader]-=auctionHigh;guildOwner[guildPosition[turn]]=auctionLeader;
                GuildNote($"Seat {auctionLeader+1} won the auction for {auctionHigh} gold.");
            }
            guildPhase="manage";auctionActor=-1;return;
        }
        auctionActor=Enumerable.Range(1,seats).Select(i=>(prior+i)%seats).First(i=>bidders.Contains(i)&&i!=auctionLeader);
    }

    private void LeaveGuild(int seat)
    {
        conceded[seat]=true;
        int creditor=seat==turn&&guildPhase=="debt"&&Active(debtCreditor)?debtCreditor:-1;
        if(creditor>=0)guildGold[creditor]+=guildGold[seat];
        guildGold[seat]=0;
        for(int id=0;id<74;id++)if(guildOwner[id]==seat)
        {guildOwner[id]=creditor;guildLevel[id]=0;if(creditor<0)pledged[id]=false;}
        GuildNote($"Seat {seat+1} left the game.");
        if(Enumerable.Range(0,seats).Count(Active)<2){finished=true;return;}
        if(seat==turn){bidders.Clear();EndGuildTurn();return;}
        if(guildPhase=="auction")
        {
            bidders.Remove(seat);
            if(auctionLeader==seat){auctionHigh=0;auctionLeader=-1;}
            if(seat==auctionActor||bidders.Count<=1)NextBidder(seat);
        }
    }

    private bool ApplyGuild(int seat,BoardMove move,out string error)
    {
        error="That action is unavailable in Guild & Gild.";
        if(finished||!Active(seat))return false;
        bool accepted=ApplyGuildAction(seat,move);
        if(accepted)UpdateGuildScores();
        return accepted;
    }

    private bool ApplyGuildAction(int seat,BoardMove move)
    {
        if(move.Kind=="concede"){LeaveGuild(seat);return true;}
        if(move.Kind=="guild-token"&&!guildTokenLocked[seat]&&move.Value is >=0 and <12){guildTokens[seat]=move.Value;return true;}
        if(move.Kind is "offer" or "accept" or "decline" or "withdraw")return GuildTradeMove(seat,move);
        if(seat!=GuildActor)return false;
        if(guildPhase=="auction")
        {
            if(move.Kind=="bid"&&move.Value>=auctionHigh+10&&move.Value<=guildGold[seat])
            {auctionHigh=move.Value;auctionLeader=seat;GuildNote($"Seat {seat+1} bid {auctionHigh} gold.");}
            else if(move.Kind=="pass-bid")bidders.Remove(seat);
            else return false;
            NextBidder(seat);return true;
        }
        if((guildPhase is "roll" or "manage" or "debt") && (move.Kind is "pledge" or "redeem" or "sell" or "build"))
            return GuildAssetMove(seat,move);
        if(guildPhase=="fae")
        {
            if(move.Kind=="wait-fae"){detained[seat]--;EndGuildTurn();return true;}
            if(move.Kind=="pay-fae"&&guildGold[seat]>=500)guildGold[seat]-=500;
            else if(move.Kind=="escape-fae"&&escapeCards[seat]>0)escapeCards[seat]--;
            else return false;
            detained[seat]=0;guildPhase="roll";return true;
        }
        if(guildPhase=="roll"&&move.Kind=="roll")
        {
            guildTokenLocked[seat]=true;
            guildDice=[GuildRandom(1,7),GuildRandom(1,7)];
            RecordDiceRoll(seat,move,guildDice);
            guildDoubles=guildDice[0]==guildDice[1]?guildDoubles+1:0;
            if(guildDoubles==3){SendToFae();return true;}
            guildRoutes=GuildPaths(guildPosition[seat],guildDice.Sum());guildPhase="route";return true;
        }
        if(guildPhase=="route"&&move.Kind=="route"&&move.Value>=0&&move.Value<guildRoutes.Length)
        {
            lastGuildRoute=guildRoutes[move.Value];guildMover=seat;guildMoveOrigin=guildPosition[seat];guildMoveNumber++;
            foreach(int id in lastGuildRoute.Where(i=>i==GuildGate))
            {
                guildGold[seat]+=200;
                if(!roadContract&&roadResolved[seat]){roadContract=true;guildGold[seat]+=90;}
            }
            guildPosition[seat]=lastGuildRoute[^1];guildRoutes=[];
            GuildNote($"Seat {seat+1} reached {GuildSpaces[guildPosition[seat]].Name}.");
            ArriveGuild(guildPosition[seat]);return true;
        }
        if(guildPhase=="buy")
        {
            int id=guildPosition[seat];
            if(move.Kind=="buy"&&guildGold[seat]>=GuildSpaces[id].Price)
            {guildGold[seat]-=GuildSpaces[id].Price;guildOwner[id]=seat;guildPhase="manage";return true;}
            if(move.Kind!="auction")return false;
            bidders.Clear();
            for(int i=0;i<seats;i++)if(Active(i))bidders.Add(i);
            guildPhase="auction";auctionHigh=0;auctionLeader=-1;
            NextBidder((seat+seats-1)%seats);return true;
        }
        if(guildPhase=="draw"&&move.Kind=="draw")
        {
            guildCard=GuildSpaces[guildPosition[seat]].Name=="Guild Favor"?GuildRandom(0,3):GuildRandom(3,7);
            guildPhase="card";return true;
        }
        if(guildPhase=="card"&&move.Kind is "resolve" or "risk")
        {
            bool risk=move.Kind=="risk";
            if(risk&&guildCard is not (1 or 3))return false;
            if(guildCard>=3)roadResolved[seat]=true;
            int gold=guildCard switch
            {0=>120,1=>risk?(GuildRandom(1,7)>=4?150:40):65,
             3=>risk?(GuildRandom(1,7)>=4?0:-45):-20,4=>65,6=>-35,_=>0};
            if(guildCard==2)escapeCards[seat]++;
            if(guildCard==5){SendToFae();return true;}
            if(gold<0)ChargeGuild(-gold);
            else {guildGold[seat]+=gold;guildPhase="manage";}
            return true;
        }
        if(guildPhase=="debt")
        {
            if(move.Kind=="bankrupt"){LeaveGuild(seat);return true;}
            if(move.Kind!="pay-debt"||guildGold[seat]<guildDebt)return false;
            ChargeGuild(guildDebt,debtCreditor);guildDebt=0;return true;
        }
        if(guildPhase!="manage"||move.Kind!="end")return false;
        if(guildDoubles>0){guildPhase="roll";guildCard=-1;return true;}
        EndGuildTurn();return true;
    }

    private BoardMove ChooseGuildMove(ComputerSkill skill)
    {
        int seat=GuildActor;
        if(guildTrade is { } trade&&trade.Seller==seat)return new("decline");
        if(guildPhase=="debt")
        {
            if(guildGold[seat]>=guildDebt)return new("pay-debt");
            int sell=Enumerable.Range(0,74).FirstOrDefault(i=>guildOwner[i]==seat&&guildLevel[i]>0&&guildLevel[i]==District(i).Max(j=>guildLevel[j]),-1);
            if(sell>=0)return new("sell",sell);
            int pledge=Enumerable.Range(0,74).FirstOrDefault(i=>guildOwner[i]==seat&&!pledged[i]&&District(i).All(j=>guildLevel[j]==0),-1);
            return pledge>=0?new("pledge",pledge):new("bankrupt");
        }
        return guildPhase switch
        {
            "roll"=>new("roll"),"route"=>new("route",skill==ComputerSkill.Beginner?0:
                Enumerable.Range(0,guildRoutes.Length).MaxBy(i=>guildRoutes[i].Contains(GuildGate)?200:-GuildRent(guildRoutes[i][^1]))),
            "buy"=>new(guildGold[seat]>=GuildSpaces[guildPosition[seat]].Price+80?"buy":"auction"),
            "auction"=>auctionHigh+10<=Math.Min(guildGold[seat]-70,GuildSpaces[guildPosition[turn]].Price)?new("bid",auctionHigh+10):new("pass-bid"),
            "draw"=>new("draw"),"card"=>new("resolve"),"fae"=>new(escapeCards[seat]>0?"escape-fae":"wait-fae"),
            _=>new("end")
        };
    }
}
