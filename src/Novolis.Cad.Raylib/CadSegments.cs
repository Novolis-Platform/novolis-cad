using System.Diagnostics;
using System.Text.Json;

namespace Novolis.Cad.Raylib;

/// <summary>Join local independently encoded segments and verify the decoded stream.</summary>
public static class CadSegments
{
    /// <summary>Require the frame count, cadence and dimensions promised by the renderer.</summary>
    public static void Verify(string file,int width,int height,int fps,int count)
    {
        var info=new ProcessStartInfo("ffprobe"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
        foreach(var arg in new[]{"-v","error","-select_streams","v:0","-count_frames","-show_entries",
            "stream=width,height,avg_frame_rate,nb_read_frames,duration","-of","json",Path.GetFullPath(file)})
            info.ArgumentList.Add(arg);
        using var probe=Process.Start(info)??throw new IOException("ffprobe");
        using var result=JsonDocument.Parse(probe.StandardOutput.ReadToEnd());
        probe.WaitForExit();
        var stream=result.RootElement.GetProperty("streams")[0];
        if(probe.ExitCode!=0||stream.GetProperty("width").GetInt32()!=width||stream.GetProperty("height").GetInt32()!=height||
            stream.GetProperty("avg_frame_rate").GetString()!=$"{fps}/1"||
            stream.GetProperty("nb_read_frames").GetString()!=count.ToString(System.Globalization.CultureInfo.InvariantCulture))
            throw new InvalidDataException(file);
    }

    /// <summary>Use integral-second segments except for the last segment to avoid rounding at boundaries.</summary>
    public static void Join(string output,IEnumerable<string> parts)
    {
        var list=Path.GetTempFileName();
        var temp=output+"."+Guid.NewGuid().ToString("N")+".mp4";
        try
        {
            File.WriteAllLines(list,parts.Select(path=>"file '"+Path.GetFullPath(path).Replace('\\','/').Replace("'","'\\''")+"'"));
            var info=new ProcessStartInfo("ffmpeg"){UseShellExecute=false,CreateNoWindow=true};
            foreach(var arg in new[]{"-loglevel","error","-f","concat","-safe","0","-i",list,"-c","copy","-movflags","+faststart",temp})
                info.ArgumentList.Add(arg);
            using var process=Process.Start(info)??throw new IOException("ffmpeg");
            process.WaitForExit();
            if(process.ExitCode!=0)throw new IOException("Video concat failed");
            File.Move(temp,output,true);
        }
        finally { File.Delete(list); File.Delete(temp); }
    }
}
