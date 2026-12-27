using System.Diagnostics;
using KeyFlowPads.Audio;

namespace KeyFlowPads.App;

internal sealed partial class PlayerWindow
{
    private readonly ServiceBus bus = new();
    private readonly PlayerButton deskButton;
    private ServicePlan plan = new();
    private bool liveLock, loadingCue, faulted, warmActive;
    private int cueVersion, effectVersion, position = -1;
    private Cue? running;
    private readonly Stopwatch clock = new();
    private bool HasService => running != null || loadingCue || bus.Effects.Source != null || bus.Pads.Source != null || bus.Tracks.Source != null;

    private void InitializeService()
    {
        if (File.Exists(ServicePlan.PathName))
        {
            try { plan = ServicePlan.Read(ServicePlan.PathName); }
            catch(Exception ex) { actionNotice = ex.Message; }
        }
        ApplyPlan();
    }

    private void ApplyPlan()
    {
        bus.Pads.Level = plan.Levels[0]/100f;
        bus.Tracks.Level = plan.Levels[1]/100f;
        bus.Effects.Level = plan.Levels[2]/100f;
        bus.FadeSeconds = plan.DuckTime;
        youtube.Enabled = !plan.Offline;
        if (plan.Offline) youtubeWindow?.Close();
        BindKeys();
    }

    private void SavePlan()
    {
        try { plan.Write(ServicePlan.PathName); }
        catch(Exception ex) { Report(ex.Message); }
    }

    private void Report(string text)
    {
        actionNotice = text;
        if (!deskStatus.IsDisposed) deskStatus.Text = text;
    }

    private void ResetService(bool panic)
    {
        cueVersion++; effectVersion++;
        clock.Reset();
        running = null;
        warmActive = loadingCue = false;
        bus.Clear(panic);
        if (mixer != null) mixer.CrossfadeSeconds = preferences.Crossfade;
        if (panic)
        {
            followSlides.Checked=false;
            CancelMusicSelection();
            mixer?.Panic();
            requestedPlay = false;
            musicPlaybackRequest = 0;
            youtubeWindow?.Close();
            Report("Stopped • local audio and in-app video");
        }
    }

    private bool ToggleService()
    {
        if (!HasService) return false;
        if (loadingCue) { ResetService(true); return true; }
        bus.Paused = !bus.Paused;
        if (bus.Paused)
        {
            clock.Stop();
            if (requestedPlay) mixer?.Pause();
            requestedPlay = false;
        }
        else
        {
            clock.Start();
            if (warmActive || selectedMusic==null && mixer?.Status.Transport is Transport.Paused or Transport.Pausing) StartKey(preferences.SoundingKey);
            else if (selectedMusic != null) StartMusic(selectedMusic);
        }
        return true;
    }

    private void Step(int delta)
    {
        int index = position < 0 ? 0 : position + delta;
        if (index >= 0 && index < plan.Cues.Count) Fire(index);
    }

