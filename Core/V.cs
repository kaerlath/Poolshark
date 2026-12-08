namespace Poolshark.Core;

public readonly record struct V(double X, double Y, double Z = 0)
{
    public static V operator +(V a, V b) => new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
    public static V operator -(V a, V b) => new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    public static V operator *(V a, double k) => new(a.X*k,a.Y*k,a.Z*k);
    public double Dot(V b) => X*b.X+Y*b.Y+Z*b.Z;
    [System.Text.Json.Serialization.JsonIgnore] public double Length => Math.Sqrt(Dot(this));
    [System.Text.Json.Serialization.JsonIgnore] public V Unit => this * (Length is var l && l != 0 ? 1/l : 0);
    public V Cross(V b) => new(Y*b.Z-Z*b.Y,Z*b.X-X*b.Z,X*b.Y-Y*b.X);
    [System.Text.Json.Serialization.JsonIgnore] public V UpCross => new(-Y,X);
    [System.Text.Json.Serialization.JsonIgnore] public V XY => new(X,Y);
    public V Rotate(double a) => new(X*Math.Cos(a)-Y*Math.Sin(a),X*Math.Sin(a)+Y*Math.Cos(a),Z);
    [System.Text.Json.Serialization.JsonIgnore] public V Round32 => new((float)X,(float)Y,(float)Z);
}
