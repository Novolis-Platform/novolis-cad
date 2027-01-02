using System.Numerics;
using System.Runtime.InteropServices;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Raylib.Windowing;
using Silk.NET.OpenGL;
using SkiaSharp;
using V = System.Numerics.Vector3;

namespace Novolis.Cad.Raylib;

/// <summary>Soft-edged world-space box of indirect irradiance, in linear RGB.</summary>
public sealed record AmbientVolume(V Center,V Half,V Irradiance);

/// <summary>One hidden Raylib context and persistent triangle batches for a camera sequence.</summary>
public sealed unsafe class CadGpuRenderer : IDisposable
{
    [DllImport("opengl32.dll", CharSet=CharSet.Ansi, ExactSpelling=true)]
    static extern nint wglGetProcAddress(string name);
    [DllImport("opengl32.dll", ExactSpelling=true)]
    static extern nint wglGetCurrentDC();
    [DllImport("opengl32.dll", ExactSpelling=true)]
    static extern nint wglGetCurrentContext();
    [DllImport("opengl32.dll", ExactSpelling=true)]
    static extern bool wglMakeCurrent(nint hdc, nint hglrc);

    readonly GL gl;
    readonly int scale;
    readonly bool interactive;
    readonly int shadowSize;
    readonly uint resolve, readback;
    readonly nint library;
    readonly nint hdc;
    readonly nint hglrc;
    readonly int width, height;
    readonly uint geometry, composite, particles, framebuffer, array, buffer;
    readonly uint particleArray, particleBuffer;
    CadGlowParticle[] glow = [];
    readonly uint[] targets = new uint[5];
    readonly List<(uint texture,int first,uint count)> batches = [];
    CadAreaLight[] lights;
    CadTourSolid[] solids;
    CadCyclesResources scene;
    CadEnvironment environment;
    V sunEye,sunAxis,sunSide;
    int sunLayer=-1;
    int regions;
    uint skybox;
    bool useSkybox;
    bool disposed;
    bool ownsGate;
    bool lightingReady;
    static readonly object RaylibGate = new();
    // 2 cm near keeps cabin close-ups. 4 km far covers exterior heroes; alongside aims at 98 m.
    // Shadow maps keep that near plane. The camera pass raises near from the closest solid so
    // 8 mm hull plate does not z-fight at exterior distances.
    const float Near=0.02f, Far=4000f;
    static readonly float ClipA=(Far+Near)/(Far-Near);
    static readonly float ClipC=2f*Far*Near/(Far-Near);
    static readonly float DepthBias=(ClipA+1f)*0.5f;
    static readonly float DepthScale=ClipC*0.5f;

