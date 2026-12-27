# KeyFlow Pads

![KeyFlow Pads](assets/branding/KeyFlowPads-Logo.png)

**Seamless Worship. Effortless Control.**

A compact Windows companion for church media volunteers who run worship audio
and presentation slides together.

[Download the Windows installer](https://github.com/jmqbataller/KeyFlowPads/releases/latest)
 · [Report an issue](https://github.com/jmqbataller/KeyFlowPads/issues)
 · [Contribute](CONTRIBUTING.md)

## Service Desk preview · 1.4

The preview is built by [Windows checks](https://github.com/jmqbataller/KeyFlowPads/actions/workflows/service-checks.yml). Download the win-x64 artifact from a successful run, extract it and start KeyFlowPads.exe. Keep the stable installer for live use until you have rehearsed on your equipment. Both builds share your Windows user settings and imported library.

### Rehearse a service

1. Select a specific output in Settings. In **Service desk → Mixer**, turn down the master and test left and right separately. The first local output stays pinned for the session. After disconnection, open Settings, confirm the output, then start manually. WebView2 and external browsers use their own Windows routes.
2. In **Setlist**, add a pad. Change its name, key (Cs means C sharp), volume and fade. Warm uses the main vocal profile and existing pad samples. Air, Strings, Bells and Organ are generated textures in concert pitch. **Map pack** imports your own files named C.wav, C#.mp3 and so forth. Select CustomPad for mapped keys. Each import replaces the active map.
3. Import local music, press Refresh, choose a file, then **+ Track**. Set KeepPad to continue the preceding pad underneath. Set ASeconds and BSeconds relative to the trimmed start, enable Loop for repeats. B = 0 uses the end. Each segment can be up to 15 minutes. Processed audio is prepared in RAM on demand, so allow preparation time, especially on older computers.
4. **Analyze cue** suggests a tonic and tempo. Check by ear, especially for minor or changing keys and half-time beats. Semitones (±12) and TempoPercent (50–200) use overlap-add processing. Normalize adjusts RMS with peak headroom. Listen for artifacts before use. PadAtEnd starts the selected pad after a track. AutoNext takes precedence when another cue exists. HoldSeconds can advance timed cues. Zero waits for track completion or a manual change.
5. Drag cues into order. Use **Check files**, then **GO** or Next. Use Live lock after setup. For Prayer, choose a percentage of master and a fade time in Mixer. Press Full to restore the full master level. STOP ALL silences local playback, closes in-app YouTube and disarms slideshow follow. It cannot stop an external browser or OBS.
6. In **Soundboard**, assign the library selection to one of eight buttons. Each new effect replaces the previous effect. The mixer supports one pad layer, one service track and one effects lane. The main Library player retains its original single-source transport.
7. Save templates as JSON for the same PC. Save a ZIP for another PC, including the library, plan, settings, slots and key bindings. Restore keeps existing matching IDs, audio output and window location. Keep backup files private and only transfer audio you may distribute.

### Operator controls

Global Ctrl+Alt shortcuts default to X for emergency stop, Space for pause, arrows for navigation and volume, P for prayer, F for fade, and 1–8 for effects. Change the final key under Controls or press Delete to disable it. Check conflicts before service. Configure a Stream Deck Hotkey action with the same chord. EasyWorship can stay in focus while the operator triggers shortcuts. There is no direct EasyWorship slide listener.

MIDI input numbers start at zero. Notes 60–75 follow the Controls list. For PowerPoint on Windows, start the slide show and enable Follow. Set PowerPointSlide to a one-based slide index, with zero for no trigger. The first matching cue fires. The team monitor can be moved to a second display. For OBS WebSocket v5, set ObsScene to an exact scene name and enter the session password for localhost port 4455. Offline mode disables in-app YouTube and OBS.

## Stable release

Download **KeyFlowPads-1.3.0-Setup.exe** from Releases and copy that single file
to your church's Windows PC. Run it and open KeyFlow Pads from Start.
The installer includes the runtime and twelve worship pads.

## Made for live worship

- Twelve musical keys with continuous looping.
- Smooth overlapping key changes with a two-second default crossfade.
- Floating player with standard and compact modes.
- Persistent music library with local file import and song crossfades.
- Seven configurable vocal profiles with selected and sounding key indicators.
- Optional YouTube window with search and browser fallback.
- Offline local playback with no account requirement.

## Open source

The application code is available under the [MIT license](LICENSE).
The maintainer confirmed permission to redistribute the included Churchfront
recordings. Their original rights and usage terms apply to the recordings and
decoded excerpts. See [component notices](LICENSES.md).

## Verification and limitations

The original engine completed a 30-minute, 30-second Windows playback test with
three loop crossings and zero reported decoder underruns or endpoint discontinuities.
Later checks exercised imported music transitions and the updated controls.
YouTube playback depends on internet access, WebView2, and YouTube's availability.
Detected video ad breaks are muted and the video area is masked while waiting for Skip or normal playback. Undetected ads may still play.

Test your output connection and volume before a service.

KeyFlow Pads is an offline Windows player for twelve Churchfront WARM worship pads. It floats over presentation software and uses a single Windows audio stream for looping and key changes.

## Install and use

1. On Windows 10 or Windows 11 x64, run the versioned installer, such as `KeyFlowPads-1.3.0-Setup.exe`. To upgrade, exit KeyFlow Pads from the tray first. Choose the destination and, if useful, the desktop shortcut. Setup installs for your Windows user.
2. Open **KeyFlow Pads** from Start. Click any key to start that pad. Click a different key to mix into it. The default crossfade is two seconds.
3. Use **Pause** to hold your position, **Resume** to return to it, or **Stop** to fade out and reset. Minimize to the tray while you work and double-click the tray icon to restore the player.
4. Use **Settings** to choose your audio output, crossfade duration, transport fade, and window options. Under **Vocal range**, set a profile’s transposition from −6 to +6 semitones. All profiles start at zero. The panel shows the selected musical key and the pad the app will play.
5. Use Windows **Installed apps** to uninstall. Preferences are stored in `%LOCALAPPDATA%\KeyFlow Pads\settings.json` so they are available if you reinstall.

The portable ZIP contains the same Windows x64 build. Extract the entire ZIP and run `KeyFlowPads.exe` from the extracted folder. The .NET Desktop Runtime is included. The installer is unsigned, so Windows SmartScreen may show a reputation prompt.

## Music Library

Choose **Import Music** below the main playback controls to open the file picker. **Library** opens the saved list. Search it and double-click a track or select **Play track**. The main player's Pause, Resume, Stop, and volume controls apply to local music too.

Imports are stored per Windows user in `%LOCALAPPDATA%\KeyFlow Pads\Music`. KeyFlow creates its own stereo WAV copy for immediate playback after a restart. This uses about 10 MB per minute. You can move the source file afterward. The library is local to the PC where you import the music.

MP3 and WAV imports are supported. M4A, AAC, FLAC, and WMA decoding depends on the Windows media codecs. Songs play once. Switching while a song is playing crossfades into the next song or pad, using the configured duration when enough audio remains. The player skips near-silent sections at the edges of imported files.

## Brave Player Mode · preview 4

Use **YouTube → Brave Player**. KeyFlow detects a standard Windows Brave installation and selects it by default. Paste an HTTPS YouTube, Music, Shorts or youtu.be video URL and press Enter. Direct links request autoplay. For text searches press Enter, then choose the result. Music routes searches and direct songs to YouTube Music. Site prompts, network delays and autoplay restrictions can still require interaction.

If the search surface is covered, click Show Brave or Pop out. Use WebView2 retries the current query inside KeyFlow. Brave runs as an owned app window aligned with the player area. Its title bar and Shields controls remain available. Each launch uses a fresh temporary profile independent of your normal browser. Your sign-in, extensions and custom filter settings do not carry over. Closing KeyFlow during cleanup can leave temporary files. Brave handles ads in this mode. Ad-free playback cannot be guaranteed. Opening a Brave search stops local playback before launching. Brave uses its own Windows sound route and volume. Use the YouTube window's Stop button or STOP ALL to close the session. Keep the KeyFlow window open when switching to your slides.

Uncheck Brave Player to use WebView2. It is also the default when Brave is missing. If startup fails, press Enter to retry in WebView2. Open in browser uses the system default outside KeyFlow.

## YouTube

Choose **YouTube** below the main playback controls and enter a search. Select a result in the visible YouTube window. This feature requires internet access and the Microsoft Edge WebView2 Runtime. **Open in browser** is available when the site or runtime cannot load inside KeyFlow.

**Filter + mute ads** is on by default and remembers your choice. It blocks known ad requests, hides supported sponsored placements, and uses YouTube’s Skip button when it becomes available. Some video ads may still appear. The setting applies within KeyFlow’s YouTube window.

The YouTube window uses WebView2's DNS configuration. When using **Open in browser**, you can configure `https://dns.adguard-dns.com/dns-query` as the Secure DNS provider in a compatible browser. YouTube ads served from video domains can still appear. [AdGuard DNS setup](https://adguard-dns.io/en/public-dns.html) · [AdGuard on YouTube DNS filtering](https://adguard.com/en/support/adguard-mini-android/about/about_the_settings/video_browser/youtube_hard_to_block.html)

YouTube audio plays through YouTube's player. It pauses local playback when YouTube starts producing audio, and the visible in-app player can continue across focus changes. Minimizing the YouTube window stops playback. Select Music for YouTube Music search or paste a supported HTTPS YouTube URL. Availability, sign-in and ads depend on the website. No audio extraction or subscription override is included. The local crossfade applies to imported songs and pads. [YouTube Developer Policies](https://developers.google.com/youtube/terms/developer-policies)

## Audio behavior

- The original 44.1 kHz stereo MP3s are included byte for byte. The app reads the recordings’ iTunSMPB metadata to exclude codec delay and padding. Prepared loop markers trim the musical fade-in and fade-out. A two-second overlap blends sustained passages from the same key.
- Each pad has an immediately available PCM entry. Background threads decode ahead into bounded buffers. An event-driven WASAPI stream renders audio independently of the window and stays open through pad switches, pause, and stop.
- Key changes use an equal-power transition. Repeated changes blend from the current levels into the newest key. Up to one voice per key can participate while a transition is in flight.
- Vocal profiles select the matching original recording by pitch class. The bundled recordings keep their original octave.
- A disconnected endpoint can be changed in Settings. Changing the device pauses playback and lets the operator choose when to resume. Standard desktop windows are supported by the floating player. Exclusive fullscreen behavior depends on the presentation application and Windows.

## Build

Use the .NET 10 SDK and PowerShell 7. Inno Setup 7 builds the installer. Run this command from the source root.

```powershell
./scripts/Build-Release.ps1 -InnoCompiler 'C:/path/to/ISCC.exe'
```

The self-contained executable and support files are in `artifacts/publish`. The setup executable and portable ZIP are in `release`. Use `-SkipInstaller` when building only the portable version.

Run these commands to regenerate the loop data and reproduce the checks.

```powershell
dotnet run -c Release --project tests/KeyFlowPads.Checks -- prepare assets/audio
dotnet run -c Release --project tests/KeyFlowPads.Checks -- render assets/audio
dotnet run -c Release --project tests/KeyFlowPads.Checks -- music assets/audio
dotnet run -c Release --project tests/KeyFlowPads.Checks -- live assets/audio
dotnet run -c Release --project tests/KeyFlowPads.Checks -- soak assets/audio 1830
```

The last two commands play at reduced volume on the Windows default output. The live test isolates the test process’s audio and requires Windows 11 or a Windows build that supports WASAPI process loopback. The soak checks the shared endpoint mix, so run it on an otherwise quiet endpoint. Both checks analyze capture in memory.

