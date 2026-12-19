using System.Numerics;
using Dalamud.Bindings.ImGui;
using SharedDice;
using Poolshark.Core;

namespace Poolshark;
internal sealed partial class TableWindow
{
    private sealed record TraySkin(string Name,string? File,uint Face,uint Edge,bool LightPips,uint Tint=0xffffffff);
    private static readonly TraySkin[] TraySkins=
    [
        new("Prismatic Night","prismatic-night",0xff392422,0xff73c0e5,true),
        new("Moonstone Marble","moonstone-marble",0xffecdfd4,0xff9b8072,false),
        new("Crimson Velvet","crimson-velvet",0xff302556,0xff7c9ccd,true),
        new("Obsidian Relic","obsidian-relic",0xff272526,0xff68a9d2,true),
        new("Elderwood","elderwood",0xff334858,0xff85adce,true),
        new("Classic Ivory",null,0xfff1e8d8,0xff8c755a,false),
        new("Aether Teal",null,0xffa2871f,0xff6ebae3,true),
        new("Royal Amethyst",null,0xffa83b6e,0xffefc9c4,true),
        new("Obsidian Gold",null,0xff302622,0xff4fbaf2,true),
        new("Ivory Brass",null,0xffa6cfe0,0xff2b6394,false),
        new("Ember Copper",null,0xff2029a3,0xff599efc,true),
        new("Astral Glass","astral-glass",0xff5c1921,0xffed9e80,true),
        new("Frostbound","frostbound",0xffefcfa1,0xffffdbad,false),
        new("Emerald Marble","moonstone-marble",0xff5ca633,0xff54b8db,false,0xff8cf25c),
        new("Rose Quartz","moonstone-marble",0xffb38cf2,0xff7a99e0,false,0xffd1aaff),
        new("Sapphire Marble","moonstone-marble",0xfff28c4d,0xffffd1b3,false,0xffffa661),
        new("Amethyst Ice","frostbound",0xffe666a6,0xffffb3d1,false,0xffff99f2),
        new("Jade Frost","frostbound",0xffa6e64d,0xffd1ff9e,false,0xffadff8c),
        new("Honey Amber","moonstone-marble",0xff33a8f2,0xff2e77c7,false,0xff52bfff),
        new("Rainbow Opal","rainbow-opal",0xffe6cce6,0xff87cce8,false)
    ];
    private sealed record TrayFelt(string Name,uint Felt,uint Rim,bool Light=false,bool Wood=false)
    {
        public uint Text=>Light?0xff26313b:0xfff5eddf;
    }
    private static readonly TrayFelt[] TrayFelts=
    [
        new("Burgundy",0xff222048,0xff655395),
        new("Classic Green",0xff304b30,0xff688468),
        new("Midnight Blue",0xff43271a,0xff795845),
        new("Charcoal",0xff37322f,0xff736960),
        new("Classic Felt",0xff1f2e0e,0xff5792a6),
        new("Midnight Velvet",0xff1d100c,0xffab856e),
        new("Burgundy Felt",0xff140e33,0xff576ea6),
        new("Slate",0xff2e2924,0xff94877b),
        new("Dark Walnut",0xff0e131b,0xff3d6ea3,Wood:true),
        new("Parchment",0xff8aa8b8,0xff2e4a61,Light:true)
    ];

    private sealed record DiceAppearance(TraySkin Skin,TrayFelt Felt,Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? Texture,PipEffect Pips,TextureEffect Effect);
    private DiceAppearance CurrentDiceAppearance(BoardDiceRoll? roll=null)
    {
        // Keep the original serialized configuration fields so existing players
        // retain their chosen finish and felt when they update.
        var skin=TraySkins[Math.Clamp(roll?.Style.Skin??settings.FiveDiceSkin,0,TraySkins.Length-1)];
        var felt=TrayFelts[Math.Clamp(settings.FiveDiceFelt,0,TrayFelts.Length-1)];
        if(roll is not null)return new(skin,felt,DiceTexture(skin),DiceFaceEffects.PipFromId(roll.Style.Pips),DiceFaceEffects.TextureFromId(roll.Style.Texture));
        return new(skin,felt,DiceTexture(skin),Enum.IsDefined(settings.DicePipEffect)?settings.DicePipEffect:PipEffect.Static,
            Enum.IsDefined(settings.DiceTextureEffect)?settings.DiceTextureEffect:TextureEffect.Static);
    }
    private BoardMove WithDiceStyle(BoardMove move)
        =>move.Kind is "roll" or "trial-roll" or "wyrm-roll"
            ?move with {DiceStyle=new BoardDiceStyle(settings.FiveDiceSkin,DiceFaceEffects.Id(settings.DicePipEffect),DiceFaceEffects.Id(settings.DiceTextureEffect)).Validated()}
            :move;


