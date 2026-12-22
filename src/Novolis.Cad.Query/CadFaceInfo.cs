using System.Numerics;

namespace Novolis.Cad.Query;

/// <summary>Named face sample an LLM or host can use for the next feature.</summary>
public readonly record struct CadFaceInfo(
    string Name,
    Vector3 Origin,
    Vector3 Normal,
    Vector3 Right,
    Vector3 Up,
    float Width,
    float Height);
