using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;

namespace KeyFlowPads.App;

internal sealed class YouTubeAdBlocker(CoreWebView2 browser, bool enabled)
{
    private static readonly string[] AdDomains =
        ["doubleclick.net", "googlesyndication.com", "googleadservices.com", "adservice.google.com", "ads.youtube.com", "2mdn.net", "adtrafficquality.google", "googleads.com"];
    private static readonly string[] AdPaths = ["/pagead", "/api/stats/ads", "/get_midroll_info"];
    private bool filtering = enabled;
    private bool mutedByFilter;
    internal bool Enabled
    {
        get => filtering;
        set
        {
            filtering = value;
            if (!value) SetAdMute(false);
        }
    }

    private void SetAdMute(bool ad)
    {
        if (ad && filtering)
        {
            if (!browser.IsMuted)
            {
                browser.IsMuted = true;
                mutedByFilter = true;
            }
        }
        else if (mutedByFilter)
        {
            mutedByFilter = false;
            browser.IsMuted = false;
        }
    }

    internal async Task AttachAsync()
    {
        // Accept only the two fixed signals from the current top-level player.
        browser.WebMessageReceived += (_, args) =>
        {
            if (!Enabled || args.Source != browser.Source ||
                !Uri.TryCreate(args.Source, UriKind.Absolute, out var uri) ||
                uri.Scheme != "https" || uri.Host is not ("www.youtube.com" or "music.youtube.com" or "m.youtube.com" or "youtube.com"))
                return;
            switch (args.WebMessageAsJson)
            {
                case "\"keyflow:ad\"": SetAdMute(true); break;
                case "\"keyflow:content\"": SetAdMute(false); break;
            }
        };
        browser.ContentLoading += (_, _) => SetAdMute(false);
        await browser.AddScriptToExecuteOnDocumentCreatedAsync(PageScript);
        foreach (string domain in AdDomains)
        {
            AddFilter($"*://{domain}/*");
            AddFilter($"*://*.{domain}/*");
        }
        foreach (string root in new[] { "youtube.com", "*.youtube.com" })
        {
            foreach (string path in AdPaths)
                AddFilter($"*://{root}{path}*");
        }
        browser.WebResourceRequested += (_, args) =>
        {
            if (Enabled && IsAdRequest(args.Request.Uri))
                args.Response = browser.Environment.CreateWebResourceResponse(
                    null, 204, "No Content", "Cache-Control: no-store");
        };
        browser.DOMContentLoaded += async (_, _) => await ApplyPageAsync();
    }

    private void AddFilter(string pattern) => browser.AddWebResourceRequestedFilter(pattern,
        CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);

    internal static bool IsAdRequest(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("http" or "https"))
            return false;
        string host = uri.IdnHost.TrimEnd('.');
        if (AdDomains.Any(domain => IsDomain(host, domain)))
            return true;
        return IsDomain(host, "youtube.com") && AdPaths.Any(path =>
            uri.AbsolutePath.Equals(path, StringComparison.OrdinalIgnoreCase) ||
            uri.AbsolutePath.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsDomain(string host, string domain) =>
        host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);

    internal async Task ApplyPageAsync()
    {
        try
        {
            await browser.ExecuteScriptAsync(Enabled
                ? "globalThis.keyFlowYouTubeAds?.(true)" : "globalThis.keyFlowYouTubeAds?.(false)");
        }
        catch (Exception error) when (error is COMException or InvalidOperationException)
        {
            // The document may have closed or navigated. Its replacement receives DOMContentLoaded.
        }
    }

    // This script is scoped to the visible YouTube page. The player still controls
    // when its own Skip button becomes available.
    private const string PageScript = """
        (() => {
            if (top !== self || !['www.youtube.com', 'm.youtube.com', 'music.youtube.com', 'youtube.com'].includes(location.hostname)) return;
            const ads = new CSSStyleSheet();
            ads.replaceSync(`
                ytd-ad-slot-renderer, ytd-in-feed-ad-layout-renderer,
                ytd-promoted-sparkles-web-renderer, ytd-promoted-video-renderer,
                ytmusic-mealbar-promo-renderer, ytmusic-promoted-sparkles-web-renderer,
                ytd-promoted-sparkles-text-search-renderer, ytd-display-ad-renderer, yt-mealbar-promo-renderer,
                #player-ads, #masthead-ad, .ytp-ad-overlay-container,
                .ytp-ad-image-overlay { display: none !important; }
                [data-keyflow-break] video { opacity: 0 !important; }
                [data-keyflow-break] .html5-video-container { background: #10141c !important; }
                [data-keyflow-break] .html5-video-container::after {
                    content: "Ad break · Waiting for playback";
                    color: #dde5f4; position: absolute; inset: 0; pointer-events: none;
                    display: grid; place-items: center; font: 15px system-ui;
                }
            `);
            let timer;
            let lastSkipped;

            let current;
            let pending;
            const signal = ad => window.chrome?.webview?.postMessage(ad ? 'keyflow:ad' : 'keyflow:content');
            const release = () => {
                clearTimeout(pending);
                pending = undefined;
                current?.removeAttribute('data-keyflow-break');
                current = lastSkipped = undefined;
                signal(false);
            };
            const check = () => {
                const player = document.querySelector(
                    '.html5-video-player.ad-showing, .html5-video-player.ad-interrupting, ' +
                    '#movie_player.ad-showing, #movie_player.ad-interrupting'
                );
                if (!player) {
                    // Bridge brief class changes between consecutive ads.
                    if (current && pending === undefined) pending = setTimeout(release, 120);
                    return;
                }
                clearTimeout(pending);
                pending = undefined;
                if (player !== current) {
                    current?.removeAttribute('data-keyflow-break');
                    current = player;
                    player.setAttribute('data-keyflow-break', '');
                    signal(true);
                }
                if (document.hidden) return;
                const button = player.querySelector(
                    'button.ytp-skip-ad-button, button.ytp-ad-skip-button, ' +
                    'button.ytp-ad-skip-button-modern, .ytp-skip-ad-button button'
                );
                if (!button || button.disabled || button.getAttribute('aria-disabled') === 'true' ||
                    button.getClientRects().length === 0 ||
                    button.checkVisibility?.({ checkOpacity: true, checkVisibilityCSS: true }) === false) {
                    lastSkipped = undefined;
                    return;
                }
                if (button === lastSkipped) return;
                lastSkipped = button;
                button.click();
            };

            const observer = new MutationObserver(records => {
                if (records.some(r => r.target.matches?.('#movie_player, .html5-video-player, button[class*="skip"]')))
                    check();
            });
            globalThis.keyFlowYouTubeAds = enabled => {
                if (enabled && timer === undefined) {
                    document.adoptedStyleSheets = [...document.adoptedStyleSheets, ads];
                    observer.observe(document, {subtree:true, attributes:true, attributeFilter:['class','disabled','aria-disabled']});
                    document.addEventListener('play', check, true);
                    timer = setInterval(check, 250);
                    check();
                } else if (!enabled && timer !== undefined) {
                    document.adoptedStyleSheets = document.adoptedStyleSheets.filter(sheet => sheet !== ads);
                    observer.disconnect();
                    document.removeEventListener('play', check, true);
                    release();
                    clearInterval(timer);
                    timer = lastSkipped = undefined;
                }
            };
        })();
        """;
}

