# Open Stream - Wiki publishing helper.
# Copyright (C) 2026 Kiwi Cloud
# SPDX-License-Identifier: GPL-3.0-only
# See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

param(
    [Parameter(Mandatory = $true)][string]$Destination,
    [string]$RepositoryUrl = 'https://github.com/lukeponga-dev/Open-Stream',
    [string]$Branch = 'master'
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$wiki = Join-Path $PSScriptRoot 'wiki'
$destinationPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
if (Test-Path -LiteralPath $destinationPath) {
    if (@(Get-ChildItem -LiteralPath $destinationPath -Force).Count -gt 0) {
        throw 'Choose a new or empty export directory. Existing wiki files are never overwritten.'
    }
} else {
    New-Item -ItemType Directory -Force -Path $destinationPath | Out-Null
}
$enc = [System.Text.UTF8Encoding]::new($false)
# The Wiki repository has its own Home and page routes, unlike the source Markdown files.
foreach ($page in Get-ChildItem -LiteralPath $wiki -Filter '*.md' -File) {
    $name = if ($page.Name -eq 'README.md') { 'Home.md' } else { $page.Name }
    $content = [IO.File]::ReadAllText($page.FullName)
    $content = [regex]::Replace($content, '\]\(([^)]+)\)', {
        param($match)
        $link = $match.Groups[1].Value
        if ($link -match '^[a-z][a-z0-9+.-]*:' -or $link.StartsWith('#')) { return $match.Value }
        $parts = $link -split '#', 2
        $target = [IO.Path]::GetFullPath((Join-Path $page.DirectoryName $parts[0]))
        if (-not (Test-Path -LiteralPath $target)) { throw "Broken link in $($page.Name): $link" }
        $anchor = if ($parts.Count -gt 1) { '#' + $parts[1] } else { '' }
        if ((Split-Path $target -Parent) -eq $wiki -and [IO.Path]::GetExtension($target) -eq '.md') {
            $slug = if ((Split-Path $target -Leaf) -eq 'README.md') { 'Home' } else { [IO.Path]::GetFileNameWithoutExtension($target) }
            return "]($RepositoryUrl/wiki/$slug$anchor)"
        }
        # Links to project files must point to the source repository, not the separate Wiki.
        if (-not $target.StartsWith($root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Link leaves repository: $link"
        }
        $relative = $target.Substring($root.Length + 1).Replace('\','/')
        $escaped = ($relative.Split('/') | ForEach-Object { [Uri]::EscapeDataString($_) }) -join '/'
        if ([IO.Path]::GetExtension($target) -match '^\.(png|jpe?g|webp|gif)$') {
            # Image links in exported Wiki Markdown must resolve to image bytes.
            return "]($RepositoryUrl/raw/$Branch/$escaped$anchor)"
        }
        return "]($RepositoryUrl/blob/$Branch/$escaped$anchor)"
    })
    [IO.File]::WriteAllText((Join-Path $destinationPath $name), $content, $enc)
}
$sidebar = @"
## [Home]($RepositoryUrl/wiki/Home)

### User guides
- [Installation]($RepositoryUrl/wiki/installation)
- [Screenshots]($RepositoryUrl/wiki/screenshots)
- [Getting started]($RepositoryUrl/wiki/getting-started)
- [Features]($RepositoryUrl/wiki/features)
- [Add-ons and accounts]($RepositoryUrl/wiki/add-ons)
- [Playback]($RepositoryUrl/wiki/playback)
- [Troubleshooting]($RepositoryUrl/wiki/troubleshooting)
- [FAQ]($RepositoryUrl/wiki/faq)
- [Known limitations]($RepositoryUrl/wiki/known-limitations)

### Developer guides
- [Overview]($RepositoryUrl/wiki/overview)
- [Architecture]($RepositoryUrl/wiki/architecture)
- [Building from source]($RepositoryUrl/wiki/setup-build)
- [Stremio integration]($RepositoryUrl/wiki/stremio-integration)
- [Controller navigation]($RepositoryUrl/wiki/controller-navigation)
- [Testing]($RepositoryUrl/wiki/testing)
- [Contributing]($RepositoryUrl/wiki/contributing)

[Source repository]($RepositoryUrl)
"@
[IO.File]::WriteAllText((Join-Path $destinationPath '_Sidebar.md'), $sidebar, $enc)
Write-Output "Exported Wiki pages to $destinationPath. No remote changes made."
