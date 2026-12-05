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

internal readonly record struct WallHostMatch(
    CadEntity Wall,
    float Ax,
    float Az,
    float Tx,
    float Tz,
    float Nx,
    float Nz,
    float T0,
    float T1,
    float Thick,
    float Wlen,
    float Lateral);