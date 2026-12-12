# Dedicated, disposable Actions runner only. Never seed a developer's real local profile.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Requires an isolated GitHub-hosted Windows runner' }
$old = Join-Path $env:RUNNER_TEMP 'PoolDesk-2.3.0-Setup.exe'
gh release download v2.3.0 --pattern 'PoolDesk-2.3.0-Setup.exe' --dir $env:RUNNER_TEMP
if ($LASTEXITCODE -or (Get-FileHash $old).Hash -ne '4EE1B3954FAD8EF00257F69CF614E1120A76AD92961FD3E5EE039887005E0E61') { throw '2.3.0 setup verification failed' }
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
@{ Id=$id; Name='Upgrade'; Schema=1; Players=@(@{Id=[guid]::NewGuid().ToString('N');Name='Player'}) } | ConvertTo-Json -Depth 8 | Set-Content "$profileDir/Projects/$id.json"
@{ Id=$id; State='Completed'; Pool='Cup'; Root=$game; Collection='A&B' } | ConvertTo-Json | Set-Content "$profileDir/History/$id.json"
@{ Id=$id; State='Completed'; Name='Cup'; Root=$game; Collection='A&B' } | ConvertTo-Json | Set-Content "$profileDir/Jobs/$id.json"
$files = @(Get-ChildItem $profileDir -Recurse -File) + @(Get-Item "$game/collection.db")
$before = $files | Get-FileHash
$next = Start-Process "./artifacts/PoolDesk-$env:RELEASE_VERSION-Setup.exe" -ArgumentList $options -WindowStyle Hidden -Wait -PassThru
$portable = Join-Path $env:RUNNER_TEMP 'PoolDesk ZIP'
Expand-Archive "./artifacts/PoolDesk-$env:RELEASE_VERSION-win-x64.zip" -DestinationPath $portable
if ($next.ExitCode -or (Get-FileHash $installed).Hash -ne (Get-FileHash "$portable/PoolDesk.exe").Hash) { throw 'Setup / portable mismatch' }
foreach ($app in @($installed, "$portable/PoolDesk.exe")) {
    $proc = Start-Process $app -PassThru
    $until = [DateTime]::UtcNow.AddSeconds(60)
    do {
        Start-Sleep -Milliseconds 300
        $proc.Refresh()
        if ($proc.HasExited) { throw "Unexpected exit of $app" }
    } until ($proc.MainWindowTitle -like "PoolDesk $env:RELEASE_VERSION*" -or [DateTime]::UtcNow -gt $until)
    if ($proc.MainWindowTitle -notlike "PoolDesk $env:RELEASE_VERSION*") { throw 'Main window did not appear' }
    if (-not $proc.CloseMainWindow() -or -not $proc.WaitForExit(15000) -or $proc.ExitCode) { throw 'Application did not exit cleanly' }
}
foreach ($item in $before) { if ($item.Hash -ne (Get-FileHash -LiteralPath $item.Path).Hash) { throw "Upgrade changed $($item.Path)" } }
Write-Output "Verified 2.3.0 upgrade, ZIP and Setup launch, and profile and collection bytes."
