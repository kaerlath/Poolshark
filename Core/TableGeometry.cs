namespace Poolshark.Core;

public sealed partial class Practice
{
    private const double GeometryTolerance = .0000005;
    // The center loses support inside the visible well, leaving a narrow
    // playable lip. Keep the capture arc behind the straight cushion line.
    private double SideCapture => Math.Min(SideOpening/2-.014,.025+Radius-.001);
    private const double CornerDrop = .051;
    private static readonly TableRails StandardRails = new(1);
    private static readonly TableRails CasualRails = new(1.12);
    private static readonly TableRails TournamentRails = new(.92);
    private TableRails rails = StandardRails;

    public ClothSpeed Cloth { get; private set; }
    public PocketSize PocketsSetting { get; private set; }
    public Physics MotionPhysics { get; private set; } = new(Mu:.014);
    public double SideOpening => rails.Side;
    public double CornerOpening => rails.Corner;
    public double WellRadius(int index) => (index is 1 or 4 ? SideOpening : CornerOpening)/2;

    public void ConfigureConditions(ClothSpeed cloth, PocketSize pockets)
    {
        if (Cloth == cloth && PocketsSetting == pockets) return;
        double drag = cloth switch
        {
            ClothSpeed.Standard => .014,
            ClothSpeed.Slow => .018,
            ClothSpeed.Fast => .010,
            _ => throw new ArgumentOutOfRangeException(nameof(cloth))
        };
        rails = pockets switch
        {
            PocketSize.Standard => StandardRails,
            PocketSize.Casual => CasualRails,
            PocketSize.Tournament => TournamentRails,
            _ => throw new ArgumentOutOfRangeException(nameof(pockets))
        };
        Cloth = cloth;
        PocketsSetting = pockets;
        MotionPhysics = new Physics(Mu:drag);
    }

    // The cushion noses end at rounded tips. Behind each tip is the angled
    // facing shown by the table renderer. All dimensions are in metres.
    private readonly record struct RailFace(V Start, V Axis, double Length, V Normal, bool Jaw);

    private sealed class TableRails
    {
        public readonly double Side, Corner;
        public readonly RailFace[] Faces;

        public TableRails(double scale)
        {
            Side = SideMouth*scale;
            Corner = CornerMouth*scale;
            var faces = new List<RailFace>(18);
            double corner = Corner/Math.Sqrt(2);
            double side = Side/2;
            void Add(V start, V end, V outward, bool jaw)
            {
                V axis = (end-start).Unit;
                V normal = axis.UpCross;
                if (normal.Dot(outward)<0) normal *= -1;
                faces.Add(new(start,axis,(end-start).Length,normal,jaw));
            }
            foreach (int sign in new[] {-1,1})
            {
                double y = sign<0 ? 0 : Height;
                double x = sign<0 ? 0 : Width;
                var vertical = new V(0,sign);
                var horizontal = new V(sign,0);
                Add(new(corner,y),new(Width/2-side,y),vertical,false);
                Add(new(Width/2+side,y),new(Width-corner,y),vertical,false);
                Add(new(x,corner),new(x,Height-corner),horizontal,false);
                Add(new(corner,y),new(corner-.021,y+sign*.051),vertical,true);
                Add(new(Width-corner,y),new(Width-corner+.021,y+sign*.051),vertical,true);
                Add(new(Width/2-side,y),new(Width/2-side+.012,y+sign*.051),vertical,true);
                Add(new(Width/2+side,y),new(Width/2+side-.012,y+sign*.051),vertical,true);
                Add(new(x,corner),new(x+sign*.051,corner-.021),horizontal,true);
                Add(new(x,Height-corner),new(x+sign*.051,Height-corner+.021),horizontal,true);
            }
            Faces = faces.ToArray();
        }
    }

    // Earliest event along a centre path. The normal points from the ball
    // into the rail. A non-negative pocket identifies a crossed drop line.
    public bool FirstBoundary(V from,V to,out double fraction,out V outwardNormal,out int pocket)
    {
        fraction = double.PositiveInfinity;
        outwardNormal = default;
        pocket = -1;
        if (InsideRails(from) && InsideRails(to)) return false;
        V travel = to-from;
        foreach (var face in rails.Faces)
        {
            // Each jaw's start is also one of the twelve cushion ends.
            if (face.Jaw && SweepCircle(face.Start-from,face.Start-to,Radius,out double cap,out V normal) && cap<fraction)
            {
                fraction = cap;
                outwardNormal = normal;
            }
            double toward = travel.Dot(face.Normal);
            if (toward<=1e-14) continue;
            double clearance = (face.Start-from).Dot(face.Normal)-Radius;
            if (clearance < -GeometryTolerance || clearance > toward) continue;
            double time = Math.Max(0,clearance/toward);
            if (time>=fraction) continue;
            double along = (from+travel*time-face.Start).Dot(face.Axis);
            if (along<0 || along>face.Length) continue;
            fraction = time;
            outwardNormal = face.Normal;
        }

        // Sweep the entire step through the pocket opening. In particular a
        // fast shot can cross a narrow corner throat between two samples.
        for (int i=0;i<Pockets.Count;i++)
        {
            V center = Pockets[i];
            double sy = center.Y==0 ? 1 : -1;
            double y = (from.Y-center.Y)*sy;
            double dy = travel.Y*sy;
            if(i is 1 or 4)
            {
                V well=PocketWell(i);
                if(SweepCircle(from-well,to-well,SideCapture,out double entry,out _) && entry<fraction)
                {
                    fraction=entry;
                    outwardNormal=default;
                    pocket=i;
                }
                continue;
            }
            double sx = center.X==0 ? 1 : -1;
            double x = (from.X-center.X)*sx;
            double dx = travel.X*sx;
            double depth = x+y-CornerDrop;
            double crossing = -dx-dy;
            if (crossing<=0 || depth < -GeometryTolerance || depth>crossing) continue;
            double time = Math.Max(0,depth/crossing);
            if (time>=fraction) continue;
            double across = x+dx*time;
            if (Math.Abs(across-y-dy*time)>CornerOpening)
                continue;
            fraction = time;
            outwardNormal = default;
            pocket = i;
        }
        return fraction<=1;
    }

    // A slow ball can stop on a pocket shelf beyond the main cushion line.
    // It must still clear the actual faces and stay short of the drop line.
    public bool OnPlayingSurface(V center)
    {
        if (center.Z!=0 || !double.IsFinite(center.X) || !double.IsFinite(center.Y)) return false;
        if (InsideRails(center)) return true;
        double x = Math.Min(center.X,Width-center.X);
        double y = Math.Min(center.Y,Height-center.Y);
        double corner = CornerOpening/Math.Sqrt(2);
        bool inCorner = x<=corner && y<=corner && x+y>=CornerDrop-GeometryTolerance;
        bool inSide = Math.Abs(center.X-Width/2)<=SideOpening/2 && y>=-.025 &&
            (center-PocketWell(center.Y<Height/2?1:4)).Length>=SideCapture-GeometryTolerance;
        if (!inCorner && !inSide && Math.Min(x,y)<Radius-GeometryTolerance) return false;
        foreach (var face in rails.Faces)
        {
            V delta=center-face.Start;
            double along=Math.Clamp(delta.Dot(face.Axis),0,face.Length);
            if ((delta-face.Axis*along).Length<Radius-GeometryTolerance) return false;
        }
        return true;
    }

    private static bool InsideRails(V p) => p.X>Radius && p.X<Width-Radius && p.Y>Radius && p.Y<Height-Radius;
}
