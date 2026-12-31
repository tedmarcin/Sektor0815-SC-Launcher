#requires -Version 7.4
param([string]$Manifest, [switch]$Preview, [string]$Certificate, [uri]$TimestampServer, [string]$Staged, [switch]$SkipSetup)
$ErrorActionPreference = 'Stop'
if ($Manifest) { $Manifest = (Resolve-Path -LiteralPath $Manifest).Path }
if ($Staged) { $Staged = (Resolve-Path -LiteralPath $Staged).Path }
function Set-SektorReleaseSignature([string]$File) {
    if (!$Certificate) {return}
    if ($Certificate -notmatch '^[A-Fa-f0-9]{40}$' -or !$TimestampServer -or $TimestampServer.Scheme -notin 'http','https') {
        throw 'Provide the certificate thumbprint and timestamp server.'
    }
    $cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$Certificate"
    $result = Set-AuthenticodeSignature -FilePath $File -Certificate $cert -TimestampServer $TimestampServer.AbsoluteUri -HashAlgorithm SHA256
    if ($result.Status -ne 'Valid' -or !$result.TimeStamperCertificate) {throw "Missing signature or timestamp for $File"}
}
Push-Location -LiteralPath $PSScriptRoot
try {
    $compiler = @(
        (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
        (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Inno Setup 6\ISCC.exe'),
        (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs\Inno Setup 6\ISCC.exe')
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
    if (!$SkipSetup -and !$compiler) { throw 'Install Inno Setup 6 or use -SkipSetup.' }
    $version = ([xml](Get-Content -LiteralPath 'SektorLauncher.csproj' -Raw)).Project.PropertyGroup.Version
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid version number.' }
    dotnet publish SektorLauncher.csproj -c Release -o build\Release -p:DebugType=None --ignore-failed-sources
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    $exe = (Get-Item -LiteralPath 'build\Release\SektorLauncher.exe').FullName
    Set-SektorReleaseSignature $exe
    $dir = Join-Path $PSScriptRoot 'build'
    $report = Join-Path $dir ('tests-' + [DateTime]::Now.Ticks + '.log')
    $arguments = '--selftest "' + $report + '"'
    if ($Manifest) { $arguments += ' "' + (Get-Item -LiteralPath $Manifest).FullName + '"' }
    if ($Staged) {
        if (!$Manifest) {throw 'The staged test requires an export manifest.'}
        $arguments += ' "' + (Get-Item -LiteralPath $Staged).FullName + '"'
    }
    $test = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
    if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report }
    if ($test.ExitCode -ne 0) {
        if (Test-Path -LiteralPath "$report.log") { Get-Content -LiteralPath "$report.log" }
        throw 'Self-test failed.'
    }
    if ($Preview) {
        foreach ($code in 'en','de','pl') {
            $shot = Join-Path $dir "preview-$code.png"
            $check = Start-Process -FilePath $exe -ArgumentList ('--preview "' + $shot + '" ' + $code) -WindowStyle Hidden -PassThru -Wait
            if ($check.ExitCode -ne 0) { throw "Preview failed for $code." }
        }
    }
    if ($SkipSetup) { return }
    & $compiler /Qp "/DAppVersion=$version" 'installer\SektorLauncher.iss'
    if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed.' }
    Set-SektorReleaseSignature (Get-Item -LiteralPath "build\Setup\Sektor-Launcher-Setup-$version-x64.exe").FullName
    $setup = Get-Item -LiteralPath "build\Setup\Sektor-Launcher-Setup-$version-x64.exe"
    $sha = (Get-FileHash -LiteralPath $setup.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$sha  $($setup.Name)" | Set-Content -LiteralPath ($setup.FullName + '.sha256') -Encoding ascii
    $setup | Select-Object FullName,Length
} finally {
    Pop-Location
}
