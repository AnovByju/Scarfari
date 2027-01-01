param([switch]$Smoke)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$engine = Join-Path $root 'runtime\engine'
$required = 'WebKit2.dll','WebKitWebProcess.exe','WebKitNetworkProcess.exe'
foreach ($file in $required) {
    if (!(Test-Path -LiteralPath (Join-Path $engine $file) -PathType Leaf)) {
        throw "Missing $file. Stage the pinned WebKit Windows runtime (ENGINE.md)."
    }
}
$out = Join-Path $root 'bin\Release\net10.0-windows'
dotnet build (Join-Path $root 'Scarfari.csproj') -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'Scarfari build failed.' }
Get-ChildItem -LiteralPath $engine -File | Copy-Item -Destination $out -Force
$app = Join-Path $out 'Scarfari.exe'
if (!$Smoke) { Start-Process -FilePath $app -WorkingDirectory $out; return }
$results = Join-Path $root 'TestResults'
New-Item -Path $results -ItemType Directory -Force | Out-Null
$result = Join-Path $results ("smoke-" + [guid]::NewGuid() + ".txt")
$quoted = '"'+$result+'"'
$p = Start-Process -FilePath $app -WorkingDirectory $out -ArgumentList @('--smoke', $quoted) -WindowStyle Hidden -PassThru
if (!$p.WaitForExit(50000)) { $p.Kill(); throw 'Scarfari smoke test timed out.' }
if (Test-Path -LiteralPath $result) { Get-Content -LiteralPath $result }
if ($p.ExitCode -ne 0 -or !(Test-Path -LiteralPath $result)) {
    throw "Scarfari smoke test failed (process exit $($p.ExitCode))."
}
