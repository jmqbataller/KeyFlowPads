using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace KeyFlowPads.App;

internal sealed partial class PlayerWindow
{
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr window,int id);
    [DllImport("winmm.dll")] private static extern uint midiInOpen(out IntPtr handle,uint id,IntPtr window,IntPtr instance,uint flags);
    [DllImport("winmm.dll")] private static extern uint midiInStart(IntPtr handle);
    [DllImport("winmm.dll")] private static extern uint midiInClose(IntPtr handle);
    [DllImport("winmm.dll")] private static extern uint midiInStop(IntPtr handle);
    [DllImport("oleaut32.dll",PreserveSig=false)]
    private static extern void GetActiveObject(ref Guid clsid, IntPtr reserved,[MarshalAs(UnmanagedType.IUnknown)] out object app);

    private IntPtr midi;
    private readonly TextBox obsPassword = new() { UseSystemPasswordChar=true, Width=175 };
    private readonly CheckBox followSlides = new() {Text="Follow PowerPoint slide numbers (open slideshow)",AutoSize=true};
    private readonly System.Windows.Forms.Timer slides = new() {Interval=500};
    private int lastSlide;
    private static readonly string[] Commands=["Stop all","Pause","Next","Previous","Prayer","Fade","Louder","Quieter",
        "FX 1","FX 2","FX 3","FX 4","FX 5","FX 6","FX 7","FX 8"];
    private static readonly Keys[] Defaults=[Keys.X,Keys.Space,Keys.Right,Keys.Left,Keys.P,Keys.F,Keys.Up,Keys.Down,
        Keys.D1,Keys.D2,Keys.D3,Keys.D4,Keys.D5,Keys.D6,Keys.D7,Keys.D8];

    private void BindKeys()
    {
        var failed=new List<string>();
        for(int i=0;i<Commands.Length;i++)UnregisterHotKey(Handle,100+i);
        for(int i=0;i<Commands.Length;i++)
        {
            Keys key=plan.KeysByAction.GetValueOrDefault(Commands[i],Defaults[i]);
            if(key!=Keys.None && !RegisterHotKey(Handle,100+i,0x4003,(uint)(key & Keys.KeyCode)))failed.Add(Commands[i]);
        }
        if(failed.Count>0)Report("Hotkeys unavailable: "+string.Join(", ",failed));
    }

    private bool HandleServiceMessage(Message msg)
    {
        if(msg.Msg==0x312 && msg.WParam.ToInt64() is >=100 and <116)
        { CommandAt((int)msg.WParam-100);return true; }
        if(msg.Msg==0x3C3 && midi!=IntPtr.Zero && msg.WParam==midi)
        {
            long data=msg.LParam.ToInt64();
            if((data&0xf0)==0x90 && (data&0x7f0000)!=0)CommandAt((int)((data>>8)&127)-60);
            return true;
        }
        return false;
    }

    private void CommandAt(int index)
    {
        if(closing && index!=0)return;
        switch(index)
        {
            case 0: ResetService(true);break;
            case 1: TogglePlayback();break;
            case 2: Step(1);break;
            case 3: Step(-1);break;
            case 4: Prayer();break;
            case 5: StopPlayback();break;
            case 6: volume.Value=Math.Min(100,volume.Value+5);break;
            case 7: volume.Value=Math.Max(0,volume.Value-5);break;
            case >=8 and <16: Effect(index-8);break;
        }
    }

    private void BuildDevices()
    {
        var row=Row();
        var command=new ComboBox { DataSource=Commands,DropDownStyle=ComboBoxStyle.DropDownList };
        var binding=new TextBox {ReadOnly=true,Width=120};
        void ShowBinding()
        {
            int i=command.SelectedIndex;
            if(i>=0)binding.Text=plan.KeysByAction.GetValueOrDefault(Commands[i],Defaults[i]).ToString();
        }
        command.SelectedIndexChanged+=(_,_)=>ShowBinding();
        binding.KeyDown+=(_,e)=>{
            e.SuppressKeyPress=true;
            if(e.KeyCode is Keys.ControlKey or Keys.Menu or Keys.ShiftKey)return;
            plan.KeysByAction[Commands[command.SelectedIndex]]=e.KeyCode==Keys.Delete?Keys.None:e.KeyCode;
            BindKeys(); ShowBinding(); SavePlan();
        };
        row.Controls.AddRange([command,Caption("Ctrl + Alt +"),binding,Btn("Reset keys",()=>{
            plan.KeysByAction.Clear();BindKeys();ShowBinding();SavePlan();
        })]);
        devices.Controls.AddRange([Caption("Global shortcuts • Stream Deck Hotkey • press Delete to unbind"),row]);
        ShowBinding();
        var input=Row();
        var port=new NumericUpDown { Width=55,Maximum=127 };
        input.Controls.AddRange([Caption("MIDI input #"),port,Btn("Connect",()=>{
            CloseMidi();
            if(midiInOpen(out midi,(uint)port.Value,Handle,IntPtr.Zero,0x10000)!=0 || midiInStart(midi)!=0)
            {CloseMidi();Report("MIDI device unavailable.");}
            else Report("MIDI connected.");
        }),Btn("Disconnect",CloseMidi)]);
        devices.Controls.AddRange([input,Caption("Notes 60–67: stop all, pause, next, previous, prayer, fade, +, −. 68–75: FX.")]);
        var obs=Row();
        obs.Controls.AddRange([Caption("OBS localhost:4455 • session password"),obsPassword]);
        devices.Controls.AddRange([obs,Caption("Set ObsScene per cue to change program scene. Blank leaves OBS alone.")]);
        var ppt=followSlides;
        ppt.CheckedChanged+=(_,_)=>{lastSlide=0;slides.Enabled=ppt.Checked;};
        slides.Tick+=(_,_)=>{
            try
            {
                Guid id=Type.GetTypeFromProgID("PowerPoint.Application",true)!.GUID;
                GetActiveObject(ref id,IntPtr.Zero,out object app);
                dynamic powerPoint=app;
                int slide=powerPoint.SlideShowWindows[1].View.Slide.SlideIndex;
                if(slide==lastSlide)return;
                lastSlide=slide;
                int index=plan.Cues.FindIndex(c=>c.PowerPointSlide==slide);
                if(index>=0)Fire(index);
            }
            catch(Exception){ppt.Checked=false;Report("Start the PowerPoint slideshow, then enable follow.");}
        };
        devices.Controls.Add(ppt);
    }

    private async Task SwitchScene(string scene)
    {
        using var socket=new ClientWebSocket();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var token=timeout.Token;
        await socket.ConnectAsync(new Uri("ws://127.0.0.1:4455"),token);
        async Task<JsonElement> ReadPacket()
        {
            byte[] data=new byte[65536];
            int at=0;
            while(at<data.Length)
            {
                var result=await socket.ReceiveAsync(new ArraySegment<byte>(data,at,data.Length-at),token);
                if(result.MessageType!=WebSocketMessageType.Text)throw new IOException("OBS connection closed");
                at+=result.Count;
                if(result.EndOfMessage)return JsonSerializer.Deserialize<JsonElement>(data.AsSpan(0,at));
            }
            throw new IOException("Oversized OBS packet");
        }
        Task Send(object packet)=>socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(packet)),
            WebSocketMessageType.Text,true,token);
        var hello=(await ReadPacket()).GetProperty("d");
        var identify=new Dictionary<string,object>{{"rpcVersion",1},{"eventSubscriptions",0}};
        if(hello.TryGetProperty("authentication",out var auth))
        {
            static string Hash(string value)=>Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
            identify["authentication"]=Hash(Hash(obsPassword.Text+auth.GetProperty("salt").GetString())+
                auth.GetProperty("challenge").GetString());
        }
        await Send(new{op=1,d=identify});
        if((await ReadPacket()).GetProperty("op").GetInt32()!=2)throw new IOException("OBS authentication failed");
        if(plan.Offline || running?.ObsScene!=scene || closing)return;
        await Send(new{op=6,d=new{requestType="SetCurrentProgramScene",requestId=Guid.NewGuid().ToString(),
            requestData=new{sceneName=scene}}});
        if(!(await ReadPacket()).GetProperty("d").GetProperty("requestStatus").GetProperty("result").GetBoolean())
            throw new IOException("OBS rejected the scene change");
    }

    private void CloseMidi()
    {
        if(midi==IntPtr.Zero)return;
        midiInStop(midi);midiInClose(midi);midi=IntPtr.Zero;
    }

    private void DisposeService()
    {
        cueVersion++;effectVersion++;
        if(IsHandleCreated)for(int i=0;i<Commands.Length;i++)UnregisterHotKey(Handle,100+i);
        slides.Dispose();CloseMidi();
        if(mixer!=null)SavePlan();
        desk?.Dispose();monitor?.Dispose();
    }
}
