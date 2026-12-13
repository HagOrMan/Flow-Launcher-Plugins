<#
.SYNOPSIS
    Links every plugin in this repo into Flow Launcher's user Plugins folder via NTFS directory junctions.

.DESCRIPTION
    A plugin is any top-level directory (other than _template and .git) that contains a plugin.json.
    Each one is linked as <PluginsDir>\<PluginName> -> <repo>\<PluginName>.

    A C# plugin keeps plugin.json in its sources and builds into <PluginName>\bin\plugin; that
    folder is linked instead. Flow locks the DLLs while running, so quit Flow before rebuilding.

    Links into this repo whose plugin no longer exists are removed.

    PluginsDir is resolved in this order:
      1. -PluginsDir, if given
      2. $env:APPDATA\FlowLauncher\Plugins              (installed mode)
      3. $env:LOCALAPPDATA\FlowLauncher\app-<newest>\UserData\Plugins   (portable mode)

    app-*\Plugins (without UserData) holds Flow Launcher's bundled plugins and is
    replaced on update; user plugins belong in UserData\Plugins.

.EXAMPLE
    ./install-links.ps1
.EXAMPLE
    ./install-links.ps1 -PluginsDir "D:\FlowLauncher\UserData\Plugins"
#>
[CmdletBinding()]
param(
    [string]$PluginsDir
)

$ErrorActionPreference = 'Stop'
$RepoRoot = $PSScriptRoot
$Excluded = @('_template', '.git')

function Resolve-PluginsDir {
    if ($PluginsDir) {
        if (-not (Test-Path -LiteralPath $PluginsDir -PathType Container)) {
            throw "PluginsDir '$PluginsDir' does not exist."
        }
        return (Resolve-Path -LiteralPath $PluginsDir).Path
    }

    $roaming = Join-Path $env:APPDATA 'FlowLauncher\Plugins'
    if (Test-Path -LiteralPath $roaming -PathType Container) {
        return $roaming
    }

    $localRoot = Join-Path $env:LOCALAPPDATA 'FlowLauncher'
    if (Test-Path -LiteralPath $localRoot -PathType Container) {
        $portable = Get-ChildItem -LiteralPath $localRoot -Directory -Filter 'app-*' |
            ForEach-Object {
                $ver = $null
                if ([version]::TryParse($_.Name.Substring(4), [ref]$ver)) {
                    [pscustomobject]@{ Version = $ver; Plugins = Join-Path $_.FullName 'UserData\Plugins' }
                }
            } |
            Where-Object { Test-Path -LiteralPath $_.Plugins -PathType Container } |
            Sort-Object Version -Descending |
            Select-Object -First 1
        if ($portable) {
            return $portable.Plugins
        }
    }

    throw "Could not find Flow Launcher's Plugins folder. Checked '$roaming' and '$localRoot\app-*\UserData\Plugins'. Pass -PluginsDir explicitly."
}

$target = Resolve-PluginsDir
Write-Host "Flow Launcher plugins folder: $target"

$plugins = Get-ChildItem -LiteralPath $RepoRoot -Directory -Force |
    Where-Object { $Excluded -notcontains $_.Name } |
    ForEach-Object {
        $built = Join-Path $_.FullName 'bin\plugin'
        if (Test-Path -LiteralPath (Join-Path $_.FullName 'plugin.json') -PathType Leaf) {
            [pscustomobject]@{ Name = $_.Name; FullName = $_.FullName }
        }
        elseif (Test-Path -LiteralPath (Join-Path $built 'plugin.json') -PathType Leaf) {
            # C# plugin: Flow loads the build output, not the sources.
            [pscustomobject]@{ Name = $_.Name; FullName = $built }
        }
        elseif (Get-ChildItem -LiteralPath $_.FullName -Filter '*.slnx' -File) {
            Write-Warning "Skipping '$($_.Name)': not built yet. Run 'dotnet build $($_.Name) -c Release' first."
        }
    }

if (-not $plugins) {
    Write-Warning "No plugin directories found in $RepoRoot."
    return
}

# Remove links left behind by plugins that have since been deleted from this repo.
Get-ChildItem -LiteralPath $target -Directory -Force |
    Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint } |
    ForEach-Object {
        $source = $_.Target | Select-Object -First 1
        if ($source -and $source.StartsWith("$RepoRoot\", [StringComparison]::OrdinalIgnoreCase) -and
            -not (Test-Path -LiteralPath (Join-Path $source 'plugin.json'))) {
            # Non-recursive: removes only the junction (see below).
            [IO.Directory]::Delete($_.FullName, $false)
            Write-Host "Removed $($_.FullName) (no plugin at $source)"
        }
    }

$failed = 0
foreach ($plugin in $plugins) {
    $link = Join-Path $target $plugin.Name

    if (Test-Path -LiteralPath $link) {
        $existing = Get-Item -LiteralPath $link -Force
        if ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            # Non-recursive delete removes only the junction. Remove-Item -Recurse on a
            # junction in Windows PowerShell 5.1 can delete the target's contents.
            [IO.Directory]::Delete($link, $false)
        }
        else {
            Write-Warning "Skipping '$($plugin.Name)': '$link' is a real directory, not a junction. Remove it manually if it should be replaced."
            $failed++
            continue
        }
    }

    New-Item -ItemType Junction -Path $link -Target $plugin.FullName -Force | Out-Null

    $resolved = (Get-Item -LiteralPath $link -Force).Target | Select-Object -First 1
    if ($resolved -and ((Resolve-Path -LiteralPath $resolved).Path -eq $plugin.FullName) -and
        (Test-Path -LiteralPath (Join-Path $link 'plugin.json'))) {
        Write-Host "Linked  $link -> $($plugin.FullName)"
    }
    else {
        Write-Warning "Junction '$link' does not resolve to '$($plugin.FullName)' (got '$resolved')."
        $failed++
    }
}

if ($failed) {
    Write-Warning "$failed plugin(s) were not linked."
    exit 1
}
Write-Host "Done. Restart Flow Launcher (or run 'Reload Plugin Data') to pick up changes."
