# Novolis.Cad.Raylib

Windows prototype for deterministic still capture from a prepared CAD scene.
Use one disposable renderer on a dedicated thread in a standalone process.
Novolis.Raylib owns the hidden window and context. Silk.NET issues OpenGL commands
in that context. Readback is synchronous so the caller controls frame cadence.

Pass area lights in world coordinates. The renderer samples the shadow maps into
a low-frequency irradiance grid once per scene. This approximates diffuse bounce
and can leak through thin partitions. For interiors, callers may supply up to
16 ambient volumes in world coordinates. Their half extents set the size of
each region. These adjustments stay fixed when the camera moves. Call `Reload`
after changing scene geometry or lighting. Dispose only when the capture size
changes or the process is finished.

Set scale to 2 for supersampled edges. The output dimensions and RGBA buffer
size stay the same. CadVideo.Encode writes H.264 through FFmpeg on PATH. An
optional second encoder can receive a marked copy after the clean frame has
been submitted. The overlay receives bottom-up pixels and a segment-local
frame number. Use even output dimensions for 4:2:0 video. CadSegments.Join
requires identical stream settings and whole-second segments except at the
end. CadSegments.Verify uses ffprobe to decode and check cadence, dimensions
and frame count. Neither utility supplies a cache policy or a route.

CadStills.Render captures named PNG views in one batch. It uses a private
readback framebuffer so a 4K output does not require a 4K monitor. Supply
the directory containing the material textures and unique view names.
The scene uploads once; each view only changes the camera. GPU draws stay
sequential on that renderer. PNG encode of the previous view overlaps the
next draw. The same process reuses one renderer across batches of equal
size and reloads only when geometry, lights, volumes, or textures change.
Call `CadStills.Release` before a later movie capture opens its own context.

`CadRaylib.Render` is the file path for any `.cadjson`. It loads the document,
tessellates remaining roots once, reads sibling `<model-name>.cameras.json`
cameras, and writes one still per camera. Pass renderer config and an optional
output directory. Default quality is Standard. Default output is
`<model-name>-stills` beside the document.

`CadRaylib.RenderDocument` is the same path after the document is already loaded.
It tessellates remaining roots, including holes, welds, and fillets, translates
catalog finishes, lights the subject from document lamps or bounds-scaled
defaults, and writes named stills. When the document was opened from disk and
`<model-name>.cameras.json` lists cameras, those stills are used. Callers may
still pass named cameras or default view names. A missing sibling falls back
to `iso`, `front`, and `top`. An empty sibling camera list writes nothing. Documents that already contain spaces
get one bounce volume. `--preset` sizes match Cycles: Preview 768×432 through
Hero 3840×2160. Outputs up to 1920 px wide supersample at scale 2.
`CadRaylib.EncodeMove` writes an orbit, flyby, or walk MP4 through FFmpeg.

```csharp
CadRaylib.Render(@"D:\parts\plate.cadjson", RenderOptions.For(RenderPreset.Standard), @"D:\parts\plate-stills");
CadRaylib.RenderDocument(@"D:\parts\plate-stills", document, RenderPreset.Standard);
```

For textured display glass, set CadFinish.Surface to anti-glare-display.
This attenuates reflected light while retaining the texture's emission.
Decals and untextured geometry use the regular material response.
Look-atlas UVs stay in image space, matching CadPreview. Screen textures keep V-up coordinates. Atlas tiles skip mipmaps so neighbouring faces do not bleed.
The camera pass lifts the near plane from the closest solid, up to 8 m, so thin hull plate keeps depth precision on exterior views. Shadow maps stay on the 2 cm near plane.

`CadGpuRenderer.SetSkybox` uploads an equirectangular RGBA sky. Background pixels and glossy reflections sample that map. Callers that leave the skybox unset keep the document sky colour. `CadGpuRenderer.SetParticles` draws additive engine-glow sprites after the composite, depth-tested against the hull. `CadGpuRenderer.TryUpdatePose` moves already uploaded solids when only the stage pose changed. `CadCyclesResources.Transform` places a prepared model in stage world space, and `CadCyclesResources.Combine` merges several prepared models into one publication scene.

The camera-space position buffer uses 32-bit floats to avoid visible bands on broad curved surfaces. A CAD root tagged `smooth-shading` uses angle-weighted corner normals, preserving edges sharper than 35 degrees. The tag changes shading only; it does not smooth, repair, or alter the underlying mesh. Smooth-shaded surfaces use a larger shadow bias to reduce self-shadow artifacts, which can soften or detach very small contact shadows.
