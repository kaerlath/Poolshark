using System.Numerics;
using Dalamud.Bindings.ImGui;
using SharedDice;

namespace Poolshark;
internal sealed partial class TableWindow
{
    private const int AppearanceRollDuration=1450;
    private readonly int[] appearanceFaces=[2,6,3,5,4];
    private readonly DiceMotion[] appearanceMotions=new DiceMotion[5];
    private long appearanceRollAt,appearanceRollEnd;

    private void DrawDicePreview(float unit)
    {
        AccentText("LIVE PREVIEW");
        ImGui.TextDisabled("Shared across every dice game");
        var appearance=CurrentDiceAppearance();
        var p=ImGui.GetCursorScreenPos();var d=ImGui.GetWindowDrawList();
        float width=Math.Max(1,ImGui.GetContentRegionAvail().X);
        float height=Math.Clamp(width*.49f,145*unit,310*unit);
        DrawDiceTraySurface(d,p,new Vector2(width,height),unit,appearance.Felt);
        float stride=Math.Min(width/5.6f,140*unit);
        float size=Math.Min(stride*.70f,100*unit);
        long now=Environment.TickCount64;bool rolling=now<appearanceRollEnd;
        d.PushClipRect(p,p+new Vector2(width,height),true);
        for(int i=0;i<appearanceFaces.Length;i++)
        {
            var center=p+new Vector2(width/2+(i-2)*stride,height*.50f);
            var motion=appearanceMotions[i];
            float progress=rolling?motion.Progress(now-appearanceRollAt):1;
            var offset=rolling?motion.Offset(progress,new Vector2(stride,height)):Vector2.Zero;
            var rotation=rolling?motion.Rotation(progress,Quaternion.Identity):Quaternion.Identity;
            d.AddCircleFilled(center+new Vector2(offset.X,size*.28f),size*.45f,0x400f1812);
            DrawTrayDie(d,center+offset,size,appearanceFaces[i],rotation,false,appearance.Skin,appearance.Texture,appearance.Pips,appearance.Effect,
                appearanceRollEnd>0?now-appearanceRollEnd:-1,unchecked((uint)(appearanceRollAt+i)));
        }
        d.PopClipRect();
        ImGui.Dummy(new Vector2(width,height));
        ImGui.Spacing();

        AccentText("DICE FINISH");
        using(fonts.Display?.Push())ImGui.TextUnformatted(appearance.Skin.Name);
        ImGui.Spacing();
        AccentText("TRAY FELT");
        using(fonts.Display?.Push())ImGui.TextUnformatted(appearance.Felt.Name);
        ImGui.Spacing();
        AccentText("ANIMATION EFFECTS");
        ImGui.SetNextItemWidth(Math.Min(width,210*unit));
        if(ImGui.BeginCombo("Pips",DiceFaceEffects.Name(appearance.Pips)))
        {
            foreach(var pips in Enum.GetValues<PipEffect>())
                if(ImGui.Selectable(DiceFaceEffects.Name(pips),pips==appearance.Pips))SetDiceAppearance(pips:pips);
            ImGui.EndCombo();
        }
        ImGui.SetNextItemWidth(Math.Min(width,210*unit));
        if(ImGui.BeginCombo("Texture",DiceFaceEffects.Name(appearance.Effect)))
        {
            foreach(var effect in Enum.GetValues<TextureEffect>())
                if(ImGui.Selectable(DiceFaceEffects.Name(effect),effect==appearance.Effect))SetDiceAppearance(effect:effect);
            ImGui.EndCombo();
        }
        ImGui.TextWrapped("Pips return to the rolled value after each effect. Happy Six animates a six into a smile.");
        ImGui.Spacing();
        if(CyanButton("TEST ROLL",new Vector2(145*unit,40*unit)))
            TestAppearanceRoll(now,false);
        if(width>290*unit)ImGui.SameLine();
        if(ImGui.Button("Test six",new Vector2(0,40*unit)))TestAppearanceRoll(now,true);
        if(ImGui.Button("Restore defaults"))SetDiceAppearance(0,0,PipEffect.Static,TextureEffect.Static);
        ImGui.TextWrapped("Your dice finish and animations are shown to opponents and spectators in every dice game. Your tray felt is personal.");
    }

    private void TestAppearanceRoll(long now,bool six)
    {
        appearanceRollAt=now;appearanceRollEnd=now+AppearanceRollDuration;
        PlayDiceRollSound(appearanceFaces.Length);
        uint seed=(uint)Random.Shared.NextInt64(0,1L<<32);
        for(int i=0;i<appearanceFaces.Length;i++)
        {
            appearanceFaces[i]=six?6:Random.Shared.Next(1,7);
            appearanceMotions[i]=DiceMotion.For(seed,i,appearanceFaces.Length,AppearanceRollDuration);
        }
    }

