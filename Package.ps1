$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\Test.ps1"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$plugin = Join-Path $PSScriptRoot 'plugins\result-shelf-button'
$version = (Get-Content -Raw -Encoding UTF8 "$plugin\plugin.json" | ConvertFrom-Json).version
$output = Join-Path $PSScriptRoot 'artifacts'
$prefix = "result-shelf-desktop-$version"
$files = @('README.md','CHANGELOG.md','Install.cmd','Package.ps1','Test.ps1','.gitignore',
    '.agents/plugins/marketplace.json','.github/workflows/windows.yml','tests/IndependenceTest.cs','tests/ReplyTest.cs')
$base = 'plugins/result-shelf-button/'
$files += @('plugin.json','.codex-plugin/plugin.json','build.cmd','skills/result-shelf-button/SKILL.md',
    'src/ResultCopy.cs','src/ResultShelfButton.cs','src/ResultThreads.cs','src/Snapshot.cs') | ForEach-Object {$base+$_}
$checks = foreach ($kind in @('source','windows-x64')) {
    $entries = @($files)
    if ($kind -eq 'windows-x64') {$entries += @($base+'bin/ResultShelfButton.exe'; $base+'bin/ResultShelfSnapshot.exe')}
    $name = "$prefix-$kind.zip"
    $path = Join-Path $output $name
    $handle = [IO.File]::Open($path,[IO.FileMode]::Create,[IO.FileAccess]::Write)
    try {
        $archive = [IO.Compression.ZipArchive]::new($handle,[IO.Compression.ZipArchiveMode]::Create,$true)
        try {
            foreach ($entry in $entries) {
                $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,(Join-Path $PSScriptRoot $entry),"$prefix/$entry")
            }
        } finally {$archive.Dispose()}
    } finally {$handle.Dispose()}
    $read = [IO.Compression.ZipFile]::OpenRead($path)
    try {if ($read.Entries.Count -ne $entries.Count) {throw "Incomplete $name"}} finally {$read.Dispose()}
    "$((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash)  $name"
}
$checks | Set-Content -Encoding ASCII -LiteralPath "$output\SHA256SUMS.txt"
$checks

