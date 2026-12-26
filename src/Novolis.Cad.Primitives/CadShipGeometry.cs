using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>Compatibility alias for <see cref="CadBoxGeometry"/>.</summary>
[Obsolete("Use CadBoxGeometry.")]
public static class CadShipGeometry
{
    /// <inheritdoc cref="CadBoxGeometry.TryGetBox"/>
    public static bool TryGetBox(CadEntity entity, out Vector3 center, out Vector3 halfExtents) =>
        CadBoxGeometry.TryGetBox(entity, out center, out halfExtents);
}
