using System.Security.Cryptography;

namespace Poolshark.Core;

public sealed record FleetShip(int Type,int Cell,bool Vertical);
public sealed record FleetView(bool[] Ready,FleetShip[]? OwnFleet,FleetShip[][] Sunk,int[][] Shots,int[] Remaining);
public sealed record PhantomNode(float X,float Y);
public sealed record PhantomEdge(int A,int B,int Transport);
public sealed record PhantomMove(int Position,int Transport);
public sealed record PhantomClue(int Move,int Transport,int? Sighting);
public sealed record PhantomView(int PhantomSeat,int[] Locations,int[][] Tickets,int DoubleTickets,int DoubleRemaining,int Moves,
    int LastSighting,PhantomClue[] Trail,PhantomMove[] Legal,int[] Possible);
public sealed partial class BoardGame
{
    public static readonly string[] FleetNames=["Flagship","Dreadnought","Cruiser","Scout","Interceptor"];
    public static readonly int[] FleetLengths=[5,4,3,3,2];
    private FleetShip[][] fleetShips=[];
    private int[][] fleetShots=[];
    private bool[] fleetReady=[];
    public static int[] ShipCells(FleetShip ship)=>Enumerable.Range(0,FleetLengths[ship.Type]).Select(i=>ship.Cell+i*(ship.Vertical?10:1)).ToArray();
    private static bool FleetValid(FleetShip ship,IEnumerable<FleetShip> others)
    {
        if(ship.Type is <0 or >4||ship.Cell is <0 or >=100)return false;
        int length=FleetLengths[ship.Type];if(ship.Vertical?ship.Cell/10+length>10:ship.Cell%10+length>10)return false;
        var cells=ShipCells(ship);
        return !others.Any(s=>ShipCells(s).Intersect(cells).Any());
    }
    private static FleetShip[] RandomFleet()
    {
        var list=new List<FleetShip>();
        for(int type=0;type<5;type++){var legal=(from p in Enumerable.Range(0,100) from v in new[]{false,true} let s=new FleetShip(type,p,v) where FleetValid(s,list) select s).ToArray();list.Add(legal[RandomNumberGenerator.GetInt32(legal.Length)]);}
        return list.ToArray();
    }
    private void InitializeAirship(){fleetShips=Enumerable.Range(0,seats).Select(_=>RandomFleet()).ToArray();fleetShots=Enumerable.Range(0,seats).Select(_=>new int[100]).ToArray();fleetReady=new bool[seats];}
    private bool ShipSunk(int seat,FleetShip ship)=>ShipCells(ship).All(i=>fleetShots[seat][i]==2);
    private FleetView FleetSnapshot(int viewer)=>new([..fleetReady],Active(viewer)?[..fleetShips[viewer]]:null,
        fleetShips.Select((ships,seat)=>ships.Where(s=>ShipSunk(seat,s)||finished).ToArray()).ToArray(),
        fleetShots.Select(s=>s.ToArray()).ToArray(),fleetShips.Select((s,i)=>s.Count(ship=>!ShipSunk(i,ship))).ToArray());
    private bool ApplyAirship(int seat,BoardMove move,out string error)
    {
        error="Wait for your turn or place a valid vessel.";
        if(move.Kind=="concede")return ClassicConcede(seat);
        if(turn!=seat)return false;
        if(!fleetReady.All(x=>x))
        {
            if(fleetReady[seat])return false;
            if(move.Kind=="fleet-random"){fleetShips[seat]=RandomFleet();message=$"Seat {seat+1} arranged their fleet.";return true;}
            if(move.Kind=="fleet-place")
            {
                var ship=new FleetShip(move.Value,move.Color,move.LastCall);
                if(!FleetValid(ship,fleetShips[seat].Where(s=>s.Type!=ship.Type))){error="The vessel overlaps another ship or extends beyond the chart.";return false;}
                fleetShips[seat][ship.Type]=ship;return true;
            }
            if(move.Kind!="fleet-ready")return false;
            fleetReady[seat]=true;message=$"Seat {seat+1} deployed their fleet.";AdvanceTurn();return true;
        }
        if(move.Kind!="fleet-fire"||move.Value is <0 or >=100)return false;
        int enemy=1-seat,p=move.Value;
        if(fleetShots[enemy][p]!=0){error="You already fired at that sector.";return false;}
        var vessel=fleetShips[enemy].FirstOrDefault(s=>ShipCells(s).Contains(p));
        fleetShots[enemy][p]=vessel is null?1:2;
        message=$"Seat {seat+1}: {((char)('A'+p%10))}{p/10+1} · "+(vessel is null?"miss":ShipSunk(enemy,vessel)?FleetNames[vessel.Type]+" sunk":"hit")+".";
        if(fleetShips[enemy].All(s=>ShipSunk(enemy,s)))ClassicWin(seat);else AdvanceTurn();
        return true;
    }
    private BoardMove ChooseAirship(ComputerSkill skill,Random random)
    {
        if(!fleetReady[turn])return new("fleet-ready");
        int enemy=1-turn;var shots=fleetShots[enemy];int[] empty=Enumerable.Range(0,100).Where(p=>shots[p]==0).ToArray();
        if(skill==ComputerSkill.Beginner)return new("fleet-fire",empty[random.Next(empty.Length)]);
        var sunk=fleetShips[enemy].Where(s=>ShipSunk(enemy,s)).ToArray();var revealed=sunk.SelectMany(ShipCells).ToHashSet();
        var hits=Enumerable.Range(0,100).Where(p=>shots[p]==2&&!revealed.Contains(p)).ToHashSet();
        var scores=new int[100];
        if(skill==ComputerSkill.Advanced)
        {
            foreach(int type in Enumerable.Range(0,5).Where(t=>!sunk.Any(s=>s.Type==t)))foreach(int p in Enumerable.Range(0,100))foreach(bool v in new[]{false,true})
            {
                var ship=new FleetShip(type,p,v);if(!FleetValid(ship,[]))continue;int[] cells=ShipCells(ship);
                if(cells.Any(i=>shots[i]==1||revealed.Contains(i)))continue;int weight=cells.Count(hits.Contains);
                foreach(int i in cells.Where(i=>shots[i]==0))scores[i]+=weight>0?30*weight:1;
            }
        }
        else foreach(int p in empty)scores[p]=hits.Count(h=>Math.Abs(h/10-p/10)+Math.Abs(h%10-p%10)==1)*10+((p/10+p%10)%2==0?1:0);
        int best=empty.MaxBy(p=>scores[p]+random.NextDouble()*.5);return new("fleet-fire",best);
    }

