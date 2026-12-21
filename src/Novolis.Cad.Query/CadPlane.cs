namespace Novolis.Cad.Query;

/// <summary>Novolis workplane. Ground is <see cref="Xz"/> (+Y up).</summary>
public enum CadPlane
{
    /// <summary>Ground plane: U = +X, V = +Z, normal = +Y.</summary>
    Xz,

    /// <summary>U = +Y, V = +Z, normal = +X.</summary>
    Yz,

    /// <summary>U = +X, V = +Y, normal = +Z.</summary>
    Yx,
}
