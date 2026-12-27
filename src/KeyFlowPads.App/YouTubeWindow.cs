using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace KeyFlowPads.App;

internal sealed class YouTubeWindow : Form
{
    private readonly WebView2 player = new() { Dock = DockStyle.Fill };
    private readonly TextBox query;
    private readonly Label status;
    private readonly CheckBox blockAds;
    private readonly Action onAudioStarted;
    private YouTubeAdBlocker? adBlocker;
    private Task? initialize;
    private Uri? lastPage;
    private int searchVersion;
    private bool active;
    private readonly string? bravePath = BravePlayer.Detect();
    private readonly CheckBox braveMode = new() { Text = "Brave Player", Dock = DockStyle.Left, Width = 125, Padding = new Padding(8,0,0,0) };
    private readonly Panel dock = new() { Dock = DockStyle.Fill, BackColor = Theme.Background };
    private readonly Label prompt = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Muted };
    private CancellationTokenSource? opening;
    private BravePlayer? brave;
    private readonly FlowLayoutPanel recovery = new() { AutoSize = true, Visible = false, WrapContents = false };
    private bool? pinnedBeforePopOut;
    internal BravePlayer? CurrentBrave => brave;

    private readonly CheckBox music = new() { Text = "Music", Dock = DockStyle.Left, Width = 74 };

    internal YouTubeWindow(Theme theme, Action onAudioStarted, bool blockAdsByDefault, Action<bool> onBlockAdsChanged)
    {
        this.onAudioStarted = onAudioStarted;
        Text = "KeyFlow Pads · YouTube";
        Icon = theme.Icon;
        Font = new Font("Segoe UI", 9.5f);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        ClientSize = new Size(636, 502);
        MinimumSize = new Size(620, 445);

        var top = new Panel { Dock = DockStyle.Top, Height = 50 };
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 31 };
        blockAds = new CheckBox
        {
            Text = "Filter + mute ads", AccessibleName = "Filter and mute detected YouTube ads", Checked = blockAdsByDefault,
            Dock = DockStyle.Left, Width = 155, Padding = new Padding(12, 0, 0, 0), ForeColor = Theme.Text
        };
        blockAds.CheckedChanged += async (_, _) =>
        {
            onBlockAdsChanged(blockAds.Checked);
            if (adBlocker is { } blocker)
            {
                blocker.Enabled = blockAds.Checked;
                await blocker.ApplyPageAsync();
            }
        };
        status = new Label
        {
            ForeColor = Theme.Muted, AutoEllipsis = true, Dock = DockStyle.Fill,
            Padding = new Padding(12, 0, 12, 0), TextAlign = ContentAlignment.MiddleLeft,
            Text = "Keep the player visible. Minimize to stop."
        };
        footer.Controls.Add(status);
        footer.Controls.Add(music);
        footer.Controls.Add(blockAds);
        query = new TextBox
        {
            PlaceholderText = "Paste a YouTube link or search by title",
            AccessibleName = "YouTube search",
            BackColor = Theme.Surface, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle,
            Bounds = new Rectangle(12, 15, 380, 25),
            Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right
        };
        top.Size = new Size(ClientSize.Width, 50);
        var search = new PlayerButton("Play / Find", ButtonKind.Plain, theme.Font(8.4f, true))
        {
            Bounds = new Rectangle(404, 10, 83, 31), Anchor = AnchorStyles.Right | AnchorStyles.Top
        };
        var browser = new PlayerButton("Open in browser", ButtonKind.Plain, theme.Font(8.4f, true))
        {
            Bounds = new Rectangle(493, 10, 131, 31), Anchor = AnchorStyles.Right | AnchorStyles.Top
        };
        top.Controls.AddRange([query, search, browser]);
        search.Click += async (_, _) => await Search();
        browser.Click += (_, _) => OpenBrowser();
        AcceptButton = search;
        var end = new Button { Text = "Stop", Dock = DockStyle.Right, Width = 62, FlatStyle = FlatStyle.Flat };
        end.Click += (_,_) => StopPlaying();
        footer.Controls.Add(end);
        footer.Controls.Add(braveMode);
        var show = new Button { Text = "Show Brave", AutoSize = true, FlatStyle = FlatStyle.Flat };
        var pop = new Button { Text = "Pop out", AutoSize = true, FlatStyle = FlatStyle.Flat };
        var fallback = new Button { Text = "Use WebView2", AutoSize = true, FlatStyle = FlatStyle.Flat };
        show.Click += (_,_) => brave?.Reveal();
        pop.Click += (_,_) =>
        {
            pinnedBeforePopOut ??= TopMost;
            brave?.PopOut();
            prompt.Text = "Brave is in a separate window.";
            show.Visible = pop.Visible = false;
        };
        fallback.Click += async (_,_) => { braveMode.Checked = false; await Search(); };
        recovery.Controls.AddRange([show, pop, fallback]);
        recovery.VisibleChanged += (_,_) => { if (recovery.Visible) show.Visible = pop.Visible = true; };
        dock.Controls.AddRange([recovery, prompt]);
        void CenterRecovery() => recovery.Location = new Point((dock.Width - recovery.Width)/2, dock.Height/2 + 24);
        dock.Resize += (_,_) => CenterRecovery();
        recovery.SizeChanged += (_,_) => CenterRecovery();
        Controls.AddRange([player, dock, footer, top]);
        braveMode.Enabled = bravePath != null;
        braveMode.CheckedChanged += (_,_) => { StopPlaying(); DescribeMode(); };
        braveMode.Checked = braveMode.Enabled;
        DescribeMode();
        player.Visible = false;
        if (braveMode.Checked) ClientSize = new Size(790, 570);
    }

    private void DescribeMode()
    {
        recovery.Visible = false;
        if (pinnedBeforePopOut is bool pinned) { TopMost = pinned; pinnedBeforePopOut = null; }
        string mode = braveMode.Checked ? "Brave Player" : "WebView2";
        Text = "KeyFlow Pads · " + mode;
        dock.Visible = true;
        blockAds.Visible = !braveMode.Checked;
        prompt.Text = mode + Environment.NewLine + Environment.NewLine +
            "Paste a song link and press Enter, or search and pick a result.";
        status.Text = braveMode.Checked ? "Brave Shields • separate session" :
            bravePath == null ? "Brave not found • using WebView2" : "WebView2 • minimize to stop";
    }

    private Uri SearchPage(string text) => BravePlayer.Destination(text, music.Checked);

    private async Task Search()
    {
        StopPlaying();
        int version = ++searchVersion;
        Uri address = SearchPage(query.Text);
        lastPage = address;
        if (braveMode.Checked && bravePath != null)
        {
            using var cancel = new CancellationTokenSource();
            opening = cancel;
            prompt.Text = "Opening Brave…";
            status.Text = "Starting Brave Player…";
            try
            {
                onAudioStarted();
                var session = await BravePlayer.Start(bravePath, address, this, dock, () =>
                {
                    brave = null;
                    if (!IsDisposed && !Disposing) DescribeMode();
                }, cancel.Token);
                if (cancel.IsCancellationRequested || IsDisposed || version != searchVersion)
                {
                    session.Dispose();
                    return;
                }
                brave = session;
                prompt.Text = "Can’t see your results? Bring Brave forward or switch players.";
                recovery.Visible = true;
                recovery.BringToFront();
                session.Reveal();
                status.Text = "Brave Shields • select Play if prompted";
            }
            catch (OperationCanceledException) { }
            catch (Exception) when (!IsDisposed && !cancel.IsCancellationRequested)
            {
                braveMode.Checked = false;
                status.Text = "Brave unavailable • press Enter for WebView2";
            }
            finally { if (opening == cancel) opening = null; }
            return;
        }
        status.Text = "Opening YouTube…";
        try
        {
            initialize ??= Configure();
            await initialize;
            if (IsDisposed || !active || searchVersion != version) return;
            player.CoreWebView2.IsMuted = false;
            dock.Visible = false;
            player.Visible = true;
            player.CoreWebView2.Navigate(address.AbsoluteUri);
        }
        catch (Exception)
        {
            initialize = null;
            if (!IsDisposed) status.Text = "YouTube could not open here. Use Open in browser.";
        }
    }

    private async Task Configure()
    {
        string path = Path.Combine(PlayerPreferences.DirectoryPath, "YouTube");
        var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: path);
        if (IsDisposed)
            return;
        await player.EnsureCoreWebView2Async(environment);
        if (IsDisposed)
            return;
        var web = player.CoreWebView2;
        var blocker = new YouTubeAdBlocker(web, blockAds.Checked);
        try
        {
            await blocker.AttachAsync();
            if (IsDisposed)
                return;
            blocker.Enabled = blockAds.Checked;
            adBlocker = blocker;
        }
        catch (Exception error) when (error is NotImplementedException or System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            if (IsDisposed)
                return;
            blockAds.Text = "Filter unavailable";
            blockAds.Enabled = false;
        }
        web.Settings.IsWebMessageEnabled = adBlocker != null;
        web.Settings.AreHostObjectsAllowed = false;
        web.Settings.AreDevToolsEnabled = false;
        web.Settings.IsStatusBarEnabled = false;
        web.Settings.AreDefaultScriptDialogsEnabled = false;
        web.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
        web.DownloadStarting += (_, args) => args.Cancel = true;
        web.NavigationStarting += (_, args) =>
        {
            if (args.Uri != "about:blank" && !IsYouTubePage(args.Uri))
            {
                args.Cancel = true;
                status.Text = "Use Open in browser to continue outside YouTube.";
            }
        };
        web.NavigationCompleted += (_, args) =>
        {
            if (!player.Visible || !active)
                return;
            if (args.IsSuccess && IsYouTubePage(web.Source))
            {
                if (new Uri(web.Source).Host.EndsWith("youtube.com", StringComparison.OrdinalIgnoreCase))
                    lastPage = new Uri(web.Source);
                status.Text = "Keep the player visible. Minimize to stop.";
            }
            else
                status.Text = "YouTube could not load here. Use Open in browser.";
        };
        web.NewWindowRequested += (_, args) =>
        {
            args.Handled = true;
            if (args.IsUserInitiated && IsYouTubePage(args.Uri))
                web.Navigate(args.Uri);
        };
        web.IsDocumentPlayingAudioChanged += (_, _) =>
        {
            if (active && player.Visible && web.IsDocumentPlayingAudio)
                onAudioStarted();
        };
    }

    private static bool IsYouTubePage(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == "https" &&
        uri.Host is "www.youtube.com" or "youtube.com" or "music.youtube.com" or "m.youtube.com" or "consent.youtube.com" or "consent.google.com";

    private void OpenBrowser()
    {
        var address = player.Visible && lastPage is not null ? lastPage : SearchPage(query.Text);
        StopPlaying();
        try { Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception) { status.Text = "Windows could not open the default browser."; }
    }

    private void StopPlaying()
    {
        searchVersion++;
        CloseBrave();
        dock.Visible = true;
        if (braveMode.Checked) DescribeMode();
        if (!IsDisposed && !Disposing && player.CoreWebView2 is { } web && player.Visible)
        {
            web.IsMuted = true;
            player.Visible = false;
            web.Navigate("about:blank");
            status.Text = "Playback stopped. Search again to reopen YouTube.";
        }
    }

    private void CloseBrave()
    {
        opening?.Cancel();
        opening = null;
        brave?.Dispose();
        brave = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) CloseBrave();
        base.Dispose(disposing);
    }

    protected override void OnActivated(EventArgs e)
    {
        active = true;
        if (pinnedBeforePopOut == null) brave?.Reveal();
        base.OnActivated(e);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState != FormWindowState.Minimized) return;
        active = false;
        StopPlaying();
    }
}
