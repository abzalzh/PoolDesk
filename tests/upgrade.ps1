# Dedicated, disposable Actions runner only. Never seed a developer's real local profile.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Requires an isolated GitHub-hosted Windows runner' }
$old = Join-Path $env:RUNNER_TEMP 'PoolDesk-2.3.0-Setup.exe'
gh release download v2.3.0 --pattern 'PoolDesk-2.3.0-Setup.exe' --dir $env:RUNNER_TEMP
if ($LASTEXITCODE -or (Get-FileHash $old).Hash -ne '4EE1B3954FAD8EF00257F69CF614E1120A76AD92961FD3E5EE039887005E0E61') { throw '2.3.0 setup verification failed' }
$probe = Join-Path $env:RUNNER_TEMP 'PoolDesk update download'
dotnet run --project tests/PoolDesk.Tests.csproj -c Release --no-build -- $probe --verify-updater
if ($LASTEXITCODE) { throw 'PoolDesk update download verification failed' }
$folder = Join-Path $env:RUNNER_TEMP 'PoolDesk 2.3 upgrade'
$options = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOICONS','/MERGETASKS=!vcruntime,!desktopicon',('/DIR="{0}"' -f $folder))
$installed = Join-Path $folder 'PoolDesk.exe'
$prev = Start-Process $old -ArgumentList $options -WindowStyle Hidden -Wait -PassThru
if ($prev.ExitCode -or (Get-Item $installed).VersionInfo.ProductVersion -notlike '2.3.0*') { throw '2.3.0 installation failed' }

$profileDir = Join-Path $env:LOCALAPPDATA 'PoolDesk'
$game = Join-Path $env:RUNNER_TEMP 'Fixture Game'
foreach ($d in @("$game/Songs","$profileDir/Projects","$profileDir/History","$profileDir/Jobs")) { New-Item -ItemType Directory -Force -Path $d | Out-Null }
New-Item -ItemType File -Path "$game/osu!.exe" | Out-Null
[IO.File]::WriteAllBytes("$game/collection.db", [byte[]](130,23,52,1,1,0,0,0,11,3,65,38,66,0,0,0,0))
@{ Theme='Purple'; IncludeVideo=$true; OsuFolder=$game; ParallelDownloads=2 } | ConvertTo-Json | Set-Content "$profileDir/settings.json"
Set-Content "$profileDir/language.txt" 'en'
$id = [guid]::NewGuid().ToString('N')
$memberId = [guid]::NewGuid().ToString('N')
$slotId = [guid]::NewGuid().ToString('N')
@{
    Id=$id; Name='Upgrade'; Schema=1
    Players=@(@{Id=$memberId;Name='Player'})
    Slots=@(@{Id=$slotId;Stage='SF';Slot='NM1';MapId=11;Title='A & B';Difficulty='Hard'})
    Attempts=@(@{Id=[guid]::NewGuid().ToString('N');SlotId=$slotId;PlayerId=$memberId;Score=777000;Accuracy=97.12;Scoring='Stable ScoreV2';Mods='NM';Ruleset='osu'})
} | ConvertTo-Json -Depth 8 | Set-Content "$profileDir/Projects/$id.json"
@{ Id=$id; State='Completed'; Pool='Cup'; Root=$game; Collection='A&B' } | ConvertTo-Json | Set-Content "$profileDir/History/$id.json"
@{ Id=$id; State='Completed'; Name='Cup'; Root=$game; Collection='A&B' } | ConvertTo-Json | Set-Content "$profileDir/Jobs/$id.json"
$files = @(Get-ChildItem $profileDir -Recurse -File) + @(Get-Item "$game/collection.db")
$before = $files | Get-FileHash
function Test-PoolDeskWindow([string]$app, [string]$version, [string]$kind) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $proc = Start-Process $app -WindowStyle Hidden -PassThru
    $until = [DateTime]::UtcNow.AddSeconds(60)
    do {
        Start-Sleep -Milliseconds 50
        $proc.Refresh()
        if ($proc.HasExited) { throw "Unexpected exit of $app" }
    } until ($proc.MainWindowTitle -like "PoolDesk $version*" -or [DateTime]::UtcNow -gt $until)
    if ($proc.MainWindowTitle -notlike "PoolDesk $version*") { throw 'Main window did not appear' }
    $timer.Stop()
    Write-Output "WINDOW $version $kind $($timer.ElapsedMilliseconds) ms"
    Start-Sleep -Milliseconds 1500
    if (-not $proc.CloseMainWindow() -or -not $proc.WaitForExit(15000) -or $proc.ExitCode) { throw 'Application did not exit cleanly' }
    $proc.Dispose()
}
Test-PoolDeskWindow $installed '2.3.0' 'installed'
$next = Start-Process "./artifacts/PoolDesk-$env:RELEASE_VERSION-Setup.exe" -ArgumentList $options -WindowStyle Hidden -Wait -PassThru
$portable = Join-Path $env:RUNNER_TEMP 'PoolDesk ZIP'
Expand-Archive "./artifacts/PoolDesk-$env:RELEASE_VERSION-win-x64.zip" -DestinationPath $portable
if ($next.ExitCode -or (Get-FileHash $installed).Hash -ne (Get-FileHash "$portable/PoolDesk.exe").Hash) { throw 'Setup / portable mismatch' }
Test-PoolDeskWindow $installed $env:RELEASE_VERSION 'installed'
Test-PoolDeskWindow "$portable/PoolDesk.exe" $env:RELEASE_VERSION 'zip'
foreach ($item in $before) { if ($item.Hash -ne (Get-FileHash -LiteralPath $item.Path).Hash) { throw "Upgrade changed $($item.Path)" } }
Write-Output "Verified 2.3.0 upgrade, ZIP and Setup launch, and profile and collection bytes."

# Exercise the immediately preceding public release with the same saved projects and collection.
$previous = Join-Path $env:RUNNER_TEMP 'PoolDesk-2.5.0-Setup.exe'
gh release download v2.5.0 --pattern 'PoolDesk-2.5.0-Setup.exe' --dir $env:RUNNER_TEMP
if ($LASTEXITCODE -or (Get-FileHash -LiteralPath $previous).Hash -ne 'B02D32E1F9A7C6F068919F206984B03B345DFAC92226103BD708661F1786775B') { throw '2.5.0 setup verification failed' }
$prev = Start-Process $previous -ArgumentList $options -WindowStyle Hidden -Wait -PassThru
if ($prev.ExitCode -or (Get-Item $installed).VersionInfo.ProductVersion -notlike '2.5.0*') { throw '2.5.0 installation failed' }
Test-PoolDeskWindow $installed '2.5.0' 'installed'
$next = Start-Process "./artifacts/PoolDesk-$env:RELEASE_VERSION-Setup.exe" -ArgumentList $options -WindowStyle Hidden -Wait -PassThru
if ($next.ExitCode -or (Get-FileHash $installed).Hash -ne (Get-FileHash "$portable/PoolDesk.exe").Hash) { throw '2.5.0 upgrade binary mismatch' }
Test-PoolDeskWindow $installed $env:RELEASE_VERSION 'upgrade'
foreach ($item in $before) { if ($item.Hash -ne (Get-FileHash -LiteralPath $item.Path).Hash) { throw "2.5.0 upgrade changed $($item.Path)" } }
Write-Output "Verified 2.5.0 upgrade, settings, project, history, jobs and collection bytes."
