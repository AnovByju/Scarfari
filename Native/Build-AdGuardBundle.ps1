param(
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$Engine=(Join-Path $PSScriptRoot '..\TestResults\webkit-native-build\engine-rel')
)
$ErrorActionPreference='Stop'
$engine=(Resolve-Path -LiteralPath $Engine).Path
$headers=Join-Path $engine 'WebKit\Headers'
$library=Join-Path $engine 'lib\WebKit2.lib'
if(!(Test-Path -LiteralPath (Join-Path $headers 'WebKit\WKBundle.h')) -or !(Test-Path -LiteralPath $library)){
    throw 'The pinned WebKit SDK headers and import library are required.'
}
$out=[IO.Path]::GetFullPath($OutputDirectory)
[IO.Directory]::CreateDirectory($out)|Out-Null
$source=Join-Path $PSScriptRoot 'ScarfariAdGuardBundle.cpp'
if(!(Get-Command cl.exe -ErrorAction SilentlyContinue)){
    $vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $install=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if(!$install){throw 'Visual Studio C++ Build Tools are required.'}
    $vcvars=Join-Path $install 'VC\Auxiliary\Build\vcvars64.bat'
    $envLines=& cmd.exe /d /c ('"' + $vcvars + '" && set')
    if($LASTEXITCODE){throw 'Could not initialize the x64 C++ tools.'}
    foreach($line in $envLines){ $i=$line.IndexOf('='); if($i -gt 0){[Environment]::SetEnvironmentVariable($line.Substring(0,$i),$line.Substring($i+1),'Process')} }
}
$bin=Join-Path $out 'ScarfariAdGuardBundle.dll'
$obj=Join-Path $out 'ScarfariAdGuardBundle.obj'
& cl.exe /nologo /std:c++20 /O2 /EHsc /MT /LD /W4 "/I$headers" "/I$engine\JavaScriptCore\Headers" "/Fo$obj" $source /link "/OUT:$bin" $library
if($LASTEXITCODE){throw 'Could not compile the Scarfari injected bundle.'}
Write-Output $bin
