using System.Diagnostics;
using Novolis.Cad.Query;

namespace Novolis.Cad.Raylib;

/// <summary>Offline frame-indexed capture. Blocking writes preserve every sample under encoder load.</summary>
public static class CadVideo
{
    /// <summary>Renders exactly one camera pose for each output frame, with no real-time clock.</summary>
    public static void Encode(CadGpuRenderer renderer, string output, int fps, int frames,
        Func<int,CadRenderView> camera, CancellationToken cancellation=default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fps);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frames);
        var path=Path.GetFullPath(output);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".mp4";
        var info=new ProcessStartInfo("ffmpeg"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true};
        foreach(var arg in new[]{"-loglevel","error","-f","rawvideo","-pix_fmt","rgba","-s",$"{renderer.Width}x{renderer.Height}",
            "-framerate",fps.ToString(System.Globalization.CultureInfo.InvariantCulture),"-i","pipe:0","-vf","vflip",
            "-c:v","libx264","-preset","fast","-crf","16","-pix_fmt","yuv420p","-movflags","+faststart",temp})
            info.ArgumentList.Add(arg);
        var pixels=new byte[checked(renderer.Width*renderer.Height*4)];
        using var encoder=Process.Start(info)??throw new IOException("Unable to start ffmpeg");
        try
        {
            using(var stream=encoder.StandardInput.BaseStream)
                for(int i=0;i<frames;i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    renderer.Draw(camera(i),pixels);
                    stream.Write(pixels);
                }
            encoder.WaitForExit();
            if(encoder.ExitCode!=0)throw new IOException($"ffmpeg exited with {encoder.ExitCode}");
            File.Move(temp,path,true);
        }
        finally
        {
            if(!encoder.HasExited){encoder.Kill();encoder.WaitForExit();}
            File.Delete(temp);
        }
    }
}
