param([Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference='Stop'
$version='8.30.0'
$expected='54FE94F644B832DD08E8C3A5915EFB3BFA862386D59FB27CA0792CB687A83573'
New-Item -ItemType Directory -Path $Destination -Force | Out-Null
$zip=Join-Path $Destination "gitleaks_${version}_windows_x64.zip"
Invoke-WebRequest -Uri "https://github.com/gitleaks/gitleaks/releases/download/v$version/gitleaks_${version}_windows_x64.zip" -OutFile $zip -TimeoutSec 90
if((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $expected){throw 'Pinned Gitleaks archive checksum mismatch; refusing to execute.'}
Expand-Archive -LiteralPath $zip -DestinationPath $Destination -Force
$exe=Join-Path $Destination 'gitleaks.exe'
if(!(Test-Path -LiteralPath $exe)){throw 'Gitleaks executable missing'}
Write-Output $exe
