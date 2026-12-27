using KeyFlowPads.Audio;

namespace KeyFlowPads.App;

internal sealed partial class PlayerWindow
{
    private Form? desk, monitor;
    private readonly Label nowPlaying = new() { AutoSize=true, ForeColor=Color.Aquamarine };
    private readonly Label deskStatus = new() { AutoSize=true, MaximumSize=new Size(750,0) };
    private readonly Label monitorText = new() { Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter };
    private readonly ListBox list = new() { Width=380, Height=280, AllowDrop=true };
    private readonly PropertyGrid editor = new() { Width=350, Height=355, ToolbarVisible=false };
    private readonly ComboBox tracks = new() { Width=290,DropDownStyle=ComboBoxStyle.DropDownList,DisplayMember="Title" };
    private readonly FlowLayoutPanel board = Row();
    private readonly FlowLayoutPanel edit = Row();
    private readonly FlowLayoutPanel mixPanel = Row();
    private readonly FlowLayoutPanel devices = Row();
    private TrackBar? masterControl;
    private readonly FlowLayoutPanel presets = Row();
    private readonly FlowLayoutPanel setup = Row();

    private static FlowLayoutPanel Row() => new() { AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=false };
    private static Label Caption(string text) => new() { Text=text,AutoSize=true,Margin=new Padding(5,9,4,4) };
    private static Button Btn(string text, Action action)
    {
        var button = new Button { Text=text,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
            FlatStyle=FlatStyle.Flat,BackColor=Theme.Surface,ForeColor=Theme.Text,Padding=new Padding(5,2,5,2) };
        button.Click += (_,_)=>action();
        return button;
    }

    private void ShowDesk()
    {
        if (mixer != null) OpenDesk();
    }

