using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Poolshark;
internal sealed partial class TableWindow
{
    private sealed record TraySkin(string Name,string? File,uint Face,uint Edge,bool LightPips);
    private static readonly TraySkin[] TraySkins=
    [
        new("Prismatic Night","prismatic-night",0xff392422,0xff73c0e5,true),
        new("Moonstone Marble","moonstone-marble",0xffecdfd4,0xff9b8072,false),
        new("Crimson Velvet","crimson-velvet",0xff302556,0xff7c9ccd,true),
        new("Obsidian Relic","obsidian-relic",0xff272526,0xff68a9d2,true),
        new("Elderwood","elderwood",0xff334858,0xff85adce,true),
        new("Classic Ivory",null,0xfff1e8d8,0xff8c755a,false)
    ];
    private sealed record TrayFelt(string Name,uint Felt,uint Rim);
    private static readonly TrayFelt[] TrayFelts=
    [
        new("Burgundy",0xff222048,0xff655395),
        new("Classic Green",0xff304b30,0xff688468),
        new("Midnight Blue",0xff43271a,0xff795845),
        new("Charcoal",0xff37322f,0xff736960)
    ];

    private sealed record DiceAppearance(TraySkin Skin,TrayFelt Felt,Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? Texture);
    private DiceAppearance CurrentDiceAppearance()
    {
        // Keep the original serialized configuration fields so existing players
        // retain their chosen finish and felt when they update.
        var skin=TraySkins[Math.Clamp(settings.FiveDiceSkin,0,TraySkins.Length-1)];
        var felt=TrayFelts[Math.Clamp(settings.FiveDiceFelt,0,TrayFelts.Length-1)];
        return new(skin,felt,DiceTexture(skin));
    }
    private Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? DiceTexture(TraySkin skin)
        =>skin.File is {} file?textures.GetFromFile(Path.Combine(assetDirectory,"DiceSkins",file+".png")).GetWrapOrDefault():null;

    private static void DrawDiceTraySurface(ImDrawListPtr draw,Vector2 origin,Vector2 size,float unit,TrayFelt felt)
    {
        var far=origin+size;
        draw.AddRectFilled(origin,far,felt.Felt,9*unit);
        draw.AddRect(origin,far,felt.Rim,9*unit,ImDrawFlags.None,1.5f*unit);
        if(Math.Min(size.X,size.Y)>12*unit)
            draw.AddRect(origin+new Vector2(5*unit),far-new Vector2(5*unit),felt.Rim,7*unit);
        for(int i=0;i<120;i++)
        {
            var grain=origin+new Vector2(6*unit+Math.Max(0,size.X-12*unit)*((i*193)%149)/149f,
                6*unit+Math.Max(0,size.Y-12*unit)*((i*107)%151)/151f);
            draw.AddCircleFilled(grain,.65f*unit,i%2==0?0x14ffffffu:0x21000000u,5);
        }
    }
    private void SetDiceAppearance(int? skin=null,int? felt=null)
    {
        if(skin.HasValue)settings.FiveDiceSkin=Math.Clamp(skin.Value,0,TraySkins.Length-1);
        if(felt.HasValue)settings.FiveDiceFelt=Math.Clamp(felt.Value,0,TrayFelts.Length-1);
        saveSettings();
    }
    private static void DrawTrayDie(ImDrawListPtr draw,Vector2 center,float size,int face,Quaternion rotation,bool held,TraySkin skin,Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? texture)
    {
        if(face==0)
        {
            draw.AddRect(center-new Vector2(size/2),center+new Vector2(size/2),0xff91b39f,6);
            return;
        }
        int adjacent=Enumerable.Range(1,6).First(n=>n!=face&&n!=7-face);
        int top=Enumerable.Range(1,6).First(n=>n!=face&&n!=7-face&&n!=adjacent&&n!=7-adjacent);
        DrawFace(Vector3.UnitZ,Vector3.UnitX,Vector3.UnitY,face,skin.Face);
        DrawFace(-Vector3.UnitZ,-Vector3.UnitX,Vector3.UnitY,7-face,0xffdbd0bd);
        DrawFace(Vector3.UnitX,-Vector3.UnitZ,Vector3.UnitY,adjacent,0xffc4b89f);
        DrawFace(-Vector3.UnitX,Vector3.UnitZ,Vector3.UnitY,7-adjacent,0xffc4b89f);
        DrawFace(-Vector3.UnitY,Vector3.UnitX,Vector3.UnitZ,top,0xffe6dcca);
        DrawFace(Vector3.UnitY,Vector3.UnitX,-Vector3.UnitZ,7-top,0xffaa9e87);

        Vector2 Project(Vector3 point)
        {
            var p=Vector3.Transform(point,rotation);
            return center+new Vector2(p.X,p.Y)*(size*.5f);
        }
        void DrawFace(Vector3 normal,Vector3 right,Vector3 down,int value,uint color)
        {
            if(Vector3.Transform(normal,rotation).Z<=.001f)return;
            var a=Project(normal-right-down);
            var b=Project(normal+right-down);
            var c=Project(normal+right+down);
            var d=Project(normal-right+down);
            draw.AddQuadFilled(a,b,c,d,skin.File is null?color:skin.Face);
            if(texture is not null)
                draw.AddImageQuad(texture.Handle,a,b,c,d,Vector2.Zero,Vector2.UnitX,Vector2.One,Vector2.UnitY,
                    normal.Z>0?0xffffffff:0xffd1d1d1);
            draw.AddQuad(a,b,c,d,held?0xffaff0f4:skin.Edge,held?2f:1f);
            void Pip(float x,float y)
            {
                var p=normal+right*x+down*y;
                uint ink=skin.LightPips?0xfffbfbf5:0xff141312;
                uint rim=skin.LightPips?0xff141312:0xfffbfbf5;
                PipDisc(.196f,rim);
                PipDisc(.143f,ink);

                void PipDisc(float radius,uint tint)
                {
                    const int sides=10;
                    var centerPoint=Project(p);
                    var last=Project(p+right*radius);
                    for(int i=1;i<=sides;i++)
                    {
                        float angle=i*MathF.Tau/sides;
                        var next=Project(p+(right*MathF.Cos(angle)+down*MathF.Sin(angle))*radius);
                        draw.AddTriangleFilled(centerPoint,last,next,tint);
                        last=next;
                    }
                }
            }
            if(value%2!=0)Pip(0,0);
            if(value>=2){Pip(-.48f,-.48f);Pip(.48f,.48f);}
            if(value>=4){Pip(-.48f,.48f);Pip(.48f,-.48f);}
            if(value==6){Pip(-.48f,0);Pip(.48f,0);}
        }
    }
}
