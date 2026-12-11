param(
    # Folder with locally packed MkTeX/MkMermaid packages (dotnet pack output) to use instead of the releases.
    [string]$Source
)

# Fills the local NuGet feed (.packages, see nuget.config) with the MkTeX and MkMermaid versions referenced by
# MarkdownMkII.Core. Restore fails while the feed folder is missing, so run this before the first build.
# A release asset can be replaced without any commit here, so release packages must match libraries.sha256.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$feed = Join-Path $root '.packages'
$repositories = @{ MkTeX = 'Retr0dev-jpg/mktex'; MkMermaid = 'Retr0dev-jpg/mkmermaid' }
$project = [xml](Get-Content (Join-Path $root 'src\MarkdownMkII.Core\MarkdownMkII.Core.csproj') -Raw)
$expected = @{}
foreach ($line in Get-Content (Join-Path $PSScriptRoot 'libraries.sha256')) {
    if ($line -match '^([0-9a-f]{64}) [ *](\S+)$') { $expected[$Matches[2]] = $Matches[1] }
}
# NuGet reuses a package it has already extracted with the same id and version, whatever the feed holds now.
$cache = "$(@(dotnet nuget locals global-packages --list) -match '^global-packages:' -replace '^global-packages:\s*', '')".Trim()
New-Item -ItemType Directory -Force -Path $feed | Out-Null

function Get-Sha256([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }

foreach ($id in $repositories.Keys) {
    $version = ($project.Project.ItemGroup.PackageReference | Where-Object Include -eq $id).Version
    if (-not $version) { throw "MarkdownMkII.Core does not reference $id." }
    $file = "$id.$version.nupkg"
    $target = Join-Path $feed $file
    if ($Source) {
        Copy-Item -LiteralPath (Join-Path $Source $file) -Destination $target -Force
        Write-Host "$file copied from $Source (not verified; run the script without -Source to restore the release)"
    }
    else {
        $hash = $expected[$file]
        if (-not $hash) { throw "scripts/libraries.sha256 has no SHA-256 for $file." }
        # A copy left by -Source, or changed in any other way, is replaced with the release.
        if (-not (Test-Path -LiteralPath $target) -or (Get-Sha256 $target) -ne $hash) {
            $url = "https://github.com/$($repositories[$id])/releases/download/v$version/$file"
            Invoke-WebRequest -Uri $url -OutFile "$target.part" -UseBasicParsing
            $actual = Get-Sha256 "$target.part"
            if ($actual -ne $hash) {
                Remove-Item -LiteralPath "$target.part"
                throw "$file from $url has SHA-256 $actual, but scripts/libraries.sha256 expects $hash."
            }
            Move-Item -LiteralPath "$target.part" -Destination $target -Force
            Write-Host "$file downloaded and verified"
        }
    }

    if (-not $cache) { continue }
    $cached = Join-Path $cache "$($id.ToLowerInvariant())\$version"
    $cachedFile = Join-Path $cached "$($id.ToLowerInvariant()).$version.nupkg"
    if ((Test-Path -LiteralPath $cached) -and
        (-not (Test-Path -LiteralPath $cachedFile) -or (Get-Sha256 $cachedFile) -ne (Get-Sha256 $target))) {
        try { Remove-Item -LiteralPath $cached -Recurse -Force }
        catch { throw "Could not remove $cached ($($_.Exception.Message)). Close Visual Studio, run 'dotnet build-server shutdown', and try again." }
        Write-Host "Removed a different $id $version from the NuGet cache, so the next restore extracts the one in .packages"
    }
}