    internal Form OpenDesk()
    {
        if (desk == null)
        {
            desk = new Form { Text="KeyFlow  /  Service desk",Icon=Icon,ClientSize=new Size(835,670),
                AutoScroll=true,BackColor=Theme.Background,ForeColor=Theme.Text,Font=new Font("Segoe UI",10),TopMost=TopMost };
            desk.FormClosing += (_,e)=>{ if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;desk.Hide();SavePlan();} };
            var root = Row();
            root.FlowDirection = FlowDirection.TopDown;
            root.Padding = new Padding(12);
            desk.Controls.Add(root);
            var panic = Btn("STOP ALL",()=>ResetService(true));
            panic.BackColor=Color.Firebrick;
            var locked = new CheckBox { Text="Live lock",AutoSize=true,Margin=new Padding(8,9,4,4) };
            locked.CheckedChanged += (_,_)=>{
                liveLock=locked.Checked;
                edit.Enabled=setup.Enabled=devices.Enabled=editor.Enabled=list.Enabled=presets.Enabled=!liveLock;
                settings.Enabled=profile.Enabled=importMusic.Enabled=musicLibraryButton.Enabled=volume.Enabled=!liveLock;
                youtube.Enabled=!liveLock && !plan.Offline;
                foreach(var b in pads) b.Enabled=!liveLock;
                if (!liveLock) UpdateControls();
            };
            var transport=Row();
            transport.Controls.AddRange([Btn("Previous",()=>Step(-1)),Btn("GO",()=>Fire(list.SelectedIndex)),
                Btn("Next",()=>Step(1)),Btn("Pause / Play",TogglePlayback),Btn("Fade",StopPlayback),panic,locked]);
            var quick = Row();
            quick.Controls.AddRange([Btn("Speaking",()=>bus.Duck=.4f),Btn("Prayer",Prayer),Btn("Altar",()=>bus.Duck=.55f),
                Btn("Full",()=>bus.Duck=1),Btn("Silence",()=>bus.Duck=0),Btn("Monitor",ShowMonitor),
                Btn("Check files",CheckFiles)]);
            var tabs = new TabControl { Width=787,Height=470 };
            void Tab(string title, params Control[] rows)
            {
                var page = new TabPage(title) { BackColor=Theme.Background,ForeColor=Theme.Text,AutoScroll=true };
                var column=Row();
                column.FlowDirection=FlowDirection.TopDown;
                column.Padding=new Padding(6);
                column.Controls.AddRange(rows);
                page.Controls.Add(column);
                tabs.TabPages.Add(page);
            }
            var left = Row();
            left.FlowDirection=FlowDirection.TopDown;
            list.SelectedIndexChanged += (_,_)=>editor.SelectedObject=list.SelectedItem;
            int drag=-1;
            list.MouseDown += (_,e)=>drag=list.IndexFromPoint(e.Location);
            list.MouseMove += (_,e)=>{
                if (e.Button==MouseButtons.Left && drag>=0 && list.IndexFromPoint(e.Location)!=drag)
                { int from=drag; drag=-1; list.DoDragDrop(from,DragDropEffects.Move); }
            };
            list.DragOver += (_,e)=>e.Effect=DragDropEffects.Move;
            list.DragDrop += (_,e)=>{
                int dest=list.IndexFromPoint(list.PointToClient(new Point(e.X,e.Y)));
                if (e.Data?.GetData(typeof(int)) is int from && dest>=0 && from<plan.Cues.Count && from>=0)
                {
                    var item=plan.Cues[from];
                    plan.Cues.RemoveAt(from); plan.Cues.Insert(dest,item);
                    Reload(dest);
                }
            };
            edit.Controls.AddRange([Btn("+ Pad",()=>AddCue(new Cue())),Btn("+ Track",()=>{
                if(tracks.SelectedItem is MusicTrack track) AddCue(new Cue {Name=track.Title,File=track.Id,Kind=CueKind.Track});
            }),Btn("Copy",()=>{if(list.SelectedItem is Cue c)AddCue(c.Copy());}),
                Btn("Remove",()=>{if(list.SelectedItem is Cue c){plan.Cues.Remove(c);Reload(0);}})]);
            editor.PropertyValueChanged += (_,_)=>Reload(list.SelectedIndex);
            setup.Controls.AddRange([tracks,Btn("Refresh",RefreshTracks),Btn("Import",ImportMusic),
                Btn("Analyze cue",AnalyzeCue),Btn("Map pack",MapPack)]);
            left.Controls.AddRange([list,edit,Caption("Drag cues to reorder • B = 0 plays to the end")]);
            var pair=Row(); pair.Controls.AddRange([left,editor]);
            Tab("Setlist",setup,pair);
            mixPanel.FlowDirection=FlowDirection.TopDown;
            board.FlowDirection=FlowDirection.TopDown;
            Tab("Mixer",mixPanel);
            Tab("Soundboard",Caption("Choose tracks in Setlist, then assign them below."),board);
            devices.FlowDirection=FlowDirection.TopDown;
            BuildDevices();
            Tab("Controls",devices);
            presets.FlowDirection=FlowDirection.TopDown;
            Tab("Service files",presets);
            root.Controls.AddRange([nowPlaying,transport,quick,tabs,deskStatus]);
            RefreshTracks(); Reload(0); BuildMixer(); BuildPresets();
        }
        desk.Show(); desk.Activate();
        return desk;
    }

    private void Prayer() => bus.Duck=bus.Duck==1 ? plan.Prayer/100f : 1;
    private void ShowMonitor()
    {
        if (monitor == null)
        {
            monitor = new Form { Text="Team monitor", BackColor=Color.Black,ForeColor=Color.White,
                ClientSize=new Size(850,400),Font=new Font("Segoe UI",30) };
            monitor.Controls.Add(monitorText);
            monitor.FormClosing += (_,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;monitor.Hide();}};
            var screen=Screen.AllScreens.FirstOrDefault(s=>s!=Screen.FromControl(this));
            if(screen!=null){ monitor.StartPosition=FormStartPosition.Manual; monitor.Bounds=screen.WorkingArea; }
        }
        monitor.Show();
    }

    private void AddCue(Cue cue) { plan.Cues.Add(cue);Reload(plan.Cues.Count-1); }
    private void Reload(int selected)
    {
        list.Items.Clear();
        foreach(var cue in plan.Cues) list.Items.Add(cue);
        list.SelectedIndex=Math.Min(list.Items.Count-1,selected);
        if (running==null) position=-1;
        SavePlan();
    }

    private void RefreshTracks()
    {
        try
        {
            var files=musicLibrary.List();
            tracks.DataSource=files.ToList();
            board.Controls.Clear();
            for(int i=0;i<8;i++)
            {
                int slot=i;
                var line=Row();
                var file=files.FirstOrDefault(t=>t.Id==plan.Board.GetValueOrDefault(slot));
                line.Controls.AddRange([Btn("Assign",()=>{
                    if(!liveLock && tracks.SelectedItem is MusicTrack track)
                    { plan.Board[slot]=track.Id; SavePlan(); RefreshTracks(); }
                }),Btn($"FX {slot+1}   •   {file?.Title ?? "Empty"}",()=>Effect(slot))]);
                board.Controls.Add(line);
            }
        }
        catch(Exception ex){Report(ex.Message);}
    }

    private async void AnalyzeCue()
    {
        if(list.SelectedItem is not Cue {Kind:CueKind.Track} cue) {Report("Select a track cue.");return;}
        try
        {
            Report("Analyzing…");
            var result=await Task.Run(()=>SongTools.Analyze(SongTools.Load(musicLibrary.Prepare(cue.File))));
            if(IsDisposed || liveLock || !plan.Cues.Contains(cue)) return;
            if(result.Key<0){Report("No clear pitch detected.");return;}
            cue.Key=(Pitch)((result.Key+cue.Semitones+12)%12);
            Reload(list.SelectedIndex);
            Report($"Suggested pad {PadLibrary.Key((int)cue.Key)} {(result.Minor?"minor":"major")} • about {result.Bpm*cue.TempoPercent/100} BPM. Verify by ear.");
        }
        catch(Exception ex){Report(ex.Message);}
    }

    private async void MapPack()
    {
        using var dialog=new OpenFileDialog {Multiselect=true,Title="Select files named C.wav, C#.mp3, D.wav etc.",Filter="Audio|*.wav;*.mp3;*.flac;*.m4a"};
        if(dialog.ShowDialog()!=DialogResult.OK)return;
        try
        {
            var pack=new Dictionary<Pitch,Guid>();
            foreach(string path in dialog.FileNames)
            {
                int k=Array.FindIndex(Enumerable.Range(0,12).Select(PadLibrary.Key).ToArray(),
                    name=>name.Equals(Path.GetFileNameWithoutExtension(path),StringComparison.OrdinalIgnoreCase));
                if(k>=0) pack[(Pitch)k]=(await Task.Run(()=>musicLibrary.Import(path))).Id;
            }
            if(pack.Count==0 || liveLock){Report("No pack applied.");return;}
            plan.Pack=pack; SavePlan(); RefreshTracks(); Report($"Mapped {pack.Count} keys. Choose CustomPad in Kind.");
        }
        catch(Exception ex){Report(ex.Message);}
    }

    private async void CheckFiles()
    {
        var missing=new List<string>();
        var ids=plan.Board.Values.Concat(plan.Pack.Values).ToList();
        foreach(var cue in plan.Cues)
        {
            try
            {
                cue.Validate();
                if(cue.Kind==CueKind.Track) ids.Add(cue.File);
                if(cue.Kind==CueKind.CustomPad) ids.Add(plan.Pack[cue.Key]);
                if(cue.Kind==CueKind.Pad && cue.Sound==Tone.Warm && library?.Error((int)cue.Key)!=null)missing.Add(cue.Name);
            }
            catch {missing.Add(cue.Name);}
        }
        await Task.Run(()=>{foreach(var id in ids.Distinct())try{musicLibrary.Prepare(id);}catch{missing.Add(id.ToString());}});
        Report(missing.Count==0?"All referenced files found.": "Check: "+string.Join(", ",missing));
    }

    private void BuildMixer()
    {
        mixPanel.Controls.Clear();
        ServiceBus.Lane[] lanes=[bus.Pads,bus.Tracks,bus.Effects];
        string[] names=["Pads","Tracks","Effects","Master"];
        for(int i=0;i<4;i++)
        {
            int n=i;
            var row=Row();
            var slider=new TrackBar { Minimum=0,Maximum=100,Width=260,Value=n==3?volume.Value:plan.Levels[n],TickFrequency=10 };
            var value=Caption(slider.Value+"%");
            slider.ValueChanged += (_,_)=>{
                value.Text=slider.Value+"%";
                if(n==3)volume.Value=slider.Value;
                else {plan.Levels[n]=slider.Value;lanes[n].Level=slider.Value/100f;}
            };
            if(n==3) masterControl=slider;
            row.Controls.AddRange([Caption(names[n]),slider,value]);
            if(n<3)
            {
                var mute=new CheckBox{Text="Mute",AutoSize=true,Checked=lanes[n].Mute};
                var solo=new CheckBox{Text="Solo",AutoSize=true,Checked=lanes[n].Solo};
                mute.CheckedChanged+=(_,_)=>lanes[n].Mute=mute.Checked;
                solo.CheckedChanged+=(_,_)=>lanes[n].Solo=solo.Checked;
                row.Controls.AddRange([mute,solo,Btn("Fade",()=>{
                    if(n==0 && requestedPlay && selectedMusic==null){mixer?.Stop();warmActive=requestedPlay=false;}
                    if(n==1 && selectedMusic!=null)StopPlayback();
                    lanes[n].Source=null;
                    if(n==1 && running?.Kind==CueKind.Track)running=null;
                })]);
            }
            mixPanel.Controls.Add(row);
        }
        var duck=Row();
        var amount=new NumericUpDown{Value=plan.Prayer,Width=60};
        var seconds=new NumericUpDown{Minimum=1,Maximum=5,Value=plan.DuckTime,Width=60};
        amount.ValueChanged+=(_,_)=>plan.Prayer=(int)amount.Value;
        seconds.ValueChanged+=(_,_)=>{plan.DuckTime=(int)seconds.Value;bus.FadeSeconds=plan.DuckTime;};
        duck.Controls.AddRange([Caption("Prayer % of master"),amount,Caption("Fade seconds"),seconds,
            Btn("Test left",()=>TestOutput(0)),Btn("Test right",()=>TestOutput(1))]);
        mixPanel.Controls.Add(duck);
        mixPanel.Controls.Add(Caption("Local audio only • WebView2 uses Windows audio separately."));
    }

    private void TestOutput(int side)
    {
        if(liveLock || HasService || requestedPlay || openingSettings)return;
        OpenOutput();
        if(output==null)return;
        var samples=new float[44100];
        for(int i=0;i<22050;i++)samples[i*2+side]=.1f*(float)Math.Sin(2*Math.PI*440*i/44100);
        bus.Effects.Source=new ServiceBus.Clip(samples,false,.05);
        Report(output.DeviceName);
    }
}
