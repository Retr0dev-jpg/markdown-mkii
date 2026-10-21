param(
    # Folder with locally packed MkTeX/MkMermaid packages (dotnet pack output) to use instead of the releases.
    [string]$Source
)

# Fills the local NuGet feed (.packages, see nuget.config) with the MkTeX and MkMermaid versions referenced by
# MarkdownMkII.Core. Restore fails while the feed folder is missing, so run this before the first build.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$feed = Join-Path $root '.packages'
$repositories = @{ MkTeX = 'Retr0dev-jpg/mktex'; MkMermaid = 'Retr0dev-jpg/mkmermaid' }
$project = [xml](Get-Content (Join-Path $root 'src\MarkdownMkII.Core\MarkdownMkII.Core.csproj') -Raw)
New-Item -ItemType Directory -Force -Path $feed | Out-Null

foreach ($id in $repositories.Keys) {
    $version = ($project.Project.ItemGroup.PackageReference | Where-Object Include -eq $id).Version
    if (-not $version) { throw "MarkdownMkII.Core does not reference $id." }
    $file = "$id.$version.nupkg"
    $target = Join-Path $feed $file
    if ($Source) {
        Copy-Item -LiteralPath (Join-Path $Source $file) -Destination $target -Force
        Write-Host "$file copied from $Source"
        continue
    }

    if (Test-Path -LiteralPath $target) { continue }
    $url = "https://github.com/$($repositories[$id])/releases/download/v$version/$file"
    Invoke-WebRequest -Uri $url -OutFile "$target.part" -UseBasicParsing
    Move-Item -LiteralPath "$target.part" -Destination $target -Force
    Write-Host "$file downloaded"
}
