using System.IO.Compression;
using KeyFlowPads.Audio;

namespace KeyFlowPads.App;

internal sealed partial class PlayerWindow
{
    private void BuildPresets()
    {
        presets.Controls.Clear();
        var offline=new CheckBox { Text="Offline • disable YouTube and OBS",Checked=plan.Offline,AutoSize=true };
        offline.CheckedChanged+=(_,_)=>{plan.Offline=offline.Checked;ApplyPlan();SavePlan();};
        var row=Row();
        row.Controls.AddRange([Btn("Save template",()=>ExportPlan(false)),Btn("Backup ZIP",()=>ExportPlan(true)),
            Btn("Load template / restore",RestorePlan)]);
        presets.Controls.AddRange([offline,row,Caption("Templates reference local tracks. ZIP includes all library tracks and player settings."),
            Caption("Load a template, edit the service, then save under another name to duplicate it."),
            Caption("Restoring replaces the current plan. Existing tracks are kept. Verify the audio output.")]);
    }

    private async void ExportPlan(bool archive)
    {
        using var dialog=new SaveFileDialog {Filter=archive?"Service backup|*.zip":"Service template|*.json"};
        if(dialog.ShowDialog()!=DialogResult.OK)return;
        string temp=dialog.FileName+"."+Guid.NewGuid()+".tmp";
        try
        {
            SavePlan();
            var copy=ServicePlan.Read(ServicePlan.PathName);
            if(!archive)copy.Write(dialog.FileName);
            else
            {
                copy.Player=preferences.Copy();
                await Task.Run(()=>{
                    using var zip=ZipFile.Open(temp,ZipArchiveMode.Create);
                    using(var stream=zip.CreateEntry("service.json").Open())
                        System.Text.Json.JsonSerializer.Serialize(stream,copy);
                    foreach(var file in musicLibrary.List())
                    {
                        string id=file.Id.ToString("N");
                        foreach(string name in new[]{"track.json","audio.wav"})
                            zip.CreateEntryFromFile(Path.Combine(PlayerPreferences.DirectoryPath,"Music",id,name),
                                id+"/"+name,CompressionLevel.Fastest);
                    }
                });
                File.Move(temp,dialog.FileName,true);
            }
            Report("Saved "+dialog.FileName);
        }
        catch(Exception ex){Report(ex.Message);}
        finally {if(File.Exists(temp))File.Delete(temp);}
    }

    private async void RestorePlan()
    {
        using var dialog=new OpenFileDialog {Filter="KeyFlow service|*.json;*.zip"};
        if(dialog.ShowDialog()!=DialogResult.OK || MessageBox.Show(desk,"Replace the current plan and stop playback?",
            "Load service",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
        try
        {
            var restored=await Task.Run(()=>dialog.FileName.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)
                ? ReadBackup(dialog.FileName) : ServicePlan.Read(dialog.FileName));
            if(IsDisposed || liveLock || openingSettings)return;
            ResetService(true);
            followSlides.Checked=false;
            if(restored.Player is { } player)
            {
                player.Normalize();
                player.DeviceId=preferences.DeviceId;
                player.Location=preferences.Location;
                preferences=player; restored.Player=null;
                TopMost=preferences.AlwaysOnTop;
                UpdateControls();UpdateMixerSettings();LayoutPlayer();SavePreferences();
            }
            plan=restored;
            position=-1;
            ApplyPlan();Reload(0);RefreshTracks();BuildMixer();BuildPresets();
            Report("Service loaded. Check files and output before playing.");
        }
        catch(Exception ex){Report(ex.Message);}
    }

    private static ServicePlan ReadBackup(string path)
    {
        string root=Path.Combine(PlayerPreferences.DirectoryPath,"Music");
        string staging=Path.Combine(root,"restore-"+Guid.NewGuid());
        Directory.CreateDirectory(staging);
        try
        {
            using var zip=ZipFile.OpenRead(path);
            long total=0;
            foreach(var entry in zip.Entries)
            {
                string[] parts=entry.FullName.Split('/');
                if(entry.FullName!="service.json" && (parts.Length!=2 || !Guid.TryParseExact(parts[0],"N",out _) ||
                    parts[1] is not ("track.json" or "audio.wav")))throw new InvalidDataException("Unexpected backup entry");
                total+=entry.Length;
                if(total>16L*1024*1024*1024 || entry.Name!="audio.wav" && entry.Length>4*1024*1024)
                    throw new InvalidDataException("Backup too large");
                string output=Path.Combine(staging,entry.FullName);
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                entry.ExtractToFile(output);
            }
            var restored=ServicePlan.Read(Path.Combine(staging,"service.json"));
            var library=new MusicLibrary(staging);
            var folders=Directory.GetDirectories(staging);
            foreach(var folder in folders)library.Prepare(Guid.Parse(Path.GetFileName(folder)));
            foreach(var folder in folders)
            {
                string dest=Path.Combine(root,Path.GetFileName(folder));
                if(!Directory.Exists(dest))Directory.Move(folder,dest);
            }
            return restored;
        }
        finally {Directory.Delete(staging,true);}
    }
}
