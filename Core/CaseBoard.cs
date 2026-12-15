namespace Poolshark.Core;

public static class CaseBoard
{
    public const int Width=21, Height=19, RoomCount=9;
    public static IReadOnlyList<string> Names {get;}=Array.AsReadOnly(new[]{
        "Old Sharlayan","Ishgard","Kugane","Gridania","Mor Dhona","Golmore Jungle","Limsa Lominsa","Ul’dah","Thavnair"});
    private static readonly (int Left,int Right,int Top,int Bottom)[] lanes=
        [(1,21,5,6),(1,21,11,13),(6,8,6,19),(14,16,6,19),(6,16,18,19)];
    public static IReadOnlyList<(int Room,int X,int Y,int RoadX,int RoadY)> Doors {get;}=Array.AsReadOnly(
        new (int Room,int X,int Y,int RoadX,int RoadY)[]{
            (0,3,4,3,5),(1,11,4,11,5),(2,19,4,19,5),(3,5,8,6,8),(3,3,10,3,11),
            (4,9,8,8,8),(4,11,10,11,11),(5,17,8,16,8),(5,19,10,19,11),
            (6,5,15,6,15),(6,3,14,3,13),(7,9,15,8,15),(7,13,15,14,15),
            (7,11,14,11,13),(7,11,17,11,18),(8,17,15,16,15),(8,19,14,19,13)});
    public static (int X,int Y) Origin(int room)=>(1+8*(room%3),(room/3) switch {0=>1,1=>7,_=>14});
    public static bool IsRoom(int node)=>node>=0&&node<RoomCount;
    public static int Road(int x,int y)=>RoomCount+(y-1)*Width+x-1;
    public static (int X,int Y) Coordinates(int road)=>((road-RoomCount)%Width+1,(road-RoomCount)/Width+1);
    public static bool IsRoad(int x,int y)=>lanes.Any(l=>x>=l.Left&&x<=l.Right&&y>=l.Top&&y<=l.Bottom);
    public static int? Shortcut(int room)=>room switch {0=>8,8=>0,2=>6,6=>2,_=>null};

    public static Dictionary<int,int> Reachable(int start,int steps)
    {
        var distances=new Dictionary<int,int>{{start,0}};
        var pending=new Queue<int>();
        pending.Enqueue(start);
        while(pending.TryDequeue(out int node))
        {
            int distance=distances[node];
            if(distance==steps||distance>0&&IsRoom(node))continue;
            foreach(int next in Neighbors(node))
                if(distances.TryAdd(next,distance+1))pending.Enqueue(next);
        }
        distances.Remove(start);
        return distances;
    }

    private static IEnumerable<int> Neighbors(int node)
    {
        if(IsRoom(node))
        {
            foreach(var door in Doors)
                if(door.Room==node)yield return Road(door.RoadX,door.RoadY);
            yield break;
        }

        var (x,y)=Coordinates(node);
        (int X,int Y)[] adjacent=[(x+1,y),(x-1,y),(x,y+1),(x,y-1)];
        foreach(var cell in adjacent)
            if(IsRoad(cell.X,cell.Y))yield return Road(cell.X,cell.Y);
        foreach(var door in Doors)
            if(door.RoadX==x&&door.RoadY==y)yield return door.Room;
    }
}

