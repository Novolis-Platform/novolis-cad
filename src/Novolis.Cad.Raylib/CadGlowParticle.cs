using V = System.Numerics.Vector3;

namespace Novolis.Cad.Raylib;

/// <summary>One additive glow sprite in the publication camera's space.</summary>
public readonly record struct CadGlowParticle(V Position, float Size, V Color, float Alpha);
