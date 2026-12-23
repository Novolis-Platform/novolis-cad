using System.Diagnostics;
using System.Text.Json;
using V = System.Numerics.Vector3;

namespace Novolis.Cad.Query;

/// <summary>Batch Cycles stills from Y-up CAD geometry. One Blender process per scene.</summary>
public static class CadCycles
{
  public static void Render(string folder, IEnumerable<CadTourSolid> solids, Func<CadTourSolid, CadFinish> finish,
      IEnumerable<CadAreaLight> lights, IReadOnlyList<CadRenderView> views, int width, int height, int samples)
  {
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(samples);
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
    if (views.Count == 0 || views.Select(v => v.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != views.Count ||
    views.Any(v => string.IsNullOrWhiteSpace(v.Name) || v.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || v.Eye == v.Target || v.LensMm <= 0))
      throw new ArgumentException("Expected unique valid camera names and nondegenerate views.", nameof(views));
    folder = Directory.CreateDirectory(folder).FullName;
    static float[] XYZ(V v) => [v.X, v.Z, v.Y];
    var scene = new
    {
      width,
      height,
      samples,
      lights = lights.Select(l => new object[] { XYZ(l.Eye), XYZ(l.Target), l.Watts, l.Width, l.Height, new[] { l.Tint.X, l.Tint.Y, l.Tint.Z } }),
      views = views.Select(v => new object[] { v.Name, XYZ(v.Eye), XYZ(v.Target), v.LensMm, v.FillWatts }),
      objects = solids.Select(o => new { n = o.Name, v = o.Vertices.Select(XYZ), ix = o.Indices, rgb = (int)o.Color.X << 16 | (int)o.Color.Y << 8 | (int)o.Color.Z, material = finish(o) })
    };
    string input = Path.Combine(folder, Guid.NewGuid() + ".json");
    try
    {
      using (var stream = File.Create(input)) JsonSerializer.Serialize(stream, scene);
      const string windows = @"C:\Program Files\Blender Foundation\Blender 5.0\blender.exe";
      string executable = Environment.GetEnvironmentVariable("BLENDER_PATH") ?? (File.Exists(windows) ? windows : "blender");
      var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true };
      foreach (var arg in new[] { "-b", "--factory-startup", "--disable-autoexec", "--python-exit-code", "1", "--python-expr", Script, "--", input }) start.ArgumentList.Add(arg);
      using var process = Process.Start(start)!;
      process.WaitForExit();
      if (process.ExitCode != 0 || views.Any(v => !File.Exists(Path.Combine(folder, v.Name + ".png"))))
        throw new IOException("Cycles render failed");
    }
    finally { File.Delete(input); }
  }

  private const string Script = """
import bpy,json,sys,os
from mathutils import Vector
folder=os.path.dirname(sys.argv[-1])
with open(sys.argv[-1],encoding='utf8') as stream:data=json.load(stream)
bpy.ops.wm.read_factory_settings(use_empty=True)
s=bpy.context.scene
s.render.engine='CYCLES'
s.cycles.samples=data['samples']
s.render.use_persistent_data=True
s.cycles.max_bounces=5
s.cycles.use_denoising=True
prefs=bpy.context.preferences.addons['cycles'].preferences
try:
 prefs.compute_device_type='OPTIX'
 prefs.get_devices()
 if any(d.type=='OPTIX' for d in prefs.devices):
  for d in prefs.devices:d.use=d.type=='OPTIX'
  s.cycles.device='GPU'
except TypeError:pass
s.render.resolution_x=data['width']
s.render.resolution_y=data['height']
s.render.resolution_percentage=100
s.render.image_settings.file_format='PNG'
s.view_settings.view_transform='AgX'
s.view_settings.look='AgX - Medium High Contrast'
s.world=bpy.data.worlds.new('World')
s.world.color=(.04,.05,.06)
def link(obj):
 s.collection.objects.link(obj)
 return obj
materials={}
def paint(mesh,rgb,n,style):
 key=(rgb,style['Metallic'],style['Roughness'],style['Emission'])
 if not style['Texture'] and key in materials:
  mesh.materials.append(materials[key])
  return
 m=bpy.data.materials.new(n);m.use_nodes=True
 mesh.materials.append(m)
 bs=m.node_tree.nodes.get('Principled BSDF')
 color=[((rgb>>k&255)/255)**2.2 for k in (16,8,0)]+[1]
 bs.inputs['Base Color'].default_value=color
 bs.inputs['Metallic'].default_value=style['Metallic']
 bs.inputs['Roughness'].default_value=style['Roughness']
 bs.inputs['Emission Color'].default_value=color
 bs.inputs['Emission Strength'].default_value=style['Emission']
 if style['Texture']:
  t=m.node_tree.nodes.new('ShaderNodeTexImage')
  t.image=bpy.data.images.load(os.path.join(folder,style['Texture']),check_existing=True)
  uv=mesh.uv_layers.new()
  for loop in mesh.loops:uv.data[loop.index].uv=style['UV'][loop.vertex_index]
  for k in ('Emission Color','Base Color'):m.node_tree.links.new(t.outputs['Color'],bs.inputs[k])
  bs.inputs['Specular IOR Level'].default_value=.09
 else:materials[key]=m
for e in data.pop('objects'):
 n=e['n'];ix=e['ix'];style=e['material']
 mesh=bpy.data.meshes.new(n)
 mesh.from_pydata(e['v'],[],[ix[j:j+3][::-1] for j in range(0,len(ix),3)])
 o=link(bpy.data.objects.new(n,mesh))
 paint(mesh,e['rgb'],n,style)
 if style['Bevel']:
  mod=o.modifiers.new('Edge highlights','BEVEL')
  mod.width=style['Bevel']
  mod.segments=4
  mod.limit_method='ANGLE'
  o.modifiers.new('Normals','WEIGHTED_NORMAL')
for pos,target,watts,w,h,tint in data['lights']:
 name='Area'
 l=bpy.data.lights.new(name,'AREA')
 l.shape='RECTANGLE';l.size=w;l.size_y=h;l.energy=watts;l.color=tint
 o=link(bpy.data.objects.new(name,l));o.location=pos
 o.rotation_euler=(Vector(target)-Vector(pos)).to_track_quat('-Z','Y').to_euler()
cam=bpy.data.cameras.new('Review');s.camera=link(bpy.data.objects.new('Review',cam))
cam.clip_start=.025
cam.sensor_fit='HORIZONTAL'
cam.sensor_width=36
fill=bpy.data.lights.new('Fill','POINT')
fill.shadow_soft_size=.24
lamp=link(bpy.data.objects.new('Fill',fill))
for label,pos,aim,lens,watts in data['views']:
 lamp.location=pos
 fill.energy=watts
 cam.lens=lens
 s.camera.location=pos
 s.camera.rotation_euler=(Vector(aim)-Vector(pos)).to_track_quat('-Z','Y').to_euler()
 s.render.filepath=os.path.join(folder,label+'.png')
 bpy.ops.render.render(write_still=True)
""";
}
