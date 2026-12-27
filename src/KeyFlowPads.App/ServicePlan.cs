using System.ComponentModel;
using System.Text.Json;
using KeyFlowPads.Audio;

namespace KeyFlowPads.App;

internal enum CueKind { Pad, Track, Silence, CustomPad }
internal enum Pitch { C, Cs, D, Ds, E, F, Fs, G, Gs, A, As, B }
internal enum Tone { Warm, Air, Strings, Bells, Organ }

internal sealed class Cue
{
    public string Name { get; set; } = "Opening prayer";
    public CueKind Kind { get; set; }
    public Pitch Key { get; set; }
    public Tone Sound { get; set; }
    [Browsable(false)] public Guid File { get; set; }
    public int Volume { get; set; } = 65;
    public double FadeSeconds { get; set; } = 1;
    [Category("Track")] public bool KeepPad { get; set; }
    [Category("Track")] public double ASeconds { get; set; }
    [Category("Track")] public double BSeconds { get; set; }
    [Category("Track")] public bool Loop { get; set; }
    [Category("Track")] public int Semitones { get; set; }
    [Category("Track")] public int TempoPercent { get; set; } = 100;
    [Category("Track")] public bool Normalize { get; set; }
    [Category("Automation")] public bool AutoNext { get; set; }
    [Category("Automation")] public int HoldSeconds { get; set; }
    [Category("Automation")] public bool PadAtEnd { get; set; }
    [Category("Automation")] public string ObsScene { get; set; } = "";
    [Category("Automation")] public int PowerPointSlide { get; set; }
    internal Cue Copy() => (Cue)MemberwiseClone();
    internal void Validate()
    {
        if (!Enum.IsDefined(Kind) || !Enum.IsDefined(Key) || !Enum.IsDefined(Sound) ||
            Volume is <0 or >100 || TempoPercent is <50 or >200 || Semitones is <-12 or >12 ||
            FadeSeconds is <0.02 or >5 || HoldSeconds<0 || ASeconds<0 || BSeconds<0 ||
            (BSeconds!=0 && BSeconds<=ASeconds))
            throw new InvalidDataException("Check volume 0–100, fade 0.02–5 s, tempo 50–200%, pitch ±12 and A/B range.");
    }
    public override string ToString() => $"{Name}   ·   {Kind}   {PadLibrary.Key((int)Key)}   {Volume}%";
}

internal sealed class ServicePlan
{
    public PlayerPreferences? Player { get; set; }
    public List<Cue> Cues { get; set; } = [];
    public Dictionary<int,Guid> Board { get; set; } = [];
    public Dictionary<Pitch,Guid> Pack { get; set; } = [];
    public Dictionary<string,Keys> KeysByAction { get; set; } = new();
    public int Prayer { get; set; } = 25;
    public int DuckTime { get; set; } = 1;
    public bool Offline { get; set; }
    public int[] Levels { get; set; } = [100,100,70];
    internal static string PathName => Path.Combine(PlayerPreferences.DirectoryPath,"service.json");
    internal static ServicePlan Read(string path)
    {
        var plan = JsonSerializer.Deserialize<ServicePlan>(System.IO.File.ReadAllText(path)) ?? throw new InvalidDataException();
        if (plan.Cues == null || plan.Pack == null || plan.Board == null || plan.KeysByAction == null ||
            plan.Levels is not {Length:3} || plan.Levels.Any(x=>x<0 || x>100) ||
            plan.Prayer is <0 or >100 || plan.DuckTime is <1 or >5)
            throw new InvalidDataException("Invalid service plan");
        foreach(var cue in plan.Cues) cue.Validate();
        return plan;
    }
    internal void Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid() + ".tmp";
        System.IO.File.WriteAllText(temp, JsonSerializer.Serialize(this));
        System.IO.File.Move(temp,path,true);
    }

    internal static float[] Synth(Pitch pitch, Tone tone)
    {
        // Integral cycles over eight seconds give a periodic stereo texture.
        const int seconds=8, rate=PadLibrary.SampleRate;
        float[] data = new float[seconds*rate*2];
        double hz=130.8128*Math.Pow(2,(int)pitch/12d);
        double[] partials = tone switch {
            Tone.Air => [1,.2,.08,.03], Tone.Strings => [1,.65,.45,.23,.18,.1],
            Tone.Bells => [1,.1,.05,.4,.1,.2], _ => [1,.8,.06,.5] };
        for(int i=0;i<data.Length/2;i++)
        {
            double phase=2*Math.PI*i/(seconds*rate);
            for(int h=0;h<partials.Length;h++)
            {
                double cycles=Math.Round(hz*(h+1)*seconds);
                double amp=.23*partials[h]*(tone==Tone.Bells?.7+.3*Math.Cos(phase*(h+1)):1);
                data[i*2]+=(float)(amp*Math.Sin(phase*cycles));
                data[i*2+1]+=(float)(amp*Math.Sin(phase*cycles+.15*Math.Sin(phase*2)));
            }
        }
        return data;
    }
}