    private async void Fire(int index, Cue? follow = null)
    {
        if (closing || openingSettings || mixer == null || index < 0 || index >= plan.Cues.Count) return;
        int version = ++cueVersion;
        loadingCue = true;
        CancelMusicSelection();
        try
        {
            var cue = follow ?? plan.Cues[index].Copy();
            cue.Validate();
            Report("Preparing " + cue.Name);
            float[]? audio = null;
            if (cue.Kind is CueKind.Track or CueKind.CustomPad)
            {
                var id = cue.Kind == CueKind.Track ? cue.File : plan.Pack[cue.Key];
                audio = await Task.Run(()=>SongTools.Process(SongTools.Load(musicLibrary.Prepare(id),
                    cue.ASeconds,cue.BSeconds),cue.Semitones,cue.TempoPercent,cue.Normalize));
            }
            else if (cue.Kind == CueKind.Pad && cue.Sound != Tone.Warm)
                audio = await Task.Run(()=>ServicePlan.Synth(cue.Key,cue.Sound));
            if (version != cueVersion || IsDisposed || closing) return;
            OpenOutput();
            if (output == null) throw new InvalidOperationException("Check audio device.");
            youtubeWindow?.Close();
            bus.Paused = false;
            bool keep = cue.Kind == CueKind.Track && cue.KeepPad;
            bool warm = cue.Kind == CueKind.Pad && cue.Sound == Tone.Warm;
            if (!keep || !warmActive)
            {
                selectedMusic = null;
                musicPlaybackRequest = 0;
                warmActive = warm;
                if (warm)
                {
                    mixer.CrossfadeSeconds = cue.FadeSeconds;
                    preferences.SelectedKey = (int)cue.Key;
                    if (!StartKey(preferences.SoundingKey)) throw new InvalidOperationException("Pad unavailable");
                }
                else { mixer.Stop(); requestedPlay = false; }
            }
            if (!keep) bus.Pads.Source = cue.Kind is CueKind.Pad or CueKind.CustomPad && audio != null
                ? new ServiceBus.Clip(audio,true,cue.FadeSeconds) : null;
            bus.Tracks.Source = cue.Kind == CueKind.Track
                ? new ServiceBus.Clip(audio!,cue.Loop,cue.FadeSeconds) : null;
            if (cue.Kind == CueKind.Silence) { effectVersion++; bus.Effects.Source = null; }
            volume.Value = cue.Volume;
            running = cue;
            position = index;
            clock.Restart();
            if (!list.IsDisposed && index < list.Items.Count) list.SelectedIndex = index;
            Report("Live • " + cue.Name);
            loadingCue=false;
            if (!plan.Offline && !string.IsNullOrWhiteSpace(cue.ObsScene))
                await SwitchScene(cue.ObsScene);
        }
        catch(Exception ex) { if (version == cueVersion) Report(ex.Message); }
        finally { if (version == cueVersion) loadingCue = false; }
    }

    private async void Effect(int slot)
    {
        if (!plan.Board.TryGetValue(slot,out var id) || openingSettings || closing) return;
        int version = ++effectVersion;
        try
        {
            float[] data = await Task.Run(()=>SongTools.Load(musicLibrary.Prepare(id)));
            if (version != effectVersion || IsDisposed || closing) return;
            OpenOutput();
            if (output == null) return;
            youtubeWindow?.Close();
            bus.Effects.Source = new ServiceBus.Clip(data,false,.025);
        }
        catch(Exception ex) { if (version==effectVersion) Report(ex.Message); }
    }

    private void ServiceTick()
    {
        if (output?.Error is { } fault)
        {
            if (!faulted) { ResetService(true); Report("Output lost • "+fault); }
            faulted = true;
        }
        else faulted = false;
        if (bus.Effects.Source?.Finished == true) bus.Effects.Source = null;
        string next = position+1 < plan.Cues.Count ? plan.Cues[position+1].Name : "End";
        string now = running == null ? requestedPlay ? selectedMusic?.Track.Title ?? PadLibrary.Key(preferences.SoundingKey) : "Standby"
            : running.Name + "  •  " + PadLibrary.Key(warmActive && running.Kind==CueKind.Pad ? preferences.SoundingKey : (int)running.Key);
        if (bus.Paused) now = "Paused • "+now;
        if (bus.Duck != 1) now += $"  ×{bus.Duck:P0}";
        nowPlaying.Text = now+"     →     "+next;
        if (monitor is { IsDisposed:false }) monitorText.Text = now + Environment.NewLine + "Next   " + next;
        if (running is not { } cue || loadingCue || bus.Paused) return;
        bool ended = cue.Kind == CueKind.Track && bus.Tracks.Source?.Finished == true;
        if (!ended && !(cue.AutoNext && cue.HoldSeconds>0 && clock.Elapsed.TotalSeconds>=cue.HoldSeconds)) return;
        running = null;
        clock.Stop();
        if (cue.AutoNext && position+1 < plan.Cues.Count) Step(1);
        else if (ended && cue.PadAtEnd) Fire(position,new Cue { Name="Follow pad", Key=cue.Key, Volume=cue.Volume, Sound=cue.Sound, FadeSeconds=cue.FadeSeconds });
        else if (ended) { bus.Tracks.Source=null; if (!cue.KeepPad) Report("Track ended"); }
    }
}
