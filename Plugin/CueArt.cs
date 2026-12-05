using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private const float CueLength=58*.0254f;

    private static (uint Shaft,uint Butt,uint Grip,uint Trim,int Motif,bool Carbon,string Label) CueLook(CueStyle style)
        => style switch
    {
        CueStyle.Ebony=>(0xff4f4c48,0xff24292f,0xff434442,0xffd3dcd8,1,true,"Carbon weave · silver spears · crosshatched wrap"),
        CueStyle.Rosewood=>(0xff96b6d3,0xff34247b,0xff3b4557,0xffbfd8eb,2,false,"Maple grain · ivory split diamonds · leather wrap"),
        CueStyle.Azure=>(0xffb4d2e9,0xff976030,0xff805622,0xfff9e49e,3,false,"Maple grain · stepped chevrons · blue sleeve"),
        CueStyle.EmeraldBrass=>(0xff9ac7d6,0xff456c18,0xff384f25,0xff66bae8,4,false,"Maple grain · brass lattice · green lacquer"),
        CueStyle.VioletPearl=>(0xff4b4653,0xff754281,0xff654d58,0xffeeddf4,5,true,"Carbon weave · pearl flames · violet forearm"),
        CueStyle.EmberCopper=>(0xff9bbde4,0xff295bb8,0xff344159,0xff89adf7,3,false,"Maple grain · copper chevrons · dark wrap"),
        CueStyle.IceSilver=>(0xff524b46,0xffb89572,0xff83684d,0xfff8eee7,1,true,"Carbon weave · silver spears · steel-blue wrap"),
        CueStyle.MidnightGold=>(0xff3d3734,0xff28211f,0xff282525,0xff71c9ed,4,true,"Carbon weave · gold lattice · black sleeve"),
        CueStyle.CherryIvory=>(0xffd1dce9,0xff37297d,0xff3c3538,0xffdbeaf1,2,false,"Maple grain · ivory split diamonds · cherry lacquer"),
        CueStyle.JadeLacquer=>(0xffd3e1d3,0xff78852e,0xff4d6322,0xffb7e7bc,5,false,"Maple grain · jade flames · woven wrap"),
        CueStyle.Prism=>(0xff645057,0xff80599e,0xff553c4a,0xfffab6ed,6,true,"Carbon weave · prismatic facets · garnet grip"),
        _=>(0xff8cbad9,0xff4773a7,0xff26342d,0xff9ccee5,0,false,"Maple grain · traditional splice points · linen wrap")
    };

    private static void DrawCue(ImDrawListPtr dl,Vector2 tip,Vector2 direction,float scale,CueStyle style)
        => RenderCue(dl,tip,-direction*(scale*CueLength),0,1,scale*.035f,style,false);

    // Both the collection and the at-table cue use one set of finishes and motifs.
    private static void RenderCue(ImDrawListPtr dl,Vector2 start,Vector2 axis,float from,float to,float thickness,CueStyle style,bool detail)
    {
        if(axis.LengthSquared()<1) return;
        var direction=Vector2.Normalize(axis);
        var side=new Vector2(-direction.Y,direction.X);
        var art=CueLook(style);
        Vector2 At(float x,float y=0)=>start+axis*(x-from)+side*(y*thickness*(.18f+.32f*x));
        void Strip(float a,float b,uint color)
        {
            a=Math.Max(a,from); b=Math.Min(b,to);
            if(b>a) dl.AddQuadFilled(At(a,-1),At(b,-1),At(b,1),At(a,1),color);
        }
        void Line(float a,float ay,float b,float by,uint color,float width=1)
        {
            if(a>=from && b<=to) dl.AddLine(At(a,ay),At(b,by),color,width);
        }
        void Point(float a,float b,float y,float span,uint color)
        {
            if(a>=from && b<=to) dl.AddTriangleFilled(At(a,y),At(b,y-span),At(b,y+span),color);
        }
        void DiamondMark(float a,float b,float y,float span,uint color)
        {
            if(a<from||b>to) return;
            float m=(a+b)*.5f;
            dl.AddQuadFilled(At(a,y),At(m,y+span),At(b,y),At(m,y-span),color);
        }
        Strip(0,.009f,0xffa8c7b5); Strip(.009f,.026f,0xffe3edeb);
        Strip(.026f,.484f,art.Shaft); Strip(.484f,.509f,0xff424047);
        Strip(.491f,.496f,art.Trim); Strip(.503f,.506f,art.Trim);
        Strip(.509f,.697f,art.Butt); Strip(.697f,.89f,art.Grip);
        Strip(.89f,.976f,art.Butt); Strip(.976f,1,0xff232429);
        foreach(float ring in new[] { .509f,.688f,.699f,.882f,.894f,.968f })
            Strip(ring,ring+.004f,art.Trim);
        if(detail)
        {
            if(art.Carbon)
                for(int i=0;i<34;i++)
                {
                    float x=.034f+i*.013f;
                    Line(x,-.85f,x+.012f,.8f,0x426f797d);
                    Line(x,.85f,x+.012f,-.8f,0x40202429);
                }
            else
                for(int i=0;i<5;i++)
                {
                    float y=-.76f+i*.32f,x=.038f+i*.014f;
                    Line(x,y,.25f,y+.11f,0x394b3b26);
                    Line(.25f,y+.11f,.476f-i*.009f,y,0x394b3b26);
                }
            for(int i=0;i<31;i++)
            {
                float x=.707f+i*.0054f;
                Line(x,-.82f,x+.009f,.82f,0x527f8084);
                if(art.Motif%2!=0) Line(x,.82f,x+.009f,-.82f,0x59191a1c);
            }
        }
        switch(art.Motif)
        {
            case 0: Point(.53f,.675f,0,.73f,art.Trim); Point(.551f,.677f,0,.40f,art.Butt); break;
            case 1:
                for(int i=-1;i<=1;i++) Point(.524f+Math.Abs(i)*.034f,.677f,i*.50f,.21f,art.Trim);
                Point(.912f,.963f,0,.70f,art.Trim);
                break;
            case 2:
                DiamondMark(.522f,.68f,0,.83f,art.Trim);
                DiamondMark(.547f,.666f,0,.45f,art.Butt);
                DiamondMark(.56f,.653f,0,.16f,art.Trim);
                break;
            case 3:
                for(int i=0;i<3;i++)
                {
                    float x=.53f+i*.043f;
                    Point(x,x+.031f,0,.83f,art.Trim);
                    Point(x+.009f,x+.035f,0,.80f,art.Butt);
                }
                break;
            case 4:
                for(int i=0;i<4;i++)
                {
                    float x=.522f+i*.041f;
                    DiamondMark(x,x+.048f,0,.87f,art.Trim);
                    DiamondMark(x+.009f,x+.039f,0,.57f,art.Butt);
                }
                break;
            case 5:
                Point(.519f,.673f,-.39f,.38f,art.Trim);
                Point(.547f,.675f,.36f,.46f,art.Trim);
                Point(.556f,.677f,-.29f,.21f,art.Butt);
                Point(.578f,.679f,.21f,.28f,art.Butt);
                break;
            case 6:
                Point(.52f,.62f,-.44f,.36f,0xffffdea0);
                Point(.548f,.664f,0,.42f,0xff6bc9ee);
                Point(.58f,.683f,.42f,.37f,0xffe791da);
                break;
        }
        DiamondMark(.906f,.959f,0,.54f,art.Trim);
        DiamondMark(.916f,.949f,0,.23f,art.Butt);
        Line(.034f,-.57f,.472f,-.57f,0x77e0f3ff);
    }
}
