# C# plugins

How the C# plugins in this repo are built, and the traps in Flow's API. ProjectLauncher and SpotifyPlayer
follow it. The Python plugins are covered by the [README](../README.md).

## C# or Python

| Use    | When                                                                                          |
| ------ | --------------------------------------------------------------------------------------------- |
| Python | It runs something or lists a few files, and a text preview is enough.                         |
| C#     | It is typed into often, needs a cache, updates its results in the background, or wants a real preview. |

- A `"python"` plugin starts a new process on every keystroke, about 0.27 s each for the old Python
  `repo` (measured 2026-12-09). Nothing can be cached in memory, and its preview is text or an image.
- Don't use `"python_v2"`. It avoids that startup by keeping a Python process per plugin running, about
  24 MB for the old `repo`, and nothing in this repo should do that.
- A C# plugin stays loaded inside Flow's own process, with no process of its own.

The all-Python version of the repo is the `v1-python` tag.

## Layout

One folder per plugin. Commands that share code and data (`gb`, `repo`, `wt`, `site`) are keywords of one
plugin. Unrelated things get their own.

```text
MyPlugin/
  MyPlugin.slnx
  Directory.Build.props    compiler settings
  src/MyPlugin/            plugin.json, Images/ and the code
  tests/                   optional; see SpotifyPlayer
  bin/plugin/              build output, which is what Flow loads
```

In ProjectLauncher, the files behind `repo`, `site` and `wt` each have a folder and namespace (`Repos/`, `Sites/`,
`Worktrees/`), and shared code stays at the top level. Don't give a class the same name as one of those
namespaces: C# reads the name as the namespace.

In the `.csproj`, copied from an existing plugin:

- `TargetFramework` matches the runtime Flow ships with (`net9.0-windows10.0.19041.0` for Flow 2.1.4).
- `Flow.Launcher.Plugin` has `ExcludeAssets="runtime"`, because Flow supplies that DLL and a second copy
  breaks type identity. Its version should match the one in `Flow.Launcher.deps.json`.
- WPF projects don't get `System.IO` through implicit usings.

Edit loop: quit Flow, `dotnet build <plugin> -c Release`, start Flow. Flow locks the DLL while it runs, so
the build refuses to start. `install-links.ps1` is only needed the first time.

## Flow

- **Keywords are remembered by plugin ID**, and most likely win over `plugin.json`. After adding a keyword,
  give the plugin a new `ID`.
- **Results are sorted by `Score`**, and Flow raises ones that are picked often. To keep an order, give
  every result a score.
- **Make the icon glow when Enter does something**: wrap it in `Icons.Ready(...)`, and add its `-ready`
  version to `_tools/make_icons.py`. Leave it plain when Enter only fills in the query, opens a sub-list or
  does nothing.
- **Set `RecordKey`** when a subtitle changes, such as a git status. Flow otherwise identifies a result by
  its title and subtitle.
- **Show what is known at once**, then push an update through `IResultUpdated` when fresh data differs.
  Only push real changes, because replacing the list may move the selection. `LiveList.cs` does this.
- **Query tokens are cancelled on the next keystroke.** `Query.IsReQuery` is true for Ctrl+R.

## Threads and errors

The plugin runs inside Flow, so its mistakes are Flow's.

- Never block the UI thread. Disk, git and network work goes through `Task.Run` or is async. Flow also
  builds previews on the UI thread, and most likely context menus.
- Catch exceptions in background tasks and log them with `IPublicAPI.LogException`.
- Pass cancellation tokens all the way down, and give every process and request a time limit.
- Nothing runs on a timer unless the feature needs it. In ProjectLauncher, git and the network are only
  used when a command or preview asks.

## Previews

`Result.PreviewPanel` takes a WPF control, written in code without XAML. In ProjectLauncher, inherit from
`PreviewPane` and use the helpers in `Ui.cs`.

- Mark mouse presses as handled (`Ui.OnClick` does), or Flow starts dragging its window.
- Keep keyboard focus in the search box: set `Focusable = false`, or give focus back with
  `FocusQueryTextBox()`.
- Wait a moment before loading, because holding an arrow key creates a preview per result. Cancel on
  `Unloaded`.
- Take text styles from the theme (`PreviewItemTitleStyle`, `PreviewItemSubTitleStyle`), and use mid-tone
  colours that read on both light and dark themes.

## Private data

This repo is public. Personal data goes in a file git ignores, with an example next to it, like
`ProjectLauncher/sites.json` and `sites.example.json`.
