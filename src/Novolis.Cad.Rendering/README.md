# Novolis.Cad.Rendering

Headless Blender 5 Cycles workers for CAD stills and sequences. Set BLENDER_PATH to override the executable. The default uses OptiX when available and otherwise runs on CPU. Explicit Optix and Hybrid requests require an OptiX device.

## From Novolis.Cad.Query

```csharp
var options = RenderOptions.For(RenderPreset.Cinematic) with
{
    Workers = 1,
    CacheDirectory = "out/raw-frames"
};
CadCycles.Render(folder, solids, finish, lights, views, options);
```

`CadCyclesResources.Translate` is the document path: it reads the shape catalog and entity intensity, paints each solid from that material, and builds one Cycles area lamp per CAD lamp. `CadCycles.Render(folder, document, solids, views, options)` uses that translation.

The optional ready callback receives a frame name after atomic delivery. Different workers can invoke it concurrently and out of order. A callback may draw overlays on the delivered file. The raw cache stays unchanged. CadWalkthrough.Gif accepts a producer callback to overlap global palette generation with rendering and then encode the completed frames in numeric order.

| Preset | Pixels | Sample ceiling | Noise threshold | Bounces |
|---|---|---:|---:|---:|
| Preview | 768 x 432 | 6 | 0.100 | 5 |
| Interactive | 1280 x 720 | 12 | 0.075 | 5 |
| Standard | 1600 x 900 | 26 | 0.040 | 5 |
| Cinematic | 1920 x 1080 | 64 | 0.025 | 7 |
| Hero | 3840 x 2160 | 128 | 0.015 | 8 |

CadFinish retains the CAD base colour. Surface names, coating weight, sheen, grain spacing and bump relief are rendering metadata. Grain and relief use millimetres in a metre-scale scene. The procedural shader samples world position and Cycles uses a fixed seed. These settings do not provide motion-compensated denoising.

## Scheduling and recovery

Each worker loads one persistent scene and uses all enabled devices of the selected type. More workers consume more device memory. CadCycles.Benchmark compares one OptiX worker, two OptiX workers, CPU plus OptiX, and a repeat baseline. Each time includes scene serialization, Blender startup, rendering, output and shutdown.

To divide a batch between machines, run the same ordered views with Shards set to the machine count and distinct zero-based Shard values. Use separate output folders, identical textures and a shared CacheDirectory. Reissue the complete unsharded job to collect the images and render any missing frames. Scheduling is manual. No remote daemon or network service is required.

Each camera keeps only the solids in its expanded frustum that survive a coarse occlusion test, plus a 3.2 m halo for bounce light and the lights that reach that set. Hidden solids and lights stay out of that frame. Set `RenderOptions.Cull` to false to send the complete scene.

The cache fingerprints the embedded script, Blender build, render settings, backend, geometry, finishes, texture contents, lights and individual camera pose. Cache files have SHA-256 sidecars. A changed scene conservatively invalidates all views. Overlays and output names are excluded. Remove old cache files when space is needed. Camera and scene data must come from trusted sources.
