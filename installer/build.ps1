# Crea artifacts\ScreenTranslator-<versione>-x64.msi
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$artifacts = Join-Path $root 'artifacts'
$publish = Join-Path $artifacts 'publish'

# I file di una pubblicazione precedente finirebbero nell'installer.
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }

dotnet publish "$root\src\Translator" -c Release -r win-x64 --self-contained -p:DebugType=none -o $publish
if ($LASTEXITCODE) { throw 'Pubblicazione non riuscita.' }
dotnet build "$PSScriptRoot\Installer.wixproj" -c Release -o $artifacts
if ($LASTEXITCODE) { throw 'Creazione installer non riuscita.' }
Get-ChildItem $artifacts -Filter *.msi | ForEach-Object { '{0}  ({1:N0} MB)' -f $_.FullName, ($_.Length / 1MB) }
