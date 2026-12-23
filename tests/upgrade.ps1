# Dedicated, disposable Actions runner only. Never seed a developer's real local profile.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Requires an isolated GitHub-hosted Windows runner' }
$old = Join-Path $env:RUNNER_TEMP 'PoolDesk-2.3.0-Setup.exe'
gh release download v2.3.0 --pattern 'PoolDesk-2.3.0-Setup.exe' --dir $env:RUNNER_TEMP
if ($LASTEXITCODE -or (Get-FileHash $old).Hash -ne '4EE1B3954FAD8EF00257F69CF614E1120A76AD92961FD3E5EE039887005E0E61') { throw '2.3.0 setup verification failed' }
$probe = Join-Path $env:RUNNER_TEMP 'PoolDesk update download'
dotnet run --project tests/PoolDesk.Tests.csproj -c Release --no-build -- $probe --verify-updater
if ($LASTEXITCODE) { throw 'PoolDesk update download verification failed' }
function Invoke-PoolDeskSetup([string]$setup, [string[]]$arguments, [string]$label) {
    $log = Join-Path $env:RUNNER_TEMP ("setup-" + ($label -replace '[^a-zA-Z0-9._-]', '-') + '.log')
    $proc = Start-Process $setup -ArgumentList ($arguments + @(('/LOG="{0}"' -f $log))) -WindowStyle Hidden -PassThru
    try {
        if (-not $proc.WaitForExit(180000)) { throw "Installer timed out ($label)" }
        $proc.WaitForExit()
        $proc.Refresh()
        if ($proc.ExitCode -ne 0) { throw "Installer failed ($label) with exit code $($proc.ExitCode)" }
    } catch {
        if (Test-Path -LiteralPath $log) {
            Write-Output "--- Setup log ($label) ---"
            Get-Content -LiteralPath $log -Tail 40 | ForEach-Object { Write-Output $_ }
        }
        throw
    } finally {
        if ($proc -and -not $proc.HasExited) {
            try { $proc.Kill($true) } catch {}
            $proc.WaitForExit(5000) | Out-Null
        }
        if ($proc) { $proc.Dispose() }
    }
}
$folder = Join-Path $env:RUNNER_TEMP 'PoolDesk 2.3 upgrade'
$options = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOICONS','/MERGETASKS=!vcruntime,!desktopicon',('/DIR="{0}"' -f $folder))
$installed = Join-Path $folder 'PoolDesk.exe'
Invoke-PoolDeskSetup $old $options '2.3.0'
if ((Get-Item $installed).VersionInfo.ProductVersion -notlike '2.3.0*') { throw '2.3.0 installation failed' }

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
# Prevent older builds (e.g. 2.5.0) from opening a modal update prompt when a newer Latest release already exists on GitHub.
# Updater metadata and Setup SHA-256 verification are already exercised by --verify-updater above.
Set-Content "$profileDir/last-check.txt" ([DateTime]::UtcNow.ToString('O'))
function Test-PoolDeskWindow([string]$app, [string]$version, [string]$kind) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $proc = Start-Process $app -WindowStyle Hidden -PassThru
    try {
        $until = [DateTime]::UtcNow.AddSeconds(60)
        do {
            Start-Sleep -Milliseconds 50
            $proc.Refresh()
            if ($proc.HasExited) { throw "Unexpected exit of $app ($($proc.ExitCode))" }
        } until ($proc.MainWindowTitle -like "PoolDesk $version*" -or [DateTime]::UtcNow -gt $until)
        if ($proc.MainWindowTitle -notlike "PoolDesk $version*") { throw "Main window did not appear ($version $kind; title='$($proc.MainWindowTitle)')" }
        $timer.Stop()
        Write-Output "WINDOW $version $kind $($timer.ElapsedMilliseconds) ms"
        Start-Sleep -Milliseconds 1500
        $closed = $proc.CloseMainWindow()
        $exited = $closed -and $proc.WaitForExit(15000)
        if ($exited) { $proc.WaitForExit(); $proc.Refresh() }
        if (-not $exited -or $proc.ExitCode -ne 0) {
            $proc.Refresh()
            throw "Application did not exit cleanly ($version $kind; closed=$closed; exited=$($proc.HasExited); title='$($proc.MainWindowTitle)')"
        }
    } finally {
        if ($proc -and -not $proc.HasExited) {
            try { $proc.Kill($true) } catch {}
            $proc.WaitForExit(5000) | Out-Null
        }
        if ($proc) { $proc.Dispose() }
    }
}
$currentSetup = (Resolve-Path -LiteralPath "./artifacts/PoolDesk-$env:RELEASE_VERSION-Setup.exe").Path
Test-PoolDeskWindow $installed '2.3.0' 'installed'
Invoke-PoolDeskSetup $currentSetup $options "upgrade-2.3.0-to-$env:RELEASE_VERSION"
$portable = Join-Path $env:RUNNER_TEMP 'PoolDesk ZIP'
Expand-Archive "./artifacts/PoolDesk-$env:RELEASE_VERSION-win-x64.zip" -DestinationPath $portable
if ((Get-FileHash $installed).Hash -ne (Get-FileHash "$portable/PoolDesk.exe").Hash) { throw 'Setup / portable mismatch' }
Test-PoolDeskWindow $installed $env:RELEASE_VERSION 'installed'
Test-PoolDeskWindow "$portable/PoolDesk.exe" $env:RELEASE_VERSION 'zip'
foreach ($item in $before) { if ($item.Hash -ne (Get-FileHash -LiteralPath $item.Path).Hash) { throw "Upgrade changed $($item.Path)" } }
Write-Output "Verified 2.3.0 upgrade, ZIP and Setup launch, and profile and collection bytes."

# Exercise the immediately preceding public release with the same saved projects and collection.
$previous = Join-Path $env:RUNNER_TEMP 'PoolDesk-2.5.0-Setup.exe'
gh release download v2.5.0 --pattern 'PoolDesk-2.5.0-Setup.exe' --dir $env:RUNNER_TEMP
if ($LASTEXITCODE -or (Get-FileHash -LiteralPath $previous).Hash -ne 'B02D32E1F9A7C6F068919F206984B03B345DFAC92226103BD708661F1786775B') { throw '2.5.0 setup verification failed' }
Invoke-PoolDeskSetup $previous $options '2.5.0'
if ((Get-Item $installed).VersionInfo.ProductVersion -notlike '2.5.0*') { throw '2.5.0 installation failed' }
Test-PoolDeskWindow $installed '2.5.0' 'installed'
Invoke-PoolDeskSetup $currentSetup $options "upgrade-2.5.0-to-$env:RELEASE_VERSION"
if ((Get-FileHash $installed).Hash -ne (Get-FileHash "$portable/PoolDesk.exe").Hash) { throw '2.5.0 upgrade binary mismatch' }
Test-PoolDeskWindow $installed $env:RELEASE_VERSION 'upgrade'
foreach ($item in $before) { if ($item.Hash -ne (Get-FileHash -LiteralPath $item.Path).Hash) { throw "2.5.0 upgrade changed $($item.Path)" } }
Write-Output "Verified 2.5.0 upgrade, settings, project, history, jobs and collection bytes."
