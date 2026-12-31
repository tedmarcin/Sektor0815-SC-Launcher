#requires -Version 7.4
param([string]$Manifest, [string]$Staged, [switch]$Preview)
$ErrorActionPreference = 'Stop'
if ($Manifest) { $Manifest = (Resolve-Path -LiteralPath $Manifest).Path }
if ($Staged) {
    if (!$Manifest) { throw 'The staged test requires an export manifest.' }
    $Staged = (Resolve-Path -LiteralPath $Staged).Path
}
Push-Location -LiteralPath $PSScriptRoot
try {
    $sdk = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin'
    $packer = Get-ChildItem -Path "$sdk\10.*\x64\makeappx.exe" | Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1
    if (!$packer) { throw 'Install Windows 10 or 11 SDK (MakeAppx).' }
    $version = ([xml](Get-Content 'SektorLauncher.csproj' -Raw)).Project.PropertyGroup.Version
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid version number.' }
    $dest = Join-Path $PSScriptRoot 'build\Store'
    $media = [IO.Directory]::CreateDirectory((Join-Path $dest 'Screenshots')).FullName
    # Never reuse a previous publish folder. Only the release payload is packaged.
    $run = Join-Path $dest ([guid]::NewGuid().ToString('N'))
    $test = Join-Path $run 'Test'
    $app = Join-Path $run 'App'
    $report = Join-Path $run 'tests.log'
    function Publish-StoreFiles([string]$Path, [string]$Tools) {
        dotnet publish SektorLauncher.csproj -c Release -o $Path -p:DebugType=None -p:StoreBuild=true "-p:StoreTest=$Tools" --ignore-failed-sources
        if ($LASTEXITCODE -ne 0) { throw 'Store build failed.' }
    }
    Publish-StoreFiles $test 'true'
    $exe = Join-Path $test 'SektorLauncher.exe'
    $arguments = '--selftest "' + $report + '"'
    if ($Manifest) { $arguments += ' "' + $Manifest + '"' }
    if ($Staged) { $arguments += ' "' + $Staged + '"' }
    $result = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
    if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report }
    if ($result.ExitCode -ne 0 -or !(Select-String -Quiet -SimpleMatch 'standalone updater excluded' -LiteralPath $report)) {
        if (Test-Path -LiteralPath "$report.log") { Get-Content -LiteralPath "$report.log" }
        throw 'Store self-test failed.'
    }
    if ($Preview) {
        foreach ($code in 'en','de','pl') {
            $shot = Join-Path $media "$code.png"
            $result = Start-Process -FilePath $exe -ArgumentList ('--preview "' + $shot + '" ' + $code) -WindowStyle Hidden -PassThru -Wait
            if ($result.ExitCode -ne 0) { throw "Preview failed for $code." }
        }
    }
    Publish-StoreFiles $app 'false'
    $pe = [System.Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead((Join-Path $app 'SektorLauncher.dll')))
    try {
        $metadata = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        $types = foreach ($handle in $metadata.TypeDefinitions) { $metadata.GetString($metadata.GetTypeDefinition($handle).Name) }
        $methods = foreach ($handle in $metadata.MethodDefinitions) { $metadata.GetString($metadata.GetMethodDefinition($handle).Name) }
        if ('AppRelease' -in $types -or 'Checks' -in $types -or 'GameFiles' -notin $types -or
            'StartSetup' -in $methods -or 'CheckLauncher' -in $methods -or 'InstallLauncher' -in $methods) { throw 'Unexpected Store payload.' }
    } finally { $pe.Dispose() }
    if ((Get-ChildItem $app -File -Recurse -Include *.pfx,*.ini,*.zip,*.log,*.pdb,*.key,*.pem) -or
        (Get-ChildItem $app -File -Recurse -Filter *.exe | Where-Object { $_.Name -notin 'SektorLauncher.exe','createdump.exe' })) { throw 'Unexpected files in package.' }
    Copy-Item -LiteralPath 'LICENSE' -Destination (Join-Path $app 'LICENSE.txt')
    $template = Get-Content -LiteralPath 'store\AppxManifest.xml' -Raw
    $template.Replace('__VERSION__', "$version.0") | Set-Content -LiteralPath (Join-Path $app 'AppxManifest.xml') -Encoding utf8NoBOM
    & .\store\New-Logos.ps1 -Destination (Join-Path $app 'Assets') -Listing $media
    $msix = Join-Path $dest "Sektor0815-SC-Launcher-$version-x64.msix"
    & $packer.FullName pack /o /h SHA256 /d $app /p $msix | Out-File (Join-Path $run 'pack.log')
    if ($LASTEXITCODE -ne 0) { Get-Content (Join-Path $run 'pack.log') -Tail 10; throw 'MakeAppx failed.' }
    $sha = (Get-FileHash -LiteralPath $msix -Algorithm SHA256).Hash.ToLowerInvariant()
    "$sha  $(Split-Path $msix -Leaf)" | Set-Content -LiteralPath "$msix.sha256" -Encoding ascii
    $app | Set-Content -LiteralPath (Join-Path $dest 'latest-package.txt')
    Get-Item -LiteralPath $msix | Select-Object FullName,Length
} finally {
    Pop-Location
}
