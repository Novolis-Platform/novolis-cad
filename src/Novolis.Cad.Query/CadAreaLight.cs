using V = System.Numerics.Vector3;

namespace Novolis.Cad.Query;

public sealed record CadAreaLight(V Eye, V Target, double Watts, double Width, double Height, V Tint);
