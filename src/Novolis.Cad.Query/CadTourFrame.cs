using static System.MathF;
using V = System.Numerics.Vector3;

namespace Novolis.Cad.Query;

/// <summary>Y up, yaw from +Z toward +X, pitch up, angles in degrees.</summary>
public sealed record CadTourFrame(string Label, string Level, V Pos, float Yaw, float Pitch)
{
  public V Forward
  {
    get
    {
      float yaw = Yaw * PI / 180, pitch = Pitch * PI / 180;
      return new(Sin(yaw) * Cos(pitch), Sin(pitch), Cos(yaw) * Cos(pitch));
    }
  }
}
