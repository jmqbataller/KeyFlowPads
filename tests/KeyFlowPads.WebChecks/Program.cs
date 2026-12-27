using System.Diagnostics;
using System.Text;
using KeyFlowPads.App;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal static class Program
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(nint hwnd, int command);

    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        // Use a separate WebView2 profile and fake YouTube origin. The fixture makes no internet requests.
        var root = Directory.CreateTempSubdirectory("KeyFlowPads-web-test-");
        if (args.Contains("--brave"))
        {
            using var artwork = new Theme();
            using var host = new YouTubeWindow(artwork, () => {}, true, _ => {}) { TopMost=true };
            int result = 1;
            host.Shown += async (_,_) =>
            {
                try
                {
                    var bar = host.Controls.OfType<Panel>().Single(p=>p.Dock==DockStyle.Top);
                    bar.Controls.OfType<TextBox>().Single().Text = "angel glory to God";
                    host.AcceptButton!.PerformClick();
                    for (int i=0; i<220 && host.CurrentBrave==null; i++) await Task.Delay(100);
                    var session = host.CurrentBrave ?? throw new InvalidOperationException("No Brave session");
                    await Task.Delay(1500);
                    Assert(session.InFront(), "Brave is not visible at the center of the player.");
                    host.Location=new Point(35,20);
                    host.ClientSize=new Size(745,520);
                    host.Activate();
                    await Task.Delay(800);
                    Assert(session.Aligned() && session.InFront(), "Brave did not follow the host in front.");
                    ShowWindowAsync(session.BrowserHandle, 6);
                    await Task.Delay(1400);
                    Assert(session.InFront(), "Minimized Brave was not restored.");
                    var footer=host.Controls.OfType<Panel>().Single(p=>p.Dock==DockStyle.Bottom);
                    footer.Controls.OfType<Button>().Single(b=>b.Text=="Stop").PerformClick();
                    await Task.Delay(1800);
                    Assert(session.WindowClosed(), "Brave window was left open.");
                    Console.WriteLine("Visible search surface, tracking, minimize recovery and stop passed.");
                    result=0;
                }
                catch(Exception ex) { Console.Error.WriteLine(ex); }
                finally { host.Close(); }
            };
            Application.Run(host);
            root.Delete(true);
            return result;
        }
        if (args.Contains("--desk"))
        {
            AppContext.SetData("KeyFlow.TestDirectory",root.FullName);
            try
            {
                CheckPlayerShortcuts();
                CheckUrls();
                using var theme = new Theme();
                using var window = new PlayerWindow(theme, new PlayerPreferences());
                var desk = window.OpenDesk();
                static IEnumerable<Control> Walk(Control parent)
                {
                    foreach (Control child in parent.Controls)
                    {
                        yield return child;
                        foreach (var nested in Walk(child)) yield return nested;
                    }
                }
                var controls = Walk(desk).ToArray();
                Assert(controls.OfType<TabControl>().Single().TabCount==5,"Service tabs missing");
                controls.OfType<Button>().Single(b=>b.Text=="+ Pad").PerformClick();
                Assert(ServicePlan.Read(ServicePlan.PathName).Cues.Count==1,"Cue was not saved");
                controls.OfType<Button>().Single(b=>b.Text=="STOP ALL").PerformClick();
                Assert(controls.OfType<Label>().Any(l=>l.Text.StartsWith("Stopped")),"Panic button failed");
                Console.WriteLine("Service desk, persistent cue and emergency controls passed.");
                return 0;
            }
            finally { root.Delete(true); }
        }
        using var form = new Form { Opacity = 0, ShowInTaskbar = false, ClientSize = new Size(630, 480) };
        using var view = new WebView2 { Dock = DockStyle.Fill };
        using var timeout = new System.Windows.Forms.Timer { Interval = 30000 };
        int code = 1;
        timeout.Tick += (_, _) =>
        {
            Console.Error.WriteLine("Timed out waiting for the WebView2 checks.");
            form.Close();
        };
        form.Controls.Add(view);
        form.Shown += async (_, _) =>
        {
            timeout.Start();
            try
            {
                CheckPlayerShortcuts();
                CheckUrls();
                await CheckWebView(root, view);
                code = 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); }
            finally
            {
                timeout.Stop();
                form.Close();
            }
        };
        Application.Run(form);
        view.Dispose();
        try { root.Delete(recursive: true); }
        catch (IOException) { } // The WebView2 process may still be releasing its profile.
        return code;
    }

    private static void CheckPlayerShortcuts()
    {
        using var artwork = new Theme();
        foreach (bool compact in new[] { false, true })
        {
            using var player = new PlayerWindow(artwork, new PlayerPreferences { Compact = compact });
            var buttons = player.Controls.OfType<Button>().ToArray();
            var shortcuts = new[] { "Import Music", "Library", "YouTube" }
                .Select(label => buttons.Single(button => button.Text == label)).ToArray();
            var stop = buttons.Single(button => button.Text == "Stop");
            Assert(shortcuts.All(button => player.ClientRectangle.Contains(button.Bounds) &&
                button.Top > stop.Bottom && button.TabStop), "A media shortcut was missing from the main player layout.");
            Assert(shortcuts[0].Right < shortcuts[1].Left && shortcuts[1].Right < shortcuts[2].Left,
                "The media shortcuts overlap.");
        }
        Console.WriteLine("Main-window Import Music, Library, and YouTube buttons fit in standard and compact modes.");
    }

    private static void CheckUrls()
    {
        var song = BravePlayer.Destination("https://youtu.be/ABCDEFGHIJK?t=12&si=tracking", true);
        Assert(song.Host=="music.youtube.com" && song.AbsolutePath=="/watch" &&
            song.Query.Contains("autoplay=1") && song.Query.Contains("t=12") && !song.Query.Contains("tracking"), "Song routing");
        Assert(BravePlayer.Destination("a & b",false).AbsoluteUri.EndsWith("search_query=a%20%26%20b"),"Search escaping");
        Assert(!BravePlayer.Allowed(new Uri("https://youtube.com.example.org/")),"Invalid host accepted");
        var start = BravePlayer.LaunchInfo("brave.exe",song,"C:/path with spaces",new Rectangle(0,0,800,500));
        Assert(!start.UseShellExecute && start.ArgumentList.Contains("--app="+song.AbsoluteUri),"App mode launch");
        string[] ads =
        [
            "https://googleads.g.doubleclick.net/pagead/id",
            "https://music.youtube.com/pagead/mock",
            "https://www.youtube.com/pagead?request=1",
            "https://m.youtube.com/api/stats/ads",
            "https://adservice.google.com/"
        ];
        string[] playback =
        [
            "https://www.youtube.com/results?search_query=pagead",
            "https://music.youtube.com/search?q=test",
            "https://www.youtube.com/watch?v=test",
            "https://www.youtube.com/youtubei/v1/player",
            "https://r1.googlevideo.com/videoplayback",
            "https://i.ytimg.com/vi/test/default.jpg",
            "https://consent.youtube.com/",
            "https://www.youtube.com/pageadmin",
            "https://doubleclick.net.example.com/"
        ];
        Assert(ads.All(YouTubeAdBlocker.IsAdRequest), "An ad URL was allowed.");
        Assert(playback.All(url => !YouTubeAdBlocker.IsAdRequest(url)), "A playback, consent, search, or unrelated URL was blocked.");
    }

    private static async Task CheckWebView(DirectoryInfo root, WebView2 view)
    {
        const string fixture = """
            <!doctype html>
            <html lang="en"><head><link rel="icon" href="data:,"></head><body>
            <ytd-ad-slot-renderer id="ad">Sponsored listing</ytd-ad-slot-renderer>
            <div id="movie_player" class="ad-showing">
              <div class="html5-video-container"><video></video></div>
              <button disabled class="ytp-skip-ad-button" onclick="window.skipCount++">Skip Ad</button>
            </div>
            <script>window.skipCount = 0;</script>
            </body></html>
            """;

        var options = new CoreWebView2EnvironmentOptions("--proxy-server=127.0.0.1:1");
        var environment = await CoreWebView2Environment.CreateAsync(
            userDataFolder: Path.Combine(root.FullName, "profile"), options: options);
        await view.EnsureCoreWebView2Async(environment);
        CoreWebView2 web = view.CoreWebView2;
        var blocker = new YouTubeAdBlocker(web, enabled: true);
        await blocker.AttachAsync();
        foreach (string file in new[] { "index.html", "video.txt" })
            web.AddWebResourceRequestedFilter($"https://www.youtube.com/{file}",
                CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        web.WebResourceRequested += (_, args) =>
        {
            if (args.Response is not null)
                return;
            bool home = args.Request.Uri == "https://www.youtube.com/index.html";
            string body = home ? fixture : "fixture resource";
            string contentType = home ? "text/html" : "text/plain";
            args.Response = environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(body)),
                200, "OK", $"Content-Type: {contentType}; charset=utf-8\r\nCache-Control: no-store");
        };
        var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        web.NavigationCompleted += (_, args) => loaded.TrySetResult(args.IsSuccess);
        web.Navigate("https://www.youtube.com/index.html");
        Assert(await loaded.Task.WaitAsync(TimeSpan.FromSeconds(10)), "The local YouTube fixture failed to load.");

        await WaitFor(web, "getComputedStyle(ad).display === 'none'");
        await WaitFor(web, "getComputedStyle(document.querySelector('video')).opacity === '0'");
        await Task.Delay(250);
        Assert(web.IsMuted, "Unskippable ad was audible.");
        int adStatus = await FetchStatus(web, "/pagead/fixture.txt");
        Assert(adStatus == 204, $"The ad request returned HTTP {adStatus}.");
        Assert(await FetchStatus(web, "/video.txt") == 200, "WebView2 blocked normal content.");
        await Task.Delay(650);
        Assert(await web.ExecuteScriptAsync("skipCount === 0") == "true", "The disabled Skip button was clicked.");
        await web.ExecuteScriptAsync("document.querySelector('button').disabled = false");
        await WaitFor(web, "skipCount === 1");
        await Task.Delay(650);
        Assert(await web.ExecuteScriptAsync("skipCount === 1") == "true", "The same Skip button was clicked again.");

        await web.ExecuteScriptAsync("document.querySelector('#movie_player').className = ''");
        await Task.Delay(500);
        Assert(!web.IsMuted, "Content remained muted.");
        await WaitFor(web, "getComputedStyle(document.querySelector('video')).opacity === '1'");
        web.IsMuted = true;
        await web.ExecuteScriptAsync("document.querySelector('#movie_player').className = 'ad-interrupting'");
        await WaitFor(web, "document.querySelector('[data-keyflow-break]') !== null");
        blocker.Enabled = false;
        await blocker.ApplyPageAsync();
        await WaitFor(web, "getComputedStyle(ad).display !== 'none'");
        Assert(web.IsMuted, "Filter overrode a pre-existing mute.");
        await WaitFor(web, "document.querySelector('[data-keyflow-break]') === null");
        Assert(await FetchStatus(web, "/pagead/fixture.txt") == 200, "The toggle did not restore requests.");
        Console.WriteLine($"WebView2 {environment.BrowserVersionString}: ad requests blocked; normal content allowed; sponsored slot hidden; enabled Skip button clicked once; toggle restored page and network behavior.");
    }

    private static async Task<int> FetchStatus(CoreWebView2 web, string path)
    {
        await web.ExecuteScriptAsync($"window.requestStatus = 0; fetch('{path}', {{ cache: 'no-store' }}).then(res => {{ window.requestStatus = res.status; }});");
        await WaitFor(web, "window.requestStatus !== 0");
        return int.Parse(await web.ExecuteScriptAsync("window.requestStatus"));
    }

    private static async Task WaitFor(CoreWebView2 web, string condition)
    {
        var watch = Stopwatch.StartNew();
        while (await web.ExecuteScriptAsync(condition) != "true")
        {
            Assert(watch.Elapsed < TimeSpan.FromSeconds(5), $"Timed out checking {condition}.");
            await Task.Delay(50);
        }
    }

    private static void Assert(bool passed, string message)
    {
        if (!passed)
            throw new InvalidOperationException(message);
    }
}

