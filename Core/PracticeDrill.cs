using System.Text.Json;
namespace Poolshark.Core;

// Only positions and table conditions are portable. A saved drill never contains a running shot.
public sealed record PracticeDrill(ClothSpeed Cloth,PocketSize Pockets,PracticeSpot[] Spots)
{
    public static string Save(Practice table)
    {
        if(table.Active||table.Cue.Pocketed)throw new InvalidOperationException("Place the cue ball first.");
        return JsonSerializer.Serialize(new PracticeDrill(table.Cloth,table.PocketsSetting,
            table.Balls.Where(b=>!b.Pocketed).Select(b=>new PracticeSpot(b.Id,b.Position.X,b.Position.Y)).ToArray()));
    }
    public static bool TryLoad(Practice table,string? json)
    {
        if(table.Active||string.IsNullOrEmpty(json)||json.Length>8192)return false;
        try
        {
            var drill=JsonSerializer.Deserialize<PracticeDrill>(json);
            if(drill?.Spots is not {Length:>=1 and <=16} spots||!Enum.IsDefined(drill.Cloth)||!Enum.IsDefined(drill.Pockets)||
               spots[0].Id!=0||spots.Select(p=>p.Id).Distinct().Count()!=spots.Length)return false;
            var staged=new Practice();
            staged.ConfigureConditions(drill.Cloth,drill.Pockets);
            for(int id=1;id<=15;id++)staged.EditBall(id,null);
            foreach(var point in spots)
                if(!staged.EditBall(point.Id,new(point.X,point.Y)))return false;
            table.ConfigureConditions(drill.Cloth,drill.Pockets);
            return table.RestoreLayout(staged);
        }
        catch(JsonException){return false;}
    }
}
public readonly record struct PracticeSpot(int Id,double X,double Y);
