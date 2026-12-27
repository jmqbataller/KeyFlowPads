using KeyFlowPads.Audio;

internal static partial class Checks
{
    private static void CheckService(PreparedMusic music)
    {
        var data=SongTools.Load(music,1,3);
        Assert(data.Length==176400,"A/B range is incorrect");
        Assert(SongTools.Analyze(data).Key==0,"Expected C tonic");
        var shifted=SongTools.Process(data,7,125,true);
        Assert(shifted.Length==141120 && shifted.All(float.IsFinite),"Tempo or pitch conversion failed");
        var bus=new ServiceBus { Master=1 };
        bus.Pads.Source=new ServiceBus.Clip(Enumerable.Repeat(.1f,8820).ToArray(),true,.02);
        bus.Tracks.Source=new ServiceBus.Clip(Enumerable.Repeat(.2f,8820).ToArray(),true,.02);
        float[] buffer=new float[17640];
        bus.Mix(buffer,0,buffer.Length,false);
        Assert(Math.Abs(buffer[^1]-.3f)<.001,"Independent mix failed");
        bus.Pads.Solo=true;
        Array.Clear(buffer);
        bus.Mix(buffer,0,buffer.Length,false);
        Assert(Math.Abs(buffer[^1]-.1f)<.001,"Solo failed");
        bus.Clear(true);
        Array.Clear(buffer);
        bus.Mix(buffer,0,buffer.Length,false);
        Assert(buffer.All(x=>x==0),"Emergency stop leaked a tail");
        Console.WriteLine("Service audio checks passed.");
    }
}
