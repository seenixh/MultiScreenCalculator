<#
.SYNOPSIS
  Builds the release files for Multi-Screen Calculator into .\dist:
    MultiScreenCalc.exe                        standalone app (.NET included, no install needed)
    MultiScreenCalculator-Setup-<ver>.exe      Inno Setup installer
    MultiScreenCalculator-Setup-<ver>.exe.sha256   (versions before 1.5.0 check it; later ones use GitHub's own)
  Installed copies update with the installer, stand-alone copies with MultiScreenCalc.exe: attach all three to the
  GitHub release with these names. -TestInstaller also makes dist\test\MultiScreenCalculator-Setup-<ver>-TEST.exe, for
  trying updates without touching a real install (see installer\MultiScreenCalculator.iss).

.EXAMPLE
  .\tools\build-release.ps1            # uses the <Version> from the .csproj
  .\tools\build-release.ps1 -Version 1.1.0
  .\tools\build-release.ps1 -TestInstaller
#>
param(
    [string]$Version,
    [string]$Iscc,
    [switch]$TestInstaller
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root 'src\MultiScreenCalc\MultiScreenCalc.csproj'
$dist = Join-Path $root 'dist'

if (-not $Version) {
    $Version = ([xml](Get-Content $proj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
}
if (-not $Version) { throw 'No version given and none found in the .csproj.' }

if (-not $Iscc) {
    $candidates = @(
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
    )
    $Iscc = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Iscc -or -not (Test-Path $Iscc)) { throw 'Inno Setup (ISCC.exe) not found. Install Inno Setup 6 or pass -Iscc <path>.' }

Write-Host "Building Multi-Screen Calculator $Version" -ForegroundColor Cyan
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory $dist | Out-Null

# 1. Self-contained single-file app
dotnet publish $proj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -p:Version=$Version -o $dist -nologo
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

# 2. Run the built-in checks against the published exe
$testLog = Join-Path $env:TEMP "MultiScreenCalc-selftest.txt"
$p = Start-Process (Join-Path $dist 'MultiScreenCalc.exe') -ArgumentList '--selftest', "`"$testLog`"" -Wait -PassThru
Get-Content $testLog | Select-Object -First 1 | Write-Host
if ($p.ExitCode -ne 0) { Get-Content $testLog | Write-Host; throw 'Self-test failed.' }

# 3. Installer
& $Iscc "/DAppVersion=$Version" (Join-Path $root 'installer\MultiScreenCalculator.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed.' }
if ($TestInstaller) {
    & $Iscc "/DAppVersion=$Version" /DTestBuild "/O$(Join-Path $dist 'test')" (Join-Path $root 'installer\MultiScreenCalculator.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed (test installer).' }
}

# 4. Checksum
$setup = Join-Path $dist "MultiScreenCalculator-Setup-$Version.exe"
$hash = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -Path "$setup.sha256" -Value "$hash  $(Split-Path -Leaf $setup)" -Encoding ascii -NoNewline

Get-ChildItem $dist -File | Where-Object { $_.Name -notlike '*.pdb' } |
    ForEach-Object { '{0,-48} {1,8:N1} MB' -f $_.Name, ($_.Length / 1MB) } | Write-Host