    private static int RollEffectDuration(BoardDiceRoll roll)
    {
        var pips=DiceFaceEffects.PipFromId(roll.Style.Pips);
        var texture=DiceFaceEffects.TextureFromId(roll.Style.Texture);
        for(int i=0;i<roll.Faces.Length;i++)
        {
            int face=roll.Faces[i];
            uint seed=unchecked(roll.Seed+(uint)i);
            var active=DiceFaceEffects.Resolve(pips,face,seed);
            if(active!=PipEffect.Static&&(active!=PipEffect.HappySix||face==6)||
               face==6&&DiceFaceEffects.Resolve(texture,seed,true)==TextureEffect.Critical)
                return DiceFaceEffects.PipDurationMs;
        }
        return 0;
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
            if(!felt.Wood)draw.AddCircleFilled(grain,.65f*unit,i%2==0&&!felt.Light?0x14ffffffu:0x21000000u,5);
        }
    }
    private void SetDiceAppearance(int? skin=null,int? felt=null,PipEffect? pips=null,TextureEffect? effect=null)
    {
        if(skin.HasValue)settings.FiveDiceSkin=Math.Clamp(skin.Value,0,TraySkins.Length-1);
        if(felt.HasValue)settings.FiveDiceFelt=Math.Clamp(felt.Value,0,TrayFelts.Length-1);
        if(pips.HasValue)settings.DicePipEffect=pips.Value;
        if(effect.HasValue)settings.DiceTextureEffect=effect.Value;
        saveSettings();
    }
    private static void DrawTrayDie(ImDrawListPtr draw,Vector2 center,float size,int face,Quaternion rotation,bool held,TraySkin skin,Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? texture,PipEffect pips=PipEffect.Static,TextureEffect effect=TextureEffect.Static,double settledMs=-1,uint seed=0)
    {
        if(face==0)
        {
            draw.AddRect(center-new Vector2(size/2),center+new Vector2(size/2),0xff91b39f,6);
            return;
        }
        pips=DiceFaceEffects.Resolve(pips,face,seed);
        effect=DiceFaceEffects.Resolve(effect,seed,face==6);
        int adjacent=Enumerable.Range(1,6).First(n=>n!=face&&n!=7-face);
        int top=Enumerable.Range(1,6).First(n=>n!=face&&n!=7-face&&n!=adjacent&&n!=7-adjacent);
        uint Shade(float brightness)
        {
            var color=ImGui.ColorConvertU32ToFloat4(skin.Face);
            return ImGui.ColorConvertFloat4ToU32(new Vector4(color.X*brightness,color.Y*brightness,color.Z*brightness,color.W));
        }
        if(effect==TextureEffect.Critical&&face==6)DiceEffectDrawing.Celebration(draw,center,size*.65f,settledMs,seed);
        DrawFace(Vector3.UnitZ,Vector3.UnitX,Vector3.UnitY,face,skin.Face);
        DrawFace(-Vector3.UnitZ,-Vector3.UnitX,Vector3.UnitY,7-face,Shade(.78f));
        DrawFace(Vector3.UnitX,-Vector3.UnitZ,Vector3.UnitY,adjacent,Shade(.70f));
        DrawFace(-Vector3.UnitX,Vector3.UnitZ,Vector3.UnitY,7-adjacent,Shade(.70f));
        DrawFace(-Vector3.UnitY,Vector3.UnitX,Vector3.UnitZ,top,Shade(.90f));
        DrawFace(Vector3.UnitY,Vector3.UnitX,-Vector3.UnitZ,7-top,Shade(.58f));

        if(pips!=PipEffect.Static&&(pips!=PipEffect.HappySix||face==6)&&settledMs>=350&&settledMs<DiceFaceEffects.PipDurationMs)
        {
            var badge=center+new Vector2(size*.39f,size*.40f);float half=size*.11f;
            draw.AddRectFilled(badge-new Vector2(half),badge+new Vector2(half),0xe0172029,3);
            PokerLabel(draw,face.ToString(),badge,size*.16f,0xffffffff);
        }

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
            {
                var tint=ImGui.ColorConvertU32ToFloat4(skin.Tint);
                if(normal.Z<=0)tint*=new Vector4(.82f,.82f,.82f,1);
                draw.AddImageQuad(texture.Handle,a,b,c,d,Vector2.Zero,Vector2.UnitX,Vector2.One,Vector2.UnitY,
                    ImGui.ColorConvertFloat4ToU32(tint));
            }
            double clock=Environment.TickCount64/1000d;
            if(effect==TextureEffect.Elemental)DiceEffectDrawing.Elemental(draw,new[]{a,b,c,d},clock,seed);
            else if(effect==TextureEffect.Pulse)
                draw.AddQuadFilled(a,b,c,d,ImGui.ColorConvertFloat4ToU32(new Vector4(.58f,.88f,1,DiceFaceEffects.Pulse(clock))));
            else if(effect==TextureEffect.Shimmer)
            {
                float x=DiceFaceEffects.ShimmerPosition(clock)*2-1;
                for(int strip=0;strip<5;strip++)
                {
                    float l=Math.Clamp(x-.4f+strip*.16f,-1,1),r=Math.Clamp(x-.4f+(strip+1)*.16f,-1,1);
                    if(r<=l)continue;
                    uint light=ImGui.ColorConvertFloat4ToU32(new Vector4(1,1,1,.19f*(1-Math.Abs(strip-2)/3f)));
                    draw.AddQuadFilled(Project(normal+right*l-down),Project(normal+right*r-down),Project(normal+right*r+down),Project(normal+right*l+down),light);
                }
            }
            draw.AddQuad(a,b,c,d,held?0xffaff0f4:skin.Edge,held?2f:1f);
            void Pip(float x,float y,float scale)
            {
                var p=normal+right*x+down*y;
                uint ink=skin.LightPips?0xfffbfbf5:0xff141312;
                uint rim=skin.LightPips?0xff141312:0xfffbfbf5;
                PipDisc(.196f*scale,rim);
                PipDisc(.143f*scale,ink);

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
            var active=normal==Vector3.UnitZ?pips:PipEffect.Static;
            var positions=DiceFaceEffects.Positions(value,active,settledMs,seed);
            var projectedCenter=Project(normal);
            DiceEffectDrawing.DecoratePips(draw,positions,projectedCenter,Project(normal+right)-projectedCenter,Project(normal+down)-projectedCenter,active,settledMs);
            for(int i=0;i<positions.Length;i++)
                Pip(positions[i].X,positions[i].Y,DiceFaceEffects.PipScale(active,i,settledMs));
        }
    }
}
