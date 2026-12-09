param([switch]$Installer, [switch]$NoRestore, [string]$Compiler, [string]$CertificateThumbprint)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$releaseVersion = ([xml](Get-Content -Raw -LiteralPath .\Directory.Build.props)).Project.PropertyGroup.Version
function Sign-ReleaseFile([string]$Path) {
    if (-not $CertificateThumbprint) { return }
    $cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Where-Object Thumbprint -EQ $CertificateThumbprint | Select-Object -First 1
    if (-not $cert -or -not $cert.HasPrivateKey) { throw 'Code-signing certificate with private key not found' }
    $signed = Set-AuthenticodeSignature -LiteralPath $Path -Certificate $cert -HashAlgorithm SHA256
    if ($signed.Status -ne 'Valid') { throw "Signature failed: $($signed.Status)" }
}
$publishRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'artifacts\portable'))
$allowedRoot = [IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\') + '\'
if (-not $publishRoot.StartsWith($allowedRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid publish path' }
if (Test-Path -LiteralPath $publishRoot) { Remove-Item -LiteralPath $publishRoot -Recurse -Force }
[string[]]$restoreArgs = @()
if ($NoRestore) { $restoreArgs += '--no-restore' }
dotnet publish .\PoolDesk.csproj -c Release -r win-x64 --self-contained true -o .\artifacts\portable @restoreArgs
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
Sign-ReleaseFile .\artifacts\portable\PoolDesk.exe
Copy-Item assets/PoolDesk.ico "./artifacts/portable/PoolDesk-$releaseVersion.ico"
Copy-Item LICENSE,README.md,THIRD-PARTY-NOTICES.md .\artifacts\portable
New-Item -ItemType Directory -Force .\artifacts\portable\licenses\dotnet | Out-Null
Copy-Item third_party\licenses\* .\artifacts\portable\licenses -Recurse -Force
Copy-Item third_party\LICENSE-rosu-pp-ffi.txt .\artifacts\portable\licenses -Force
Copy-Item third_party\dotnet\* .\artifacts\portable\licenses\dotnet -Recurse -Force
Copy-Item RELEASE-NOTES.md,TEST-REPORT.md .\artifacts\portable
$depFile = Get-ChildItem .\bin\Release\net10.0-windows\win-x64 -Filter 'PoolDesk.deps.json' | Select-Object -First 1
$deps = Get-Content -Raw -LiteralPath $depFile.FullName | ConvertFrom-Json
$packages = @($deps.libraries.PSObject.Properties | ForEach-Object {
    $pair = $_.Name -split '/',2
    [ordered]@{type='library';name=$pair[0];version=$pair[1]}
}) + @([ordered]@{type='library';name='rosu-pp-ffi';version='0.1.3';hashes=@(@{alg='SHA-256';content=(Get-FileHash third_party/rosu_pp_ffi.dll).Hash.ToLowerInvariant()})})
$manifest = [ordered]@{bomFormat='CycloneDX';specVersion='1.5';version=1;metadata=@{component=@{type='application';name='PoolDesk';version=$releaseVersion}};components=$packages}
$manifest | ConvertTo-Json -Depth 8 | Set-Content .\artifacts\portable\components.cdx.json -Encoding utf8
[ordered]@{version=$releaseVersion;sdk=(dotnet --version);runtime=$deps.runtimeTarget.name;platform='win-x64';exeSha256=(Get-FileHash .\artifacts\portable\PoolDesk.exe).Hash.ToLowerInvariant()} | ConvertTo-Json | Set-Content .\artifacts\portable\build-info.json -Encoding utf8
Compress-Archive -Path .\artifacts\portable\* -DestinationPath ".\artifacts\PoolDesk-$releaseVersion-win-x64.zip" -Force
if ($Installer) {
    if (-not $Compiler) { $Compiler = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe' }
    if (-not (Test-Path -LiteralPath $Compiler)) { throw 'Install Inno Setup 6, or pass -Compiler with the full path to ISCC.exe' }
    & $Compiler "/DAppVersion=$releaseVersion" .\installer\PoolDesk.iss
    if ($LASTEXITCODE -ne 0) { throw 'Installer build failed' }
    Sign-ReleaseFile ".\artifacts\PoolDesk-$releaseVersion-Setup.exe"
}
$releaseFiles = @("PoolDesk-$releaseVersion-win-x64.zip")
if ($Installer) { $releaseFiles += "PoolDesk-$releaseVersion-Setup.exe" }
$releaseFiles | ForEach-Object { Get-Item -LiteralPath (Join-Path .\artifacts $_) } | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name
} | Set-Content .\artifacts\SHA256SUMS.txt -Encoding ascii