    public static readonly string[] PhantomTransport=["Walk","Chocobo carriage","Aetheryte","Secret passage"];
    public static readonly PhantomNode[] PhantomNodes=Enumerable.Range(0,72).Select(i=>{int r=i/9,c=i%9;return new PhantomNode((64+c*89+((r*7+c*11)%17)-8)/840f,(70+r*75+((r*13+c*7)%15)-7)/650f);}).ToArray();
    public static readonly PhantomEdge[] PhantomEdges=CreatePhantomEdges();
    private static PhantomEdge[] CreatePhantomEdges()
    {
        var list=new List<PhantomEdge>();void Edge(int a,int b,int t)=>list.Add(new(a,b,t));
        for(int r=0;r<8;r++)for(int c=0;c<9;c++){int a=r*9+c;if(c<8)Edge(a,a+1,0);if(r<7)Edge(a,a+9,0);if(r<7&&c<8&&(r+c)%4==0)Edge(a,a+10,0);}
        foreach(var (a,b) in new (int,int)[]{(0,2),(2,4),(4,6),(6,8),(9,27),(11,29),(13,31),(15,33),(17,35),(27,29),(29,31),(31,33),(33,35),(36,54),(38,56),(40,58),(42,60),(44,62),(54,56),(56,58),(58,60),(60,62),(63,65),(65,67),(67,69),(69,71)})Edge(a,b,1);
        foreach(var (a,b) in new (int,int)[]{(2,31),(31,60),(4,40),(40,67),(9,35),(35,58),(58,27),(13,44),(44,69),(6,33),(33,63)})Edge(a,b,2);
        return list.ToArray();
    }
    private int phantomSeat,phantomMoves,phantomLastSeen=-1,phantomDouble=2,phantomDoubleRemaining;
    private int[] phantomLocations=[];
    private int[][] phantomTickets=[];
    private readonly List<PhantomClue> phantomTrail=[];
    private HashSet<int> phantomPossible=[];
    private static readonly int[] RevealMoves=[3,8,13,18,24];
    private void InitializePhantom()
    {
        phantomSeat=RandomNumberGenerator.GetInt32(seats);turn=phantomSeat;
        phantomLocations=Enumerable.Repeat(-1,seats).ToArray();
        var available=Enumerable.Range(0,PhantomNodes.Length).ToList();for(int i=0;i<seats;i++){int n=RandomNumberGenerator.GetInt32(available.Count);phantomLocations[i]=available[n];available.RemoveAt(n);}
        phantomTickets=Enumerable.Range(0,seats).Select(i=>i==phantomSeat?new[]{4,3,3,5}:new[]{10,6,4,0}).ToArray();
        if(PhantomLegal(phantomSeat).Length==0)phantomLocations[phantomSeat]=available.First(n=>PhantomNeighbors(n,3).Any(m=>!DetectiveAt(m)));
        phantomPossible=Enumerable.Range(0,PhantomNodes.Length).Where(n=>!Enumerable.Range(0,seats).Any(s=>s!=phantomSeat&&phantomLocations[s]==n)).ToHashSet();
        message=$"Seat {phantomSeat+1} is the Phantom.";
    }
    private bool DetectiveAt(int node,int except=-1)=>Enumerable.Range(0,seats).Any(i=>i!=phantomSeat&&i!=except&&Active(i)&&phantomLocations[i]==node);
    private static IEnumerable<int> PhantomNeighbors(int n,int transport)=>PhantomEdges.Where(e=>(e.A==n||e.B==n)&&(transport==3||e.Transport==transport)).Select(e=>e.A==n?e.B:e.A).Distinct();
    private PhantomMove[] PhantomLegal(int seat)
    {
        if(!Active(seat))return [];
        return (from type in Enumerable.Range(0,seat==phantomSeat?4:3) where phantomTickets[seat][type]>0 from next in PhantomNeighbors(phantomLocations[seat],type) where !DetectiveAt(next,seat) select new PhantomMove(next,type)).ToArray();
    }
    private PhantomView PhantomSnapshot(int viewer)
    {
        var locations=phantomLocations.ToArray();bool revealed=phantomTrail.LastOrDefault()?.Sighting is not null;
        if(viewer!=phantomSeat&&!finished&&!revealed)locations[phantomSeat]=-1;
        return new(phantomSeat,locations,phantomTickets.Select(t=>t.ToArray()).ToArray(),phantomDouble,phantomDoubleRemaining,phantomMoves,phantomLastSeen,[..phantomTrail],
            viewer==turn&&!finished?PhantomLegal(viewer):[],phantomPossible.Order().ToArray());
    }
    private void PhantomWin(bool fugitive,string reason)
    {
        for(int i=0;i<seats;i++)scores[i]=Active(i)&&((i==phantomSeat)==fugitive)?1:0;
        finished=true;message=reason;
    }
    private void NextPhantomActor(int after)
    {
        for(int offset=1;offset<=seats;offset++)
        {
            int next=(after+offset)%seats;
            if(next==phantomSeat)
            {
                if(phantomMoves>=24){PhantomWin(true,"The Phantom escaped after 24 moves.");return;}
                if(!Enumerable.Range(0,seats).Any(i=>i!=phantomSeat&&PhantomLegal(i).Length>0)){PhantomWin(true,"The investigators have no remaining moves.");return;}
                if(PhantomLegal(next).Length==0){PhantomWin(false,"The Phantom is surrounded.");return;}
                turn=next;return;
            }
            if(PhantomLegal(next).Length>0){turn=next;return;}
        }
        PhantomWin(true,"The investigators cannot move.");
    }
    private bool ApplyPhantom(int seat,BoardMove move,out string error)
    {
        error="Choose a reachable location and a valid transport ticket.";
        if(move.Kind=="concede")
        {
            conceded[seat]=true;
            if(seat==phantomSeat){PhantomWin(false,"The Phantom surrendered.");return true;}
            if(!Enumerable.Range(0,seats).Any(i=>i!=phantomSeat&&Active(i))){PhantomWin(true,"The investigators conceded.");return true;}
            if(seat==turn)NextPhantomActor(seat);return true;
        }
        if(turn!=seat)return false;
        if(move.Kind=="phantom-double"&&seat==phantomSeat&&phantomDouble>0&&phantomDoubleRemaining==0&&phantomMoves<23)
        {
            // A double move must leave at least one legal second move.
            if(!PhantomLegal(seat).Any(m=>Enumerable.Range(0,4).Any(t=>phantomTickets[seat][t]-(m.Transport==t?1:0)>0&&PhantomNeighbors(m.Position,t).Any(n=>!DetectiveAt(n)))))return false;
            phantomDouble--;phantomDoubleRemaining=2;message="The Phantom is using a double move.";return true;
        }
        if(move.Kind!="phantom-move"||!PhantomLegal(seat).Any(m=>m.Position==move.Value&&m.Transport==move.Color))return false;
        if(seat==phantomSeat&&phantomDoubleRemaining==2&&!Enumerable.Range(0,4).Any(t=>phantomTickets[seat][t]-(move.Color==t?1:0)>0&&PhantomNeighbors(move.Value,t).Any(n=>!DetectiveAt(n)))){error="Choose a first leg with an available second move.";return false;}
        phantomLocations[seat]=move.Value;phantomTickets[seat][move.Color]--;
        if(seat==phantomSeat)
        {
            phantomMoves++;phantomPossible=phantomPossible.SelectMany(p=>PhantomNeighbors(p,move.Color)).Where(n=>!DetectiveAt(n)).ToHashSet();
            bool reveal=RevealMoves.Contains(phantomMoves);
            if(reveal){phantomLastSeen=move.Value;phantomPossible=[move.Value];}
            phantomTrail.Add(new(phantomMoves,move.Color,reveal?move.Value:null));
            message=reveal?$"The Phantom was sighted at {move.Value+1}.":$"The Phantom travelled by {PhantomTransport[move.Color]}.";
            if(phantomDoubleRemaining>0&&--phantomDoubleRemaining>0)return true;
        }
        else
        {
            phantomTickets[phantomSeat][move.Color]++;message=$"Seat {seat+1} moved to {move.Value+1} by {PhantomTransport[move.Color]}.";
            if(phantomLocations[phantomSeat]==move.Value){PhantomWin(false,"The investigators captured the Phantom.");return true;}
            phantomPossible.Remove(move.Value);
        }
        NextPhantomActor(seat);return true;
    }
    private static int PhantomDistance(int from,IEnumerable<int> targets)
    {
        var goals=targets.ToHashSet();if(goals.Count==0)return 0;var seen=new HashSet<int>{from};var q=new Queue<(int,int)>();q.Enqueue((from,0));
        while(q.TryDequeue(out var item)){if(goals.Contains(item.Item1))return item.Item2;foreach(int n in PhantomNeighbors(item.Item1,3))if(seen.Add(n))q.Enqueue((n,item.Item2+1));}return 100;
    }
    private BoardMove ChoosePhantom(ComputerSkill skill,Random random)
    {
        var legal=PhantomLegal(turn);
        if(turn==phantomSeat&&phantomDoubleRemaining==2)legal=legal.Where(m=>Enumerable.Range(0,4).Any(t=>phantomTickets[turn][t]-(m.Transport==t?1:0)>0&&PhantomNeighbors(m.Position,t).Any(n=>!DetectiveAt(n)))).ToArray();
        if(skill==ComputerSkill.Beginner){var randomMove=legal[random.Next(legal.Length)];return new("phantom-move",randomMove.Position,Color:randomMove.Transport);}
        PhantomMove choice;
        if(turn==phantomSeat)
        {
            var detectives=Enumerable.Range(0,seats).Where(i=>i!=phantomSeat&&Active(i)).Select(i=>phantomLocations[i]).ToArray();
            choice=legal.MaxBy(m=>PhantomDistance(m.Position,detectives)*10+(m.Transport==3?-2:0)+random.NextDouble())!;
        }
        else
        {
            // Investigators use only the public possibility set, never the hidden seat location.
            choice=legal.MaxBy(m=>(phantomPossible.Contains(m.Position)?8:0)-PhantomDistance(m.Position,phantomPossible)*5+random.NextDouble()+(skill==ComputerSkill.Advanced&&m.Transport==0?1:0))!;
        }
        return new("phantom-move",choice.Position,Color:choice.Transport);
    }
}

