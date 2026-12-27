using System.Diagnostics;
using Novolis.Cad.Query;

namespace Novolis.Cad.Raylib;

/// <summary>Offline frame-indexed capture. Blocking writes preserve every frame under encoder load.</summary>
public static class CadVideo
{
    /// <summary>Encode clean frames and optionally a second edition composited in-place after each clean frame.</summary>
    public static void Encode(CadGpuRenderer renderer,string output,int fps,int frames,
        Func<int,CadRenderView> camera,CancellationToken cancellation=default,
        string? annotated=null,Action<int,byte[]>? overlay=null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fps);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frames);
        if((annotated==null)!=(overlay==null))throw new ArgumentException("An overlay requires a second output");
        using var clean=new Encoder(renderer,output,fps);
        using var reference=annotated==null?null:new Encoder(renderer,annotated,fps);
        var pixels=new byte[checked(renderer.Width*renderer.Height*4)];
        for(int i=0;i<frames;i++)
        {
            cancellation.ThrowIfCancellationRequested();
            renderer.Draw(camera(i),pixels);
            clean.Write(pixels);
            if(reference==null)continue;
            overlay!(i,pixels);
            reference.Write(pixels);
        }
        clean.Finish();
        reference?.Finish();
    }

    sealed class Encoder:IDisposable
    {
        readonly string path,temp;
        readonly Process encoder;
        readonly Stream stream;
        public Encoder(CadGpuRenderer renderer,string output,int fps)
        {
            path=Path.GetFullPath(output);
            temp=path+"."+Guid.NewGuid().ToString("N")+".mp4";
            var info=new ProcessStartInfo("ffmpeg"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true};
            foreach(var arg in new[]{"-loglevel","error","-f","rawvideo","-pix_fmt","rgba","-s",$"{renderer.Width}x{renderer.Height}",
                "-framerate",fps.ToString(System.Globalization.CultureInfo.InvariantCulture),"-i","pipe:0","-vf","vflip",
                "-c:v","libx264","-preset","fast","-crf","16","-pix_fmt","yuv420p","-movflags","+faststart",temp})
                info.ArgumentList.Add(arg);
            encoder=Process.Start(info)??throw new IOException("Unable to start ffmpeg");
            stream=encoder.StandardInput.BaseStream;
        }
        public void Write(byte[] data)=>stream.Write(data);
        public void Finish()
        {
            stream.Close();
            encoder.WaitForExit();
            if(encoder.ExitCode!=0)throw new IOException($"ffmpeg exited with {encoder.ExitCode}");
            File.Move(temp,path,true);
        }
        public void Dispose()
        {
            if(!encoder.HasExited){encoder.Kill();encoder.WaitForExit();}
            stream.Dispose();
            encoder.Dispose();
            File.Delete(temp);
        }
    }
}
