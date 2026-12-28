using System.Numerics;
namespace Poolshark.Core;
public enum LaneOil { House, Short, Long, Sport }
public enum BallType { Reactive, Plastic, Urethane, Pearl, Heavyweight, Lightweight }
public enum BowlSkin { Obsidian, Ruby, Sapphire, Prismatic, Marble, Crystal, Lightning, Flame }
public enum LaneStyle { Crystal, Walnut, Midnight, Aurora }
public enum BowlMode { Standard, Cosmic, NoTap, Baker, SpareChallenge, Elimination, Precision, Drills }
public readonly record struct BowlingPose(Vector2 Ball,Vector2[] Pins,float Speed,Vector2[]? Lean=null,float Rotation=0);
public sealed record BowlingRoll(BowlingPose[] Frames,int Fallen,float ReleaseMph,int Contact=-1,int Gutter=-1);
public static class BowlingLane
{
    public const float Width=1.054f, Deck=18.288f, Arrows=4.572f, End=19.65f, ReplayStep=1f/60;
    public static Vector2 Pin(int i)
    {
        int row=0;
        while(i>row) i-=++row;
        return new((i-row*.5f)*.305f,Deck+row*.264f);
    }
    public static float Grip(Vector2 p,LaneOil pattern,byte[]? wear)
    {
        float length=pattern switch {LaneOil.Short=>9.3f,LaneOil.Long=>13.7f,LaneOil.Sport=>12.3f,_=>11.7f};
        float stripe=Math.Clamp((p.X/Width+.5f)*12,0,12);
        int index=(int)stripe;
        float dry=wear is {Length:13}?(wear[index]+(wear[Math.Min(index+1,12)]-wear[index])*(stripe-index))/255f:0;
        float edge=pattern==LaneOil.Sport?0:Math.Clamp((Math.Abs(p.X)-.17f)*2.8f,0,.8f);
        return Math.Clamp(.02f+edge*.13f+dry*.18f+(p.Y-length+2.8f+edge+dry)/5.6f,0,1);
    }
    public static BowlingRoll Throw(float board,float target,float hook,float power,int standing,
        BallType ball=BallType.Reactive,LaneOil oil=LaneOil.House,byte[]? wear=null,float spin=1,bool preview=false)
    {
        const float dt=1f/480, ballR=.108f, pinR=.072f;
        board=Math.Clamp(board,-.49f,.49f);target=Math.Clamp(target,-.49f,.49f);
        float mass=ball switch{BallType.Heavyweight=>7.25f,BallType.Lightweight=>5.45f,_=>6.8f};
        float response=ball switch{BallType.Plastic=>.13f,BallType.Urethane=>.62f,BallType.Pearl=>1.48f,_=>1f};
        float launch=(4.5f+Math.Clamp(power,0,1)*4.2f)*MathF.Sqrt(6.8f/mass);
        var p=new Vector2[11];var v=new Vector2[11];var poses=new List<BowlingPose>();
        var lean=new Vector2[11];var angular=new Vector2[11];var removed=new bool[11];
        for(int i=1;i<=10;i++)p[i]=Pin(i-1);
        p[0]=new(board,0);v[0]=Vector2.Normalize(new(target-board,Arrows))*launch;
        float rotation=0,omega=launch/ballR*.65f,sideSpin=Math.Clamp(hook,-1,1)*Math.Clamp(spin,0,1.5f)*24;
        int fallen=0,contact=-1,gutter=-1;
        bool Active(int i)=>i==0?gutter<0&&p[0].Y<End:!removed[i]&&(standing&(1<<(i-1)))!=0;
        bool Down(int i)=>i>0&&(fallen&(1<<(i-1)))!=0;
        void Record()=>poses.Add(new(p[0],preview?[]:p[1..],v[0].Length(),preview?null:lean[1..],rotation));
        for(int step=0;step<480*8;step++){
            if(step%8==0)Record();
            if(Active(0)){
                float grip=Grip(p[0],oil,wear);
                if(ball==BallType.Pearl)grip*=grip;
                float slip=v[0].Length()-omega*ballR;
                omega+=slip*(.5f+grip*6)*dt/ballR;
                rotation+=omega*dt;
                if(p[0].Y<Deck)v[0].X+=sideSpin*.045f*response*grip*dt;
                sideSpin*=1-.48f*grip*dt;
                v[0]*=1-(.014f+.017f*grip+Math.Abs(slip)*.002f)*dt;
                p[0]+=v[0]*dt;
                if(Math.Abs(p[0].X)>Width/2){
                    gutter=step/8;p[0].X=MathF.CopySign(.61f,p[0].X);v[0].X=0;
                }
            }else if(gutter>=0&&p[0].Y<End)p[0].Y+=MathF.Max(v[0].Y,1)*dt;
            if(preview){if(p[0].Y>=Deck||gutter>=0)break;continue;}
            for(int i=1;i<=10;i++){
                if(!Active(i))continue;
                p[i]+=v[i]*dt;
                float speed=v[i].Length();
                if(speed>0)v[i]*=Math.Max(0,1-(Down(i)?3.1f:4.4f)*dt/speed);
                if(MathF.Abs(p[i].X)>.65f){p[i].X=MathF.CopySign(.65f,p[i].X);v[i].X*=-.35f;}
                if(p[i].Y>End){removed[i]=true;fallen|=1<<(i-1);v[i]=Vector2.Zero;continue;}
                if(!Down(i)){
                    angular[i]-=(lean[i]*90+angular[i]*5)*dt;
                    lean[i]+=angular[i]*dt;
                    if(lean[i].LengthSquared()>.115f||Math.Abs(p[i].X)>.54f){
                        fallen|=1<<(i-1);
                        if(lean[i].LengthSquared()<.001f)lean[i]=Vector2.UnitX*.35f;
                    }
                }else{
                    var n=Vector2.Normalize(lean[i]);
                    float twist=(n.X*v[i].Y-n.Y*v[i].X)*2.4f;
                    lean[i]=Vector2.Normalize(n+new Vector2(-n.Y,n.X)*twist*dt)*Math.Min(1,lean[i].Length()+dt*5);
                }
            }
            for(int a=0;a<10;a++)for(int b=a+1;b<=10;b++){
                if(!Active(a)||!Active(b))continue;
                // A tipped pin contacts along its projected length, including its neck.
                var pa=p[a];var pb=p[b];
                Vector2 Closest(Vector2 foot,Vector2 axis,Vector2 point)=>
                    foot+axis*Math.Clamp(Vector2.Dot(point-foot,axis)/Math.Max(.00001f,axis.LengthSquared()),0,.265f);
                if(Down(a))pa=Closest(pa,lean[a],pb);
                if(Down(b))pb=Closest(pb,lean[b],pa);
                Vector2 delta=pb-pa;
                float gap=(a==0?ballR:Down(a)?.045f:pinR)+(Down(b)?.045f:pinR);
                if(delta.LengthSquared()>=gap*gap)continue;
                float d=delta.Length();
                var normal=d>.00001f?delta/d:Vector2.UnitY;
                float ia=a==0?1/mass:1/1.55f,ib=1/1.55f;
                var correction=normal*((gap-d)/(ia+ib));
                p[a]-=correction*ia;p[b]+=correction*ib;
                float closing=Vector2.Dot(v[a]-v[b],normal);
                if(closing<=0)continue;
                if(a==0&&contact<0)contact=step/8;
                var impulse=normal*((Down(a)||Down(b)?1.12f:1.48f)*closing/(ia+ib));
                v[a]-=impulse*ia;v[b]+=impulse*ib;
                if(a>0)angular[a]-=impulse*ia*20f;
                angular[b]+=impulse*ib*20f;
            }
            if(p[0].Y>=End&&v.Skip(1).All(w=>w.LengthSquared()<.0025f)&&
               Enumerable.Range(1,10).All(i=>!Active(i)||(Down(i)?lean[i].LengthSquared()>.99f:angular[i].LengthSquared()<.02f)))break;
        }
        Record();
        return new(poses.ToArray(),fallen,launch*2.23694f,contact,gutter);
    }
}

