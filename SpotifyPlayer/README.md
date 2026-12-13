# Spotify Player (`spo`)

A native C# Flow Launcher plugin for Spotify Premium: play/pause and skip, shuffle-play your
playlists, albums and Liked Songs, pick individual songs, and keep an editable **Up next** queue.
The right-hand preview pane shows the current song with cover art, a scrubber, transport buttons
and volume.

> [!IMPORTANT]
> **Quit Flow Launcher before every build** (tray icon → right-click → Exit), then start it
> again afterwards. Flow locks the plugin DLLs while it runs. The build checks for this and
> stops with that message rather than failing halfway. `dotnet test` (below) doesn't need Flow
> closed.

## Setup

1. **Spotify app.** At <https://developer.spotify.com/dashboard> click *Create app*, tick
   *Web API*, and add the redirect URI `http://127.0.0.1:5543/callback`. It must be the loopback
   IP: Spotify rejects `localhost`. The app owner must have Premium. You're allowed by default
   as the owner; if sign-in reports the user isn't registered, add your account under
   *User Management*.
2. **Icons** (once, and after changing them): `python _tools/make_icons.py SpotifyPlayer`
3. **Quit Flow**, then **build**:
   ```bash
   dotnet build SpotifyPlayer -c Release
   ```
4. **Link** with `./install-links.ps1` (links `SpotifyPlayer/bin/plugin`), then start Flow.
5. In Flow: *Settings → Plugins → Spotify Player*, paste the Client ID, click **Connect** and
   approve in the browser.
6. Optional: turn on Flow's *Always Preview* so the now-playing pane shows without F1.

## Using it

| Query                 | What it shows                                                        |
| --------------------- | -------------------------------------------------------------------- |
| `spo`                 | Now playing, then Play/Pause, Next, Previous, Shuffle, Repeat, Queue and the other commands. Typing filters them and also finds playlists and albums by name. |
| `spo pl [filter]`     | Pinned items, Liked Songs, then your playlists                       |
| `spo pl Name > [filter]` | Songs in that playlist (Tab or Ctrl+Enter on a playlist gets you here). The third item, **← Back to playlists**, returns. The name can be shortened to its start. |
| `spo al …`, `spo liked …` | The same for saved albums and Liked Songs                        |
| `spo q`               | Now playing → the song already sent to Spotify → your Up next → Spotify's own queue |
| `spo dev`, `spo vol [n]`, `spo seek 1:30` | Devices, volume, seek                            |

| Key            | Playlist / album             | Song                          | Up next item           |
| -------------- | ---------------------------- | ----------------------------- | ---------------------- |
| Enter          | Play (shuffled for playlists, configurable) | Play now, then continue through its list | Play now |
| Tab / Ctrl+Enter | Browse songs               | Ctrl+Enter: add to Up next (Flow stays open) | Ctrl+Enter: remove |
| Shift+Enter    | Menu: in order / shuffle / add all to Up next / pin, move pin, unpin | Menu: play next | Menu: move up/down/top/bottom, clear |

Whenever the plugin starts music it applies your defaults from its settings page: **shuffle** for
playlists and Liked Songs (also when you start from a chosen song) and **repeat all** for
everything. Albums started with Enter play in order.

Flow stays open after you start music, so you can keep picking and queueing (Esc closes it). To
close it instead, tick *Close Flow after starting music* in the settings.

## How Up next works

Spotify's Web API can add to its queue but cannot remove or reorder. So the plugin keeps its
own list and gives Spotify **one song at a time, in the last 15 seconds of the current song**.
Until then everything in Up next can be removed or reordered. Once a song has been sent it shows
as "already sent to Spotify's queue" and can't be taken back. Songs you queue in the Spotify app
play first, as usual.

**Next** in the plugin (list or pane) sends the first Up next song before skipping, so it
plays next. Skipping from the Spotify app or media keys doesn't know about Up next: you get the
playlist's next song, and Up next carries on after it.

The background loop only runs while Up next has songs. It checks playback state at most every
10 s (15 s when paused), and reads Spotify's full queue only when the song changes. The list survives restarts. It only advances while Flow is running.

## Privacy

Nothing personal is in this repo. Each user brings their own Spotify app.

- Sign-in uses PKCE, so there is no client secret anywhere.
- Tokens are DPAPI-encrypted for your Windows account in Flow's settings folder
  (`…\FlowLauncher\Settings\Plugins\SpotifyPlayer\Settings.json`). The Up next list sits beside
  it in `UpNextStorage.json`.
- The library cache is in memory only. Cover art goes through Flow's image cache.
- Test fixtures are made-up data (`example.invalid` URLs).

## Development

```bash
dotnet test SpotifyPlayer/tests/SpotifyPlayer.Tests   # no Spotify account needed; Flow may stay open
dotnet build SpotifyPlayer -c Release                # quit Flow first
```

| Project                | What it holds |
| ---------------------- | ------------- |
| `SpotifyPlayer.Core`   | Spotify client, JSON parsing, PKCE sign-in, `Player`, `UpNextQueue`, `LibraryCache`. No Flow or WPF references. |
| `SpotifyPlayer`        | The Flow plugin: query routing (`Handler*.cs`), WPF preview panels, settings page. |
| `SpotifyPlayer.Tests`  | xUnit tests against fake HTTP and fixture JSON. |

### When Spotify changes something

Spotify renames and removes Web API fields without versioning (the February 2026 change moved
`playlists/{id}/tracks` to `/items`, and a playlist entry's `track` to `item`).

- **Endpoint moved:** edit `Core/Api/Endpoints.cs`. Every URL is there.
- **Field renamed:** add the new name to the `Any("new", "old")` call in `Core/Api/SpotifyJson.cs`,
  save a sample response (with personal data replaced) as a fixture, and add a test next to the
  existing `*_2026` / `*_legacy` ones.
- **Response shape unknown:** call the endpoint in Spotify's web console and compare.

### When Flow changes something

The plugin targets `Flow.Launcher.Plugin` 5.3.2 and `net9.0-windows10.0.19041.0`, matching
Flow 2.1.x. After a Flow major update, check `%LOCALAPPDATA%\FlowLauncher\app-*\Flow.Launcher.runtimeconfig.json`
(runtime) and `Flow.Launcher.deps.json` (plugin API version), update the csproj, and rebuild.
