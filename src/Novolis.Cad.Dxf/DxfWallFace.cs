using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal readonly record struct WallFace(
    float Ax,
    float Az,
    float Bx,
    float Bz,
    float Len,
    float Tx,
    float Tz,
    float Nx,
    float Nz,
    float Mx,
    float Mz);