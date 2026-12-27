using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Web;

namespace KeyFlowPads.App;

internal sealed class BravePlayer : IDisposable
{
    private readonly Process process;
    private readonly System.Windows.Forms.Timer follow = new() { Interval = 180 };
    private readonly Control surface;
    private readonly Form owner;
    private readonly Action closed;
    private nint window;
    private bool disposed;
    private bool detached;
    private int coveredTicks;
    private const uint NoActivate = 0x10, Show = 0x40, AsyncPosition = 0x4000, KeepOrder = 4;
    private static readonly nint Topmost = -1;

    internal static string? Detect()
    {
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ProgramFilesX86 })
        {
            string root = Environment.GetFolderPath(folder);
            if (!Path.IsPathRooted(root)) continue;
            string path = Path.Combine(root, "BraveSoftware", "Brave-Browser", "Application", "brave.exe");
            if (File.Exists(path)) return path;
        }
        return null;
    }

    internal static bool Allowed(Uri address) => address.IsAbsoluteUri && address.Scheme == Uri.UriSchemeHttps
        && address.IsDefaultPort && address.UserInfo.Length == 0
        && address.IdnHost is "www.youtube.com" or "youtube.com" or "music.youtube.com" or "m.youtube.com";

    internal static Uri Destination(string text, bool music)
    {
        text = text.Trim();
        string host = music ? "music.youtube.com" : "www.youtube.com";
        if (Uri.TryCreate(text, UriKind.Absolute, out var link) && link.Scheme == "https" &&
            link.UserInfo.Length == 0 && link.IsDefaultPort && (Allowed(link) || link.IdnHost == "youtu.be"))
        {
            var fields = HttpUtility.ParseQueryString(link.Query);
            string[] path = link.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            string? id = link.IdnHost == "youtu.be" ? path.FirstOrDefault() :
                path.Length == 2 && path[0] is "shorts" or "live" or "embed" ? path[1] :
                link.AbsolutePath == "/watch" ? fields["v"] : null;
            if (id is { Length: 11 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            {
                if (link.IdnHost == "music.youtube.com") host = link.IdnHost;
                var url = new UriBuilder("https", host) { Path = "/watch" };
                var query = HttpUtility.ParseQueryString("");
                query["v"] = id;
                foreach (string field in new[] { "t", "start", "list", "index" })
                    if (fields[field] is { Length: > 0 } value) query[field] = value;
                query["autoplay"] = "1";
                url.Query = query.ToString();
                return url.Uri;
            }
            if (Allowed(link)) return link;
        }
        return new Uri("https://" + host + "/" + (text.Length == 0 ? "" :
            (music ? "search?q=" : "results?search_query=") + Uri.EscapeDataString(text)));
    }

    internal static ProcessStartInfo LaunchInfo(string executable, Uri address, string profile, Rectangle area)
    {
        if (!Allowed(address)) throw new ArgumentException("Expected an HTTPS YouTube link.");
        var start = new ProcessStartInfo(executable) { UseShellExecute = false };
        foreach (string value in new[] { "--user-data-dir=" + profile, "--no-first-run", "--no-default-browser-check",
            "--disable-background-mode", "--autoplay-policy=no-user-gesture-required",
            $"--window-position={area.X},{area.Y}", $"--window-size={area.Width},{area.Height}",
            "--app=" + address.AbsoluteUri })
            start.ArgumentList.Add(value);
        return start;
    }

    private BravePlayer(Process process, Form owner, Control surface, Action closed)
    {
        this.process = process;
        this.owner = owner;
        this.surface = surface;
        this.closed = closed;
    }

    internal static async Task<BravePlayer> Start(string executable, Uri address, Form owner, Control surface,
        Action closed, CancellationToken cancellation)
    {
        // The new profile prevents Chromium from forwarding the launch to a personal browser process.
        string profile = Directory.CreateTempSubdirectory("KeyFlow-Brave-").FullName;
        var start = LaunchInfo(executable, address, profile, surface.RectangleToScreen(surface.ClientRectangle));
        var process = Process.Start(start) ?? throw new InvalidOperationException("Brave did not start.");
        _ = RemoveProfileAfterExit(process.Id, profile);
        var session = new BravePlayer(process, owner, surface, closed);
        try
        {
            var elapsed = Stopwatch.StartNew();
            while (elapsed.Elapsed < TimeSpan.FromSeconds(18))
            {
                cancellation.ThrowIfCancellationRequested();
                if (process.HasExited) break;
                process.Refresh();
                nint handle = process.MainWindowHandle;
                if (handle != 0 && session.Owns(handle))
                {
                    session.window = handle;
                    // Keep Chromium top-level for DPI, keyboard input and accessibility.
                    SetWindowLongPtrW(handle, -8, owner.Handle);
                    owner.LocationChanged += session.Fit;
                    surface.SizeChanged += session.Fit;
                    session.follow.Tick += session.Fit;
                    session.Reveal();
                    session.follow.Start();
                    return session;
                }
                await Task.Delay(80, cancellation);
            }
            throw new InvalidOperationException("Brave player window unavailable.");
        }
        catch { session.Dispose(); throw; }
    }

    private static async Task RemoveProfileAfterExit(int pid, string profile)
    {
        try
        {
            using var child = Process.GetProcessById(pid);
            await child.WaitForExitAsync().ConfigureAwait(false);
        }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { return; }
        for (int i = 0; i < 6; i++)
        {
            await Task.Delay(900).ConfigureAwait(false);
            try { Directory.Delete(profile, true); return; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private bool Owns(nint handle)
    {
        if (disposed || process.HasExited) return false;
        GetWindowThreadProcessId(handle, out uint pid);
        var name = new StringBuilder(80);
        GetClassNameW(handle, name, name.Capacity);
        return pid == process.Id && name.ToString().StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal);
    }

    // Position alone cannot tell us whether the host panel is covering Chromium.
    private nint CenterWindow()
    {
        var area = surface.RectangleToScreen(surface.ClientRectangle);
        return GetAncestor(WindowFromPoint(new Point(area.Left + area.Width/2, area.Top + area.Height/2)), 2);
    }

    internal bool InFront() => Owns(window) && IsWindowVisible(window) && !IsIconic(window)
        && CenterWindow() == window;

    internal void Reveal()
    {
        if (!Owns(window) || owner.WindowState == FormWindowState.Minimized) return;
        if (IsIconic(window) || IsZoomed(window)) ShowWindowAsync(window, 9);
        Position(true);
    }

    private void Position(bool raise)
    {
        var area = surface.RectangleToScreen(surface.ClientRectangle);
        if (area.Width < 1 || area.Height < 1) return;
        uint flags = NoActivate | AsyncPosition | Show;
        if (!raise) flags |= KeepOrder;
        SetWindowPos(window, owner.TopMost ? Topmost : 0, area.Left, area.Top, area.Width, area.Height, flags);
    }

    private void Fit(object? sender, EventArgs args)
    {
        if (disposed) return;
        if (!Owns(window)) { Dispose(); closed(); return; }
        if (detached || owner.WindowState == FormWindowState.Minimized) return;
        // Repair a hidden or minimized app window, but never fight unrelated foreground apps.
        if (!IsWindowVisible(window) || IsIconic(window) || CenterWindow() == owner.Handle)
        {
            if (++coveredTicks <= 10) Reveal();
            return;
        }
        coveredTicks = 0;
        if (!IsZoomed(window) && !Aligned()) Position(false);
    }

    internal void PopOut()
    {
        if (!Owns(window)) return;
        detached = true;
        SetWindowLongPtrW(window, -8, 0);
        owner.TopMost = false;
        ShowWindowAsync(window, 9);
        var screen = Screen.FromControl(owner).WorkingArea;
        int width = Math.Min(940, screen.Width), height = Math.Min(640, screen.Height);
        SetWindowPos(window, -2, screen.X + (screen.Width-width)/2, screen.Y + (screen.Height-height)/2,
            width, height, Show | AsyncPosition);
        SetForegroundWindow(window);
    }

    internal nint BrowserHandle => window;

    internal bool WindowClosed() => !GetWindowRect(window, out _);
    internal bool Aligned()
    {
        var area = surface.RectangleToScreen(surface.ClientRectangle);
        return Owns(window) && GetWindowRect(window, out var r) &&
            r.Left == area.Left && r.Top == area.Top && r.Right == area.Right && r.Bottom == area.Bottom;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        follow.Dispose();
        owner.LocationChanged -= Fit;
        surface.SizeChanged -= Fit;
        bool finishing = false;
        try
        {
            if (!process.HasExited)
            {
                if (window == 0 || !process.CloseMainWindow()) process.Kill(true);
                else { finishing = true; _ = FinishClose(process); }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        finally { if (!finishing) process.Dispose(); }
    }

    private static async Task FinishClose(Process child)
    {
        await Task.Delay(800).ConfigureAwait(false);
        try { if (!child.HasExited) child.Kill(true); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        finally { child.Dispose(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)] private static extern int GetClassNameW(nint hwnd, StringBuilder name, int size);
    [DllImport("user32.dll")] private static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x,int y,int w,int h,uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect bounds);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint handle, uint flags);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint handle);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint handle, int command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint handle);
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint handle);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
}
