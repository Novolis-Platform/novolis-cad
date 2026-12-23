using V = System.Numerics.Vector3;

namespace Novolis.Cad.Query;

public sealed record CadRenderView(string Name, V Eye, V Target, double LensMm, double FillWatts = 0);
