$ErrorActionPreference = 'Stop'
$plugin = Join-Path $PSScriptRoot 'plugins\result-shelf-button'
$build = Join-Path $plugin 'build.cmd'
& $build
if ($LASTEXITCODE -ne 0) {throw 'Build failed'}
$testDir = Join-Path $PSScriptRoot 'artifacts'
New-Item -ItemType Directory -Force -Path $testDir | Out-Null
$src = @(Get-ChildItem -LiteralPath "$plugin\src" -Filter '*.cs' -File | Select-Object -ExpandProperty FullName)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Push-Location $testDir
try {
    foreach ($case in @('IndependenceTest','ReplyTest')) {
        & $compiler /nologo /codepage:65001 /target:exe "/main:$case" /r:System.Web.Extensions.dll "/out:$case.exe" $src "$PSScriptRoot\tests\$case.cs"
        if ($LASTEXITCODE -ne 0) {throw "Cannot build $case"}
        & ".\$case.exe"
        if ($LASTEXITCODE -ne 0) {throw "Test failed: $case"}
    }
} finally {Pop-Location}

# Fake a local conversation and a separate result directory in the test tree.
$box = Join-Path $testDir ([guid]::NewGuid().ToString('N').Substring(0,8))
$id = [guid]::NewGuid().ToString()
$source = Join-Path $box 'p'
$results = Join-Path $box 'r'
$homeDir = Join-Path $box 'c'
$roam = Join-Path $box 'a'
New-Item -ItemType Directory -Force -Path "$source\outputs","$homeDir\sessions","$roam\ResultShelf",$results | Out-Null
$utf = [Text.UTF8Encoding]::new($false)
$example = Join-Path $source 'outputs\saved file.txt'
[IO.File]::WriteAllText($example,'example',$utf)
$config = @{Results=$results} | ConvertTo-Json -Compress
[IO.File]::WriteAllText("$roam\ResultShelf\folders.json",$config,$utf)
$index = @{id=$id;thread_name='Demo'} | ConvertTo-Json -Compress
[IO.File]::WriteAllText("$homeDir\session_index.jsonl",$index,$utf)
$reply = @{type='event_msg';timestamp='2026-01-01T00:00:00Z';payload=@{
    type='task_complete';turn_id='done';last_agent_message="[report](<$example>)"
}} | ConvertTo-Json -Compress
[IO.File]::WriteAllText("$homeDir\sessions\rollout-demo-$id.jsonl",$reply,$utf)
$info = [Diagnostics.ProcessStartInfo]::new("$plugin\bin\ResultShelfSnapshot.exe")
$info.UseShellExecute = $false
$info.WorkingDirectory = $source
$info.RedirectStandardOutput = $true
$info.StandardOutputEncoding = $utf
$info.EnvironmentVariables['CODEX_HOME'] = $homeDir
$info.EnvironmentVariables['CODEX_THREAD_ID'] = $id
$info.EnvironmentVariables['APPDATA'] = $roam
$p = [Diagnostics.Process]::Start($info)
$output = $p.StandardOutput.ReadToEnd()
$p.WaitForExit()
if ($p.ExitCode -ne 0) {throw 'Snapshot CLI failed'}
$snapshot = $output | ConvertFrom-Json
if ($snapshot.files -ne 1 -or !$snapshot.folder.StartsWith($results) -or !(Test-Path -LiteralPath $snapshot.report)) {throw 'Invalid snapshot'}
if ([IO.File]::ReadAllText($snapshot.report).Contains($example)) {throw 'Original link is still referenced'}
Write-Host 'PASS: local snapshot CLI, isolated configuration and rewritten file link.'

