using System.Numerics;
// SPDX-License-Identifier: GPL-3.0-only
// C# adaptation of tailuge/billiards physics.ts, ball.ts, constants.ts and
// collisionthrow.ts at 02947354d1fb1510c0f94426ed265167f7fa7922 (see NOTICE).
namespace Poolshark.Core;

public sealed record Physics(double R = .028575, double Mass = .17, double Mu = .007)
{
    const double G = 9.8, MuS = .126, Rho = .045;
    double Inertia => .4 * Mass * R * R;
    double SpinDown => 2.5 * ((Mu * Mass * G * 2 / 3) * Rho) / (Mass * R * R);
    public const double MaxElevation=Math.PI/3;
    public (V v, V w) Strike(double angle,double power,V offset,double elevation=0)
    {
        var dir = new V((float)Math.Cos(angle), (float)Math.Sin(angle)).Unit;
        var v = dir * (power * (1 - .25 * offset.Dot(offset)));
        var a = Math.Atan2(-offset.X, offset.Y);
        var axis = dir.UpCross;
        double cosAlpha=Math.Max(.001,Math.Cos(elevation));
        var q=dir*cosAlpha+new V(0,0,-Math.Sin(elevation));
        return (v*(float)Math.Cos(elevation), (axis*Math.Cos(a)+q.Cross(axis)*Math.Sin(a)) *
            (2.5*v.Length*(offset.Length*R)/(R*R*Math.Max(.5,cosAlpha))));
    }

    public void Cloth(Ball ball, double dt)
    {
        var before = ball.Velocity;
        var wasRolling = ball.Rolling;
        var (v,w) = (ball.Velocity,ball.Spin);
        var slip = (v + w.UpCross * R).XY;
        bool rolling = w.Dot(w) != 0 && slip.Length < .05;
        V dv,dw;
        if (rolling)
        {
            w = (v.UpCross * (1/R)) with { Z = w.Z };
            var mag = (float)w.XY.Length;
            if (mag < .1)
            {
                dv = v * (-1/dt);
                dw = new(-w.X/dt,-w.Y/dt,-SpinDown*(Math.Abs(w.Z)>24 ? 12 : 1)*Math.Sign(w.Z));
            }
            else
            {
                var mxy = (7/(5*Math.Sqrt(2))) * R * Mu * Mass * G;
                var kw = (5.0/7) * mxy / (Mass*R*R) / mag;
                dw = new(-kw*w.X,-kw*w.Y,-SpinDown*Math.Sign(w.Z));
                dv = new(R*(w.Y+dw.Y)-v.X,-R*(w.X+dw.X)-v.Y);
            }
        }
        else
        {
            dv = slip.Unit * (-MuS*G);
            dw = (slip.UpCross.Unit * (2.5*MuS*G/R)) with { Z = -SpinDown*Math.Sign(w.Z) };
        }
        dv *= dt; dw *= dt;
        // Sliding friction can bring side spin to rest, but cannot reverse it.
        if (Math.Abs(dw.Z) >= Math.Abs(w.Z)) dw = dw with { Z = -w.Z };
        var vz = (v+dv).Dot(v)<=0;
        var wz = (w+dw).Dot(w)<=0;
        var halt = (rolling ? vz || wz : vz && wz) && Math.Abs(w.Z)<=Math.Abs(dw.Z);
        ball.Velocity = halt ? default : v+dv;
        ball.Spin = halt ? default : w+dw;
        ball.Rolling = !halt && rolling;
        ball.Position += wasRolling ? (before+ball.Velocity)*(dt/2) : before*dt;
    }

    // n points from A to B at contact. Return true only for an approaching pair.
    public bool Impact(Ball a, Ball b, V n)
    {
        var point = a.Velocity-b.Velocity+(n*(-R)).Cross(a.Spin)-(n*R).Cross(b.Spin);
        double normal = n.Dot(point);
        if (normal <= 0) return false;
        var tangent = point-n*normal;
        var mag = tangent.Length;
        var jn = -(1+.925)*normal/(2/Mass);
        var jt = mag > 1e-8
            ? tangent * (-Math.Min((.01+.108*(float)Math.Exp(-1.088*mag))*Math.Abs(jn),Mass/7*mag)/mag)
            : default;
        var impulse = (n*jn+jt)*(1/Mass);
        a.Velocity = (a.Velocity+impulse).XY;
        b.Velocity = (b.Velocity-impulse).XY;
        var spin = (n*R).Cross(jt)*(1/Inertia);
        a.Spin += spin;
        b.Spin += spin;
        a.Rolling = b.Rolling = false;
        return true;
    }

    public (V v,V w) Rail(V v, V w, double angle)
    {
        v = v.Rotate(angle); w = w.Rotate(angle);
        const double e = .86;
        double sa = (float)Math.Sin(Math.Asin(.1));
        double ca = (float)Math.Cos(Math.Asin(.1));
        var s = new V(v.X*sa-v.Z*ca+R*w.Y,-v.Y-R*w.Z*ca+R*w.X*sa);
        var c = v.X*ca;
        var a = 3.5/Mass;
        var ecB = (1+e)*(c*Mass);
        var mu = .471-Math.Atan2(Math.Abs(v.Y),v.X)*.241;
        // Limit the impulse needed to stop sliding at the cushion by the
        // available friction. The transition depends on contact slip, so a
        // residual spin crossing zero no longer switches rebound models.
        var tangent = s * (1/a);
        double limit = mu*ecB;
        if (tangent.Length > limit) tangent = tangent.Unit * limit;
        var p = new V(-tangent.X*sa-ecB*ca,tangent.Y,tangent.X*ca-ecB*sa);
        var dw = new V((-R/Inertia)*p.Y*sa,(R/Inertia)*(p.X*sa-p.Z*ca),(R/Inertia)*p.Y*ca);
        return ((v+p.XY*(1/Mass)).Rotate(-angle),(w+dw).Rotate(-angle));
    }
}

public sealed class Ball(int id,V p)
{
    public int Id { get; } = id;
    public V Position { get; internal set; } = p;
    public V Velocity { get; internal set; }
    public V Spin { get; internal set; }
    public bool Rolling { get; internal set; }
    public bool Pocketed { get; internal set; }
    // Orientation is visual only and does not participate in collision or replay state.
    public Quaternion Orientation { get; internal set; } = Quaternion.Identity;
    public bool Moving => !Pocketed && (Velocity != default || Spin != default);
}