    private void DrawDiceCatalog(float unit)
    {
        AccentText("DICE COLLECTION");
        float width=Math.Max(1,ImGui.GetContentRegionAvail().X);
        float gap=ImGui.GetStyle().ItemSpacing.X;
        bool visible=ImGui.BeginChild("##dice-finish-catalog",new Vector2(0,Math.Clamp(ImGui.GetContentRegionAvail().Y*.48f,215*unit,355*unit)),true);
        float catalogWidth=Math.Max(1,ImGui.GetContentRegionAvail().X);
        int columns=Math.Clamp((int)((catalogWidth+gap)/(125*unit+gap)),1,3);
        float cardWidth=Math.Max(1,(catalogWidth-(columns-1)*gap)/columns);
        float cardHeight=109*unit;
        if(visible)for(int i=0;i<TraySkins.Length;i++)
        {
            if(i%columns!=0)ImGui.SameLine();
            ImGui.PushID(i);
            var p=ImGui.GetCursorScreenPos();
            var skin=TraySkins[i];
            if(ImGui.InvisibleButton("##dice-finish",new Vector2(cardWidth,cardHeight)))SetDiceAppearance(skin:i);
            var draw=ImGui.GetWindowDrawList();
            bool selected=i==Math.Clamp(settings.FiveDiceSkin,0,TraySkins.Length-1);
            draw.AddRectFilled(p,p+new Vector2(cardWidth,cardHeight),selected?0xff59442e:CircuitPanel,5*unit);
            draw.AddRect(p,p+new Vector2(cardWidth,cardHeight),selected?CircuitCyan:CircuitEdge,5*unit,ImDrawFlags.None,selected?2*unit:1*unit);
            float dieSize=Math.Min(55*unit,cardWidth*.60f);
            DrawTrayDie(draw,p+new Vector2(cardWidth*.5f,39*unit),dieSize,5,Quaternion.Identity,false,skin,DiceTexture(skin));
            float font=Math.Min(ImGui.GetFontSize(),ImGui.GetFontSize()*(cardWidth-8*unit)/Math.Max(1,ImGui.CalcTextSize(skin.Name).X));
            PokerLabel(draw,skin.Name,p+new Vector2(cardWidth*.5f,cardHeight-19*unit),Math.Max(1,font),0xffeee6dd);
            if(ImGui.IsItemHovered())ImGui.SetTooltip(skin.Name);
            ImGui.PopID();
        }
        ImGui.EndChild();
        ImGui.Spacing();AccentText("TRAY FELT");
        columns=width>=250*unit?2:1;
        cardWidth=Math.Max(1,(width-(columns-1)*gap)/columns);
        for(int i=0;i<TrayFelts.Length;i++)
        {
            if(i%columns!=0)ImGui.SameLine();
            ImGui.PushID(i);
            var p=ImGui.GetCursorScreenPos();var felt=TrayFelts[i];
            if(ImGui.InvisibleButton("##tray-felt",new Vector2(cardWidth,43*unit)))SetDiceAppearance(felt:i);
            var draw=ImGui.GetWindowDrawList();
            bool selected=i==Math.Clamp(settings.FiveDiceFelt,0,TrayFelts.Length-1);
            draw.AddRectFilled(p,p+new Vector2(cardWidth,43*unit),CircuitPanel,5*unit);
            draw.AddRect(p,p+new Vector2(cardWidth,43*unit),selected?CircuitCyan:CircuitEdge,5*unit,ImDrawFlags.None,selected?2*unit:1*unit);
            draw.AddRectFilled(p+new Vector2(7*unit,8*unit),p+new Vector2(44*unit,35*unit),felt.Felt,3*unit);
            draw.AddRect(p+new Vector2(7*unit,8*unit),p+new Vector2(44*unit,35*unit),felt.Rim,3*unit);
            draw.PushClipRect(p+new Vector2(48*unit,0),p+new Vector2(cardWidth,43*unit),true);
            draw.AddText(p+new Vector2(51*unit,(43*unit-ImGui.GetTextLineHeight())*.5f),0xffeee6dd,felt.Name);
            draw.PopClipRect();
            if(ImGui.IsItemHovered())ImGui.SetTooltip(felt.Name);
            ImGui.PopID();
        }
        ImGui.Spacing();
        ImGui.TextWrapped("Your appearance preferences are saved automatically. Light or dark pips are chosen to contrast with the finish.");
    }
}