    /// <summary>Upload geometry and texture bindings once. Dimensions are output pixels. Interactive keeps the 48 strongest lamps and smaller shadow maps.</summary>
    public CadGpuRenderer(CadCyclesResources scene, IEnumerable<CadAreaLight> sources, string folder, int width, int height, IReadOnlyList<AmbientVolume>? volumes=null, int scale=1, bool interactive=false)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Requires WGL");
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if(scale is not (1 or 2))throw new ArgumentOutOfRangeException(nameof(scale));
        if(volumes?.Count>16)throw new ArgumentOutOfRangeException(nameof(volumes));
        this.scale=scale;
        this.interactive=interactive;
        shadowSize=interactive?192: width>=3840 ? 1024 : 384;
        this.width=width;
        this.height=height;
        this.scene=scene;
        environment=scene.Environment;
        lights=SelectLights(sources);
        solids=scene.Solids as CadTourSolid[]??scene.Solids.ToArray();
        PlaceSun();
        Monitor.Enter(RaylibGate);
        ownsGate=true;
        try
        {
            Window.SetConfigFlags(WindowStateFlags.Hidden);
            Window.Init(64,64,"CAD capture");
            if (!Window.IsReady()) throw new InvalidOperationException("Raylib context failed");
            hdc=wglGetCurrentDC();
            hglrc=wglGetCurrentContext();
            if(hdc==0||hglrc==0)throw new InvalidOperationException("Raylib GL context failed");
            library=NativeLibrary.Load("opengl32.dll");
            gl=GL.GetApi(name=>NativeLibrary.TryGetExport(library,name,out var p)?p:wglGetProcAddress(name));
            gl.Disable(EnableCap.CullFace);
            gl.Disable(EnableCap.Blend);
            gl.Viewport(0,0,(uint)width,(uint)height);
            geometry=Program(Shaders.Vertex,Shaders.Material);
            composite=Program(Shaders.Screen,Shaders.Composite);
            particles=Program(Shaders.ParticleVertex,Shaders.ParticleFragment);
            gl.UseProgram(geometry);
            gl.Uniform2(gl.GetUniformLocation(geometry,"clip"),ClipA,-ClipC);
            gl.UseProgram(composite);
            gl.Uniform2(gl.GetUniformLocation(composite,"depthClip"),DepthBias,DepthScale);
            ApplyVolumes(volumes);
            ApplyEnvironment();
            // The window manager may clamp even a hidden window to the desktop size.
            readback=gl.GenFramebuffer();
            gl.BindFramebuffer(FramebufferTarget.Framebuffer,readback);
            var output=gl.GenRenderbuffer();
            gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer,output);
            gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer,InternalFormat.Rgba8,(uint)width,(uint)height);
            gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer,FramebufferAttachment.ColorAttachment0,RenderbufferTarget.Renderbuffer,output);
            if(gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer)!=GLEnum.FramebufferComplete)
                throw new InvalidOperationException("Incomplete capture framebuffer");
            width*=scale;
            height*=scale;
            resolve=gl.GenFramebuffer();
            gl.BindFramebuffer(FramebufferTarget.Framebuffer,resolve);
            var rb=gl.GenRenderbuffer();
            gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer,rb);
            gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer,InternalFormat.Rgba8,(uint)width,(uint)height);
            gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer,FramebufferAttachment.ColorAttachment0,RenderbufferTarget.Renderbuffer,(uint)rb);
            uint resolveDepth=gl.GenRenderbuffer();
            gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer,resolveDepth);
            gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer,InternalFormat.DepthComponent24,(uint)width,(uint)height);
            gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer,FramebufferAttachment.DepthAttachment,RenderbufferTarget.Renderbuffer,resolveDepth);
            if(gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer)!=GLEnum.FramebufferComplete)
                throw new InvalidOperationException("Incomplete resolve framebuffer");
            framebuffer=gl.GenFramebuffer();
            gl.BindFramebuffer(FramebufferTarget.Framebuffer,framebuffer);
            var draws=new DrawBufferMode[5];
            for(int i=0;i<5;i++)
            {
                targets[i]=gl.GenTexture();
                gl.BindTexture(TextureTarget.Texture2D,targets[i]);
                gl.TexImage2D(TextureTarget.Texture2D,0,i==0?InternalFormat.Rgba32f:InternalFormat.Rgba16f,(uint)width,(uint)height,0,PixelFormat.Rgba,PixelType.Float,null);
                gl.TexParameter(TextureTarget.Texture2D,TextureParameterName.TextureMinFilter,(int)GLEnum.Nearest);
                gl.TexParameter(TextureTarget.Texture2D,TextureParameterName.TextureMagFilter,(int)GLEnum.Nearest);
                gl.FramebufferTexture2D(FramebufferTarget.Framebuffer,FramebufferAttachment.ColorAttachment0+i,TextureTarget.Texture2D,targets[i],0);
                draws[i]=DrawBufferMode.ColorAttachment0+i;
            }
            gl.DrawBuffers(draws);
            uint depth=gl.GenRenderbuffer();
            gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer,depth);
            gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer,InternalFormat.DepthComponent24,(uint)width,(uint)height);
            gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer,FramebufferAttachment.DepthAttachment,RenderbufferTarget.Renderbuffer,depth);
            if(gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer)!=GLEnum.FramebufferComplete)
                throw new InvalidOperationException("Incomplete framebuffer");
            array=gl.GenVertexArray();
            gl.BindVertexArray(array);
            buffer=gl.GenBuffer();
            gl.BindBuffer(BufferTargetARB.ArrayBuffer,buffer);
            particleArray=gl.GenVertexArray();
            particleBuffer=gl.GenBuffer();
            Upload(scene,folder);
            if(interactive)AllocateLightingPlaceholders();
            else
            {
                Bake();
                lightingReady=true;
            }
            Check();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    uint Program(string vertex,string fragment)
    {
        var program=gl.CreateProgram();
        foreach(var (type,source) in new[]{(ShaderType.VertexShader,vertex),(ShaderType.FragmentShader,fragment)})
        {
            var shader=gl.CreateShader(type);
            gl.ShaderSource(shader,source);
            gl.CompileShader(shader);
            gl.GetShader(shader,ShaderParameterName.CompileStatus,out int ok);
            if(ok==0)throw new InvalidDataException(gl.GetShaderInfoLog(shader));
            gl.AttachShader(program,shader);
            gl.DeleteShader(shader);
        }
        gl.LinkProgram(program);
        gl.GetProgram(program,ProgramPropertyARB.LinkStatus,out int linked);
        if(linked==0)throw new InvalidDataException(gl.GetProgramInfoLog(program));
        return program;
    }

    readonly record struct ReadyTexture(int Width,int Height,byte[] Pixels);

    static ReadyTexture DecodeTexture(string file)
    {
        using var image=SKBitmap.Decode(file)??throw new InvalidDataException(file);
        using var pixels=image.Copy(SKColorType.Rgba8888);
        return new(pixels.Width,pixels.Height,pixels.Bytes);
    }

    uint UploadTexture(ReadyTexture image,bool mipmaps,bool clamp)
    {
        var tex=gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2D,tex);
        fixed(byte* data=image.Pixels)
            gl.TexImage2D(TextureTarget.Texture2D,0,InternalFormat.Rgba8,(uint)image.Width,(uint)image.Height,0,PixelFormat.Rgba,PixelType.UnsignedByte,data);
        if(mipmaps)
        {
            gl.GenerateMipmap(TextureTarget.Texture2D);
            gl.TexParameter(TextureTarget.Texture2D,TextureParameterName.TextureMinFilter,(int)GLEnum.LinearMipmapLinear);
        }
        else
        {
            gl.TexParameter(TextureTarget.Texture2D,TextureParameterName.TextureMinFilter,(int)GLEnum.Linear);
            gl.TexParameter(TextureTarget.Texture2D,TextureParameterName.TextureMagFilter,(int)GLEnum.Linear);
        }
        if(clamp)
        {
            gl.TexParameter(TextureTarget.Texture2D,TextureParameterName.TextureWrapS,(int)GLEnum.ClampToEdge);
            gl.TexParameter(TextureTarget.Texture2D,TextureParameterName.TextureWrapT,(int)GLEnum.ClampToEdge);
        }
        return tex;
    }

    CadAreaLight[] SelectLights(IEnumerable<CadAreaLight> sources)
    {
        var chosen=sources.Where(l=>l.Watts>0).ToArray();
        if(interactive&&chosen.Length>48)
            chosen=chosen.OrderByDescending(l=>l.Watts).Take(48).ToArray();
        return chosen;
    }

    void PlaceSun()
    {
        var toward=environment.ResolveSunDirection();
        var (_,_,center,size)=CadStillRig.Bounds(solids.Length==0?[new CadTourSolid([V.Zero],[0],V.Zero,V.One,V.One,"",Guid.Empty)]:solids);
        sunEye=center+toward*MathF.Max(size*2.4f,6f);
        sunAxis=V.Normalize(center-sunEye);
        sunSide=Side(sunAxis);
        sunLayer=-1;
    }

    void ApplyEnvironment()
    {
        var sky=environment.ResolveSkyColor();
        gl.UseProgram(composite);
        gl.Uniform3(gl.GetUniformLocation(composite,"sunDir"),environment.ResolveSunDirection());
        gl.Uniform3(gl.GetUniformLocation(composite,"sunTint"),new V(1f,0.97f,0.92f));
        gl.Uniform3(gl.GetUniformLocation(composite,"skyColor"),sky);
        gl.Uniform1(gl.GetUniformLocation(composite,"sunWatts"),environment.SunIrradiance);
        gl.Uniform1(gl.GetUniformLocation(composite,"skyStrength"),environment.SkyStrength);
        gl.Uniform1(gl.GetUniformLocation(composite,"useSkybox"),useSkybox?1:0);
        gl.Uniform1(gl.GetUniformLocation(composite,"skybox"),5);
        gl.Uniform3(gl.GetUniformLocation(composite,"sunEye"),sunEye);
        gl.Uniform3(gl.GetUniformLocation(composite,"sunAxis"),sunAxis);
        gl.Uniform3(gl.GetUniformLocation(composite,"sunSide"),sunSide);
        gl.Uniform1(gl.GetUniformLocation(composite,"sunLayer"),sunLayer);
    }

    [StructLayout(LayoutKind.Sequential)]
    readonly record struct Vertex(V Position,V Normal,V Color,Vector2 UV,Vector4 Surface,Vector4 Lobe,Vector4 Film);

    void Upload(CadCyclesResources scene,string folder)
    {
        var verts=new List<Vertex>();
        var groups=scene.Solids.Select(s=>(s,f:scene.Finish(s))).GroupBy(x=>x.f.Texture).ToArray();
        var decoded=new Task<ReadyTexture?>[groups.Length];
        int next=0;
        void DecodeAhead(int until)
        {
            while(next<groups.Length&&next<until)
            {
                int i=next++;
                var key=groups[i].Key;
                decoded[i]=key==null
                    ?Task.FromResult<ReadyTexture?>(null)
                    :Task.Run(()=>(ReadyTexture?)DecodeTexture(Path.IsPathRooted(key)?key:Path.Combine(folder,key)));
            }
        }
        DecodeAhead(3);
        for(int g=0;g<groups.Length;g++)
        {
            DecodeAhead(g+4);
            var group=groups[g];
            int first=verts.Count;
            bool decal=group.Any(x=>x.f.Decal);
            var image=decoded[g].GetAwaiter().GetResult();
            uint texture=image is {} ready?UploadTexture(ready,!decal&&!interactive,decal):0;
            foreach(var (s,f) in group)
            {
                var smooth=s.Tags.Contains("smooth-shading",StringComparer.OrdinalIgnoreCase)
                    ? CadSmoothNormals.Calculate(s.Vertices,s.Indices,35f) : null;
                var roughness=smooth is null?(float)f.Roughness:-1f-(float)f.Roughness;
                var surface=new Vector4((float)f.Metallic,roughness,(float)f.Emission,texture==0?0:f.Decal?2:f.Surface=="anti-glare-display"?3:1);
                var lobe=new Vector4((float)f.Coat,(float)f.Sheen,(float)f.Transmission,(float)f.Alpha);
                var film=new Vector4((float)f.Ior,(float)f.Anisotropy,(float)f.GrainMm,(float)f.ReliefMm);
                for(int i=0;i<s.Indices.Length;i+=3)
                {
                    V a=s.Vertices[s.Indices[i]],b=s.Vertices[s.Indices[i+1]],c=s.Vertices[s.Indices[i+2]];
                    var cross=V.Cross(b-a,c-a);
                    if(cross.LengthSquared()<1e-18f)continue;
                    var n=V.Normalize(cross);
                    for(int j=0;j<3;j++)
                    {
                        int k=s.Indices[i+j];
                        var corner=f.UV==null?null:f.UV.Length==s.Indices.Length?f.UV[i+j]:f.UV[k];
                        // Screen UVs are V-up. Look-atlas UVs are already image-space, matching CadPreview.
                        Vector2 uv=corner==null?default:f.Decal?new(corner[0],corner[1]):new(corner[0],1-corner[1]);
                        verts.Add(new(s.Vertices[k],smooth?[i+j]??n,s.Color/255f,uv,surface,lobe,film));
                    }
                }
            }
            batches.Add((texture,first,(uint)(verts.Count-first)));
        }
        gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer,CollectionsMarshal.AsSpan(verts),BufferUsageARB.StaticDraw);
        uint index=0;
        int offset=0;
        foreach(int size in new[]{3,3,3,2,4,4,4})
        {
            gl.EnableVertexAttribArray(index);
            gl.VertexAttribPointer(index++,size,VertexAttribPointerType.Float,false,(uint)sizeof(Vertex),(void*)offset);
            offset+=size*sizeof(float);
        }
    }

    // One depth layer per fixed lamp. Rebuild when the scene pose changes.
    uint shadows,irradiance;
    static V Side(V axis)=>V.Normalize(V.Cross(MathF.Abs(axis.Y)>.96f?V.UnitZ:V.UnitY,axis));
    /// <summary>True after shadow maps and bounce lighting have been baked.</summary>
    public bool LightingReady=>lightingReady;

    /// <summary>Bake interactive shadows after the first visible frame.</summary>
    public void CompleteLighting()
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        if(lightingReady)return;
        Bake();
        lightingReady=true;
        Check();
    }

    void AllocateLightingPlaceholders()
    {
        BindContext();
        shadows=gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2DArray,shadows);
        gl.TexImage3D(TextureTarget.Texture2DArray,0,InternalFormat.DepthComponent24,(uint)shadowSize,(uint)shadowSize,(uint)System.Math.Max(1,lights.Length+1),0,PixelFormat.DepthComponent,PixelType.Float,null);
        gl.TexParameter(TextureTarget.Texture2DArray,TextureParameterName.TextureMinFilter,(int)GLEnum.Linear);
        gl.TexParameter(TextureTarget.Texture2DArray,TextureParameterName.TextureMagFilter,(int)GLEnum.Linear);
        gl.TexParameter(TextureTarget.Texture2DArray,TextureParameterName.TextureCompareMode,(int)GLEnum.CompareRefToTexture);
        irradiance=gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture3D,irradiance);
        gl.TexImage3D(TextureTarget.Texture3D,0,InternalFormat.Rgb16f,1,1,1,0,PixelFormat.Rgb,PixelType.Float,null);
        gl.TexParameter(TextureTarget.Texture3D,TextureParameterName.TextureMinFilter,(int)GLEnum.Linear);
        gl.TexParameter(TextureTarget.Texture3D,TextureParameterName.TextureMagFilter,(int)GLEnum.Linear);
        gl.UseProgram(composite);
        gl.Uniform3(gl.GetUniformLocation(composite,"gridOrigin"),V.Zero);
        gl.Uniform3(gl.GetUniformLocation(composite,"gridExtent"),V.One);
        gl.Uniform1(gl.GetUniformLocation(composite,"irradiance"),4);
        lightingReady=false;
    }

    void Bake()
    {
        BindContext();
        if(shadows!=0){gl.DeleteTexture(shadows);shadows=0;}
        if(irradiance!=0){gl.DeleteTexture(irradiance);irradiance=0;}
        gl.GetInteger(GetPName.MaxArrayTextureLayers,out int limit);
        if(limit<=0)throw new InvalidOperationException("Raylib GL context is not current");
        if(lights.Length+1>limit)throw new InvalidOperationException("Shadow array capacity exceeded");
        shadows=gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2DArray,shadows);
        gl.TexImage3D(TextureTarget.Texture2DArray,0,InternalFormat.DepthComponent24,(uint)shadowSize,(uint)shadowSize,(uint)System.Math.Max(1,lights.Length+1),0,PixelFormat.DepthComponent,PixelType.Float,null);
        gl.TexParameter(TextureTarget.Texture2DArray,TextureParameterName.TextureMinFilter,(int)GLEnum.Linear);
        gl.TexParameter(TextureTarget.Texture2DArray,TextureParameterName.TextureMagFilter,(int)GLEnum.Linear);
        gl.TexParameter(TextureTarget.Texture2DArray,TextureParameterName.TextureCompareMode,(int)GLEnum.CompareRefToTexture);
        var pass=gl.GenFramebuffer();
        gl.BindFramebuffer(FramebufferTarget.Framebuffer,pass);
        gl.DrawBuffer(DrawBufferMode.None);
        gl.ReadBuffer(ReadBufferMode.None);
        gl.Viewport(0,0,(uint)shadowSize,(uint)shadowSize);
        gl.Enable(EnableCap.DepthTest);
        var shader=Program(Shaders.Vertex,"#version 330 core\nvoid main(){}");
        gl.UseProgram(shader);
        gl.Uniform2(gl.GetUniformLocation(shader,"lens"),.23f,.23f);
        gl.Uniform2(gl.GetUniformLocation(shader,"clip"),ClipA,-ClipC);
        var emitters=solids.Where(s=>scene.Finish(s).Emission>0).Select(s=>s.Center);
        var grid=new RadianceGrid(lights.Select(x=>x.Eye).Concat(emitters).Append(sunEye));
        float[] distances=new float[shadowSize*shadowSize];
        for(int i=0;i<lights.Length;i++)
        {
            var l=lights[i];
            var axis=V.Normalize(l.Target-l.Eye);
            gl.FramebufferTextureLayer(FramebufferTarget.Framebuffer,FramebufferAttachment.DepthAttachment,shadows,0,i);
            gl.Clear(ClearBufferMask.DepthBufferBit);
            gl.Uniform3(gl.GetUniformLocation(shader,"eye"),l.Eye);
            gl.Uniform3(gl.GetUniformLocation(shader,"forwardDir"),axis);
            gl.Uniform3(gl.GetUniformLocation(shader,"rightDir"),Side(axis));
            gl.DrawArrays(PrimitiveType.Triangles,0,(uint)batches.Sum(b=>(int)b.count));
            fixed(float* values=distances)
                gl.ReadPixels(0,0,(uint)shadowSize,(uint)shadowSize,PixelFormat.DepthComponent,PixelType.Float,values);
            grid.Scatter(l.Eye,axis,Side(axis),l.Tint*(float)l.Watts,distances,shadowSize,DepthBias,DepthScale);
        }
        foreach(var solid in solids)
        {
            var finish=scene.Finish(solid);
            if(finish.Emission<=0)continue;
            var area=MathF.Max(0.01f,4f*solid.Half.X*solid.Half.Z);
            grid.Deposit(solid.Center,solid.Color/255f*(float)finish.Emission*area*18f);
        }
        sunLayer=lights.Length;
        gl.FramebufferTextureLayer(FramebufferTarget.Framebuffer,FramebufferAttachment.DepthAttachment,shadows,0,sunLayer);
        gl.Clear(ClearBufferMask.DepthBufferBit);
        gl.Uniform3(gl.GetUniformLocation(shader,"eye"),sunEye);
        gl.Uniform3(gl.GetUniformLocation(shader,"forwardDir"),sunAxis);
        gl.Uniform3(gl.GetUniformLocation(shader,"rightDir"),sunSide);
        gl.DrawArrays(PrimitiveType.Triangles,0,(uint)batches.Sum(b=>(int)b.count));
        ApplyEnvironment();
        irradiance=grid.Upload(gl,composite);
        gl.DeleteFramebuffer(pass);
        gl.DeleteProgram(shader);
        gl.Viewport(0,0,(uint)(width*scale),(uint)(height*scale));
        gl.Finish();
    }

    void Check()
    {
        var error=gl.GetError();
        if(error!=GLEnum.NoError)throw new InvalidOperationException(error.ToString());
    }

    /// <summary>Replace geometry, lights and bounce volumes without closing the Raylib context.</summary>
    public void Reload(CadCyclesResources scene, IEnumerable<CadAreaLight> sources, string folder, IReadOnlyList<AmbientVolume>? volumes=null)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        if(volumes?.Count>16)throw new ArgumentOutOfRangeException(nameof(volumes));
        BindContext();
        ReleaseScene();
        this.scene=scene;
        environment=scene.Environment;
        lights=SelectLights(sources);
        solids=scene.Solids as CadTourSolid[]??scene.Solids.ToArray();
        PlaceSun();
        ApplyVolumes(volumes);
        ApplyEnvironment();
        gl.BindVertexArray(array);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer,buffer);
        Upload(scene,folder);
        if(interactive)
        {
            AllocateLightingPlaceholders();
        }
        else
        {
            Bake();
            lightingReady=true;
        }
        Check();
    }

    /// <summary>Moves already uploaded solids when only the stage pose changed. Textures and the last bake stay in place.</summary>
    public bool TryUpdatePose(CadCyclesResources scene, IEnumerable<CadAreaLight> sources)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        ArgumentNullException.ThrowIfNull(scene);
        BindContext();
        var groups=scene.Solids.Select(s=>(s,f:scene.Finish(s))).GroupBy(x=>x.f.Texture).ToArray();
        if(groups.Length!=batches.Count)
            return false;

        this.scene=scene;
        environment=scene.Environment;
        lights=SelectLights(sources);
        solids=scene.Solids as CadTourSolid[]??scene.Solids.ToArray();
        PlaceSun();
        ApplyEnvironment();
        gl.BindVertexArray(array);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer,buffer);
        var verts=new List<Vertex>();
        var next=new List<(uint texture,int first,uint count)>(groups.Length);
        for(int g=0;g<groups.Length;g++)
        {
            var texture=batches[g].texture;
            int first=verts.Count;
            foreach(var (s,f) in groups[g])
            {
                var smooth=s.Tags.Contains("smooth-shading",StringComparer.OrdinalIgnoreCase)
                    ? CadSmoothNormals.Calculate(s.Vertices,s.Indices,35f) : null;
                var roughness=smooth is null?(float)f.Roughness:-1f-(float)f.Roughness;
                var surface=new Vector4((float)f.Metallic,roughness,(float)f.Emission,texture==0?0:f.Decal?2:f.Surface=="anti-glare-display"?3:1);
                var lobe=new Vector4((float)f.Coat,(float)f.Sheen,(float)f.Transmission,(float)f.Alpha);
                var film=new Vector4((float)f.Ior,(float)f.Anisotropy,(float)f.GrainMm,(float)f.ReliefMm);
                for(int i=0;i<s.Indices.Length;i+=3)
                {
                    V a=s.Vertices[s.Indices[i]],b=s.Vertices[s.Indices[i+1]],c=s.Vertices[s.Indices[i+2]];
                    var cross=V.Cross(b-a,c-a);
                    if(cross.LengthSquared()<1e-18f)continue;
                    var n=V.Normalize(cross);
                    for(int j=0;j<3;j++)
                    {
                        int k=s.Indices[i+j];
                        var corner=f.UV==null?null:f.UV.Length==s.Indices.Length?f.UV[i+j]:f.UV[k];
                        Vector2 uv=corner==null?default:f.Decal?new(corner[0],corner[1]):new(corner[0],1-corner[1]);
                        verts.Add(new(s.Vertices[k],smooth?[i+j]??n,s.Color/255f,uv,surface,lobe,film));
                    }
                }
            }

            next.Add((texture,first,(uint)(verts.Count-first)));
        }

        batches.Clear();
        batches.AddRange(next);
        gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer,CollectionsMarshal.AsSpan(verts),BufferUsageARB.StaticDraw);
        Check();
        return true;
    }

    void ApplyVolumes(IReadOnlyList<AmbientVolume>? volumes)
    {
        regions=volumes?.Count??0;
        gl.UseProgram(composite);
        gl.Uniform1(gl.GetUniformLocation(composite,"regions"),regions);
        for(int i=0;i<regions;i++)
        {
            var zone=volumes![i];
            gl.Uniform3(gl.GetUniformLocation(composite,$"mid[{i}]"),zone.Center);
            gl.Uniform3(gl.GetUniformLocation(composite,$"spanBox[{i}]"),zone.Half);
            gl.Uniform3(gl.GetUniformLocation(composite,$"bounce[{i}]"),zone.Irradiance);
        }
    }

    void ReleaseScene()
    {
        foreach(var (texture,_,_) in batches)
            if(texture!=0)gl.DeleteTexture(texture);
        batches.Clear();
        if(shadows!=0){gl.DeleteTexture(shadows);shadows=0;}
        if(irradiance!=0){gl.DeleteTexture(irradiance);irradiance=0;}
    }

    /// <summary>Replace the glow sprites drawn after the publication composite.</summary>
    public void SetParticles(IReadOnlyList<CadGlowParticle>? next)
    {
        glow=next is { Count: > 0 } ? next.ToArray() : [];
    }

    /// <summary>Upload an equirectangular skybox. Pass a zero-length span to restore the flat sky.</summary>
    public void SetSkybox(int width, int height, ReadOnlySpan<byte> rgba)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        BindContext();
        if(skybox!=0){gl.DeleteTexture(skybox);skybox=0;}
        useSkybox=false;
        if(rgba.Length==0)
        {
            ApplyEnvironment();
            return;
        }
        if(width<=0||height<=0||rgba.Length!=checked(width*height*4))
            throw new ArgumentException("Expected RGBA skybox pixels",nameof(rgba));
        skybox=UploadTexture(new ReadyTexture(width,height,rgba.ToArray()),mipmaps:true,clamp:false);
        gl.BindTexture(TextureTarget.Texture2D,skybox);
        gl.TexParameter(TextureTarget.Texture2D,TextureParameterName.TextureWrapS,(int)GLEnum.Repeat);
        gl.TexParameter(TextureTarget.Texture2D,TextureParameterName.TextureWrapT,(int)GLEnum.ClampToEdge);
        gl.TexParameter(TextureTarget.Texture2D,TextureParameterName.TextureMagFilter,(int)GLEnum.Linear);
        useSkybox=true;
        ApplyEnvironment();
    }

    /// <summary>Width in pixels.</summary>
    public int Width=>width;
    /// <summary>Height in pixels.</summary>
    public int Height=>height;

    /// <summary>Capture one complete frame in bottom-up RGBA order without dropping frames.</summary>
    public void Draw(CadRenderView view,Span<byte> pixels,bool enhanced=true)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        BindContext();
        if(pixels.Length!=checked(width*height*4))throw new ArgumentException("Expected RGBA buffer",nameof(pixels));
        var f=V.Normalize(view.Target-view.Eye);
        var worldUp=view.Up is { } authored && authored.LengthSquared()>1e-8f
            ? V.Normalize(authored)
            : MathF.Abs(f.Y)>.98f?V.UnitZ:V.UnitY;
        var r=V.Normalize(V.Cross(worldUp,f));
        var lensMm=view.FovDeg>1
            ?(float)Novolis.Cad.Primitives.CadCameraOptics.LensMmFromHorizontalFov(view.FovDeg)
            :(float)view.LensMm;
        if(!float.IsFinite(r.X)||lensMm<=0)throw new ArgumentException("Invalid view",nameof(view));
        gl.BindFramebuffer(FramebufferTarget.Framebuffer,framebuffer);
        gl.Viewport(0,0,(uint)(width*scale),(uint)(height*scale));
        gl.Enable(EnableCap.DepthTest);
        gl.ClearColor(0,0,0,0);
        gl.Clear(ClearBufferMask.ColorBufferBit|ClearBufferMask.DepthBufferBit);
        gl.UseProgram(geometry);
        gl.Uniform1(gl.GetUniformLocation(geometry,"paint"),0);
        gl.Uniform3(gl.GetUniformLocation(geometry,"eye"),view.Eye);
        gl.Uniform3(gl.GetUniformLocation(geometry,"forwardDir"),f);
        gl.Uniform3(gl.GetUniformLocation(geometry,"rightDir"),r);
        gl.Uniform2(gl.GetUniformLocation(geometry,"lens"),lensMm/18,lensMm*width/(18*height));
        float near=view.Near is > 0 ? (float)view.Near.Value : ViewNear(view.Eye);
        float far=view.Far is > 0 ? (float)view.Far.Value : Far;
        float clipA=(far+near)/(far-near), clipC=2f*far*near/(far-near);
        gl.Uniform2(gl.GetUniformLocation(geometry,"clip"),clipA,-clipC);
        gl.BindVertexArray(array);
        gl.ActiveTexture(TextureUnit.Texture0);
        foreach(var (texture,first,count) in batches)
        {
            gl.BindTexture(TextureTarget.Texture2D,texture);
            gl.DrawArrays(PrimitiveType.Triangles,first,count);
        }
        gl.BindFramebuffer(FramebufferTarget.Framebuffer,resolve);
        gl.Disable(EnableCap.DepthTest);
        gl.UseProgram(composite);
        for(int i=0;i<5;i++)
        {
            int unit=i<3?i:i+2;
            gl.ActiveTexture(TextureUnit.Texture0+unit);
            gl.BindTexture(TextureTarget.Texture2D,targets[i]);
            gl.Uniform1(gl.GetUniformLocation(composite,"layer"+i),unit);
        }
        gl.Uniform1(gl.GetUniformLocation(composite,"enhanced"),enhanced?1:0);
        gl.ActiveTexture(TextureUnit.Texture4);
        gl.BindTexture(TextureTarget.Texture3D,irradiance);
        gl.ActiveTexture(TextureUnit.Texture3);
        gl.BindTexture(TextureTarget.Texture2DArray,shadows);
        gl.ActiveTexture(TextureUnit.Texture5);
        gl.BindTexture(TextureTarget.Texture2D,skybox);
        gl.ActiveTexture(TextureUnit.Texture0);
        gl.Uniform1(gl.GetUniformLocation(composite,"depths"),3);
        gl.Uniform3(gl.GetUniformLocation(composite,"forwardDir"),f);
        gl.Uniform3(gl.GetUniformLocation(composite,"rightDir"),r);
        gl.Uniform2(gl.GetUniformLocation(composite,"lens"),lensMm/18,lensMm*width/(18*height));
        gl.Uniform3(gl.GetUniformLocation(composite,"eye"),view.Eye);
        int j=0;
        float Rank(int i)
        {
            var delta=lights[i].Eye-view.Eye;
            float ahead=System.Math.Clamp(V.Dot(delta,f),0,22);
            return ((delta-ahead*f).LengthSquared()+ahead*ahead*.06f+1)/MathF.Sqrt((float)lights[i].Watts);
        }
        var sorted=Enumerable.Range(0,lights.Length).OrderBy(Rank).Take(49).ToArray();
        float cutoff=sorted.Length==49?Rank(sorted[48]):float.PositiveInfinity;
        foreach(int id in sorted.Take(48))
        {
            var light=lights[id];
            gl.Uniform1(gl.GetUniformLocation(composite,$"layerId[{j}]"),(float)id);
            gl.Uniform3(gl.GetUniformLocation(composite,$"side[{j}]"),Side(V.Normalize(light.Target-light.Eye)));
            float weight=System.Math.Clamp(4*(1-Rank(id)/cutoff),0,1);
            var color=light.Tint*(float)light.Watts*weight;
            gl.Uniform3(gl.GetUniformLocation(composite,$"lamp[{j}]"),light.Eye-view.Eye);
            gl.Uniform3(gl.GetUniformLocation(composite,$"tint[{j}]"),color);
            gl.Uniform3(gl.GetUniformLocation(composite,$"axis[{j}]"),V.Normalize(light.Target-light.Eye));
            j++;
        }
        gl.Uniform1(gl.GetUniformLocation(composite,"count"),j);
        gl.Uniform3(gl.GetUniformLocation(composite,"sunEye"),sunEye-view.Eye);
        gl.Uniform1(gl.GetUniformLocation(composite,"sunLayer"),sunLayer);
        gl.DrawArrays(PrimitiveType.Triangles,0,3);
        DrawParticles(view,f,r,lensMm,near,far);
        gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer,readback);
        gl.BlitFramebuffer(0,0,width*scale,height*scale,0,0,width,height,ClearBufferMask.ColorBufferBit,BlitFramebufferFilter.Linear);
        gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer,readback);
        fixed(byte* p=pixels)gl.ReadPixels(0,0,(uint)width,(uint)height,PixelFormat.Rgba,PixelType.UnsignedByte,p);
        Check();
    }

    unsafe void DrawParticles(CadRenderView view,V forward,V right,float lensMm,float near,float far)
    {
        if(glow.Length==0)return;
        gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer,framebuffer);
        gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer,resolve);
        gl.BlitFramebuffer(0,0,width*scale,height*scale,0,0,width*scale,height*scale,ClearBufferMask.DepthBufferBit,BlitFramebufferFilter.Nearest);
        gl.BindFramebuffer(FramebufferTarget.Framebuffer,resolve);
        gl.Viewport(0,0,(uint)(width*scale),(uint)(height*scale));
        gl.Enable(EnableCap.DepthTest);
        gl.DepthMask(false);
        gl.Enable(EnableCap.Blend);
        gl.BlendFunc(BlendingFactor.SrcAlpha,BlendingFactor.One);
        gl.UseProgram(particles);
        gl.Uniform3(gl.GetUniformLocation(particles,"eye"),view.Eye);
        gl.Uniform3(gl.GetUniformLocation(particles,"forwardDir"),forward);
        gl.Uniform3(gl.GetUniformLocation(particles,"rightDir"),right);
        gl.Uniform2(gl.GetUniformLocation(particles,"lens"),lensMm/18,lensMm*width/(18*height));
        float clipA=(far+near)/(far-near), clipC=2f*far*near/(far-near);
        gl.Uniform2(gl.GetUniformLocation(particles,"clip"),clipA,-clipC);
        gl.BindVertexArray(particleArray);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer,particleBuffer);
        Span<float> corners=[-1,-1, 1,-1, 1,1, -1,-1, 1,1, -1,1];
        foreach(var sprite in glow)
        {
            float[] verts=new float[6*9];
            for(int i=0;i<6;i++)
            {
                int o=i*9;
                verts[o]=sprite.Position.X;
                verts[o+1]=sprite.Position.Y;
                verts[o+2]=sprite.Position.Z;
                verts[o+3]=corners[i*2];
                verts[o+4]=corners[i*2+1];
                verts[o+5]=sprite.Color.X;
                verts[o+6]=sprite.Color.Y;
                verts[o+7]=sprite.Color.Z;
                verts[o+8]=sprite.Alpha;
            }
            fixed(float* p=verts)
                gl.BufferData(BufferTargetARB.ArrayBuffer,(nuint)(verts.Length*sizeof(float)),p,BufferUsageARB.DynamicDraw);
            gl.EnableVertexAttribArray(0);
            gl.VertexAttribPointer(0,3,VertexAttribPointerType.Float,false,9*sizeof(float),null);
            gl.EnableVertexAttribArray(1);
            gl.VertexAttribPointer(1,2,VertexAttribPointerType.Float,false,9*sizeof(float),(void*)(3*sizeof(float)));
            gl.EnableVertexAttribArray(2);
            gl.VertexAttribPointer(2,4,VertexAttribPointerType.Float,false,9*sizeof(float),(void*)(5*sizeof(float)));
            gl.Uniform1(gl.GetUniformLocation(particles,"size"),sprite.Size);
            gl.DrawArrays(PrimitiveType.Triangles,0,6);
        }
        gl.DepthMask(true);
        gl.Disable(EnableCap.Blend);
        gl.Disable(EnableCap.DepthTest);
        gl.BindVertexArray(array);
    }

    float ViewNear(V eye)
    {
        float closest=float.MaxValue;
        foreach(var solid in solids)
        {
            var delta=V.Max(V.Abs(eye-solid.Center)-solid.Half,V.Zero);
            closest=MathF.Min(closest,delta.Length());
            if(closest<=Near)return Near;
        }
        if(!float.IsFinite(closest)||closest<=Near)return Near;
        float near=System.Math.Clamp(closest*0.2f,Near,8f);
        return MathF.Min(near,closest*0.5f);
    }

    /// <summary>Makes the hidden Raylib GL context current on this thread.</summary>
    public void BindContext()
    {
        if(hdc==0||hglrc==0)return;
        if(wglGetCurrentContext()==hglrc)return;
        if(!wglMakeCurrent(hdc,hglrc))
            throw new InvalidOperationException("Raylib GL context is busy on another thread.");
    }

    /// <summary>Releases the Raylib GL context so another still can bind it.</summary>
    public void ReleaseContext()
    {
        if(hglrc!=0 && wglGetCurrentContext()==hglrc)
            wglMakeCurrent(0,0);
    }

    /// <summary>Closing the owned context releases all of its GPU objects.</summary>
    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
        try
        {
            if(!Environment.HasShutdownStarted)
            {
                var ready=Window.IsReady();
                if(ready)
                {
                    try { BindContext(); }
                    catch (InvalidOperationException) { }
                }
                if(ready && gl!=null)
                {
                    ReleaseScene();
                    if(skybox!=0){gl.DeleteTexture(skybox);skybox=0;}
                    if(particleBuffer!=0)gl.DeleteBuffer(particleBuffer);
                    if(particleArray!=0)gl.DeleteVertexArray(particleArray);
                    if(particles!=0)gl.DeleteProgram(particles);
                }
                gl?.Dispose();
                if(ready)Window.Close();
                if(library!=0)NativeLibrary.Free(library);
            }
        }
        finally
        {
            if(ownsGate)
            {
                ownsGate=false;
                Monitor.Exit(RaylibGate);
            }
        }
    }
}
