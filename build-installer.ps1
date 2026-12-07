<#
 Via.Verba: zostavi obycajnu verziu (ZIP) aj instalator (Inno Setup 7.1).
 Spustit na Windows v koreni repozitara:  powershell -ExecutionPolicy Bypass -File .\build-installer.ps1
 Potrebne: .NET 8 SDK, Inno Setup 7 (winget install --id JRSoftware.InnoSetup.7 -e)
 Vystup v priecinku publish:  ViaVerba-<verzia>-win-x64.zip  a  ViaVerba-<verzia>-setup.exe
#>
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$pub = Join-Path $root 'publish'
$app = Join-Path $pub 'ViaVerba'
if (Test-Path $app) { Remove-Item $app -Recurse -Force }
dotnet publish (Join-Path $root 'src\ViaVerba.App') -c Release -r win-x64 --self-contained true -o $app
New-Item -ItemType Directory -Force (Join-Path $app 'tools') | Out-Null
Copy-Item (Join-Path $root 'tools\Zisti-ODMS-nastavenia.ps1') (Join-Path $app 'tools') -Force

$ver = (Get-Item (Join-Path $app 'ViaVerba.exe')).VersionInfo.ProductVersion
$zip = Join-Path $pub "ViaVerba-$ver-win-x64.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $app -DestinationPath $zip
Write-Host "ZIP: $zip"

$iscc = @(
  $env:ISCC,
  "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
  "$env:ProgramFiles\Inno Setup 7 (x64)\ISCC.exe",
  "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
  "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) { Write-Warning "Inno Setup 7 sa nenasiel. Nainstalujte ho (winget install --id JRSoftware.InnoSetup.7 -e) a spustite znova."; exit 1 }
& $iscc (Join-Path $root 'installer\ViaVerba.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC skoncil chybou $LASTEXITCODE" }
Write-Host "Instalator: $(Join-Path $pub "ViaVerba-$ver-setup.exe")"
