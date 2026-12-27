# Novolis.Cad.Raylib

Windows prototype for deterministic still capture from a prepared CAD scene.
Use one disposable renderer on a dedicated thread in a standalone process.
Novolis.Raylib owns the hidden window and context. Silk.NET issues OpenGL commands
in that context. Readback is synchronous so the caller controls frame cadence.
