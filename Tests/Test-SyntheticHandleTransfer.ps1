$ErrorActionPreference='Stop'
if(!$IsWindows -or $env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted'){throw 'Disposable Windows runner only'}
$work=Join-Path $env:RUNNER_TEMP ('ScarfariHandleProbe-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work|Out-Null
$profile='Scarfari.HandleProbe.'+[Guid]::NewGuid().ToString('N')
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Security.Principal;
public static class HandleProbeProfile {
  [DllImport("userenv.dll",CharSet=CharSet.Unicode)] static extern int CreateAppContainerProfile(string n,string d,string desc,IntPtr c,uint count,out IntPtr sid);
  [DllImport("userenv.dll",CharSet=CharSet.Unicode)] public static extern int DeleteAppContainerProfile(string n);
  [DllImport("advapi32.dll")] static extern IntPtr FreeSid(IntPtr sid);
  public static string Create(string n) {IntPtr sid;int hr=CreateAppContainerProfile(n,n,"Disposable synthetic handle transfer test",IntPtr.Zero,0,out sid);
    if(hr!=0)throw new InvalidOperationException("Profile creation failed "+hr);
    try{return new SecurityIdentifier(sid).Value;}finally{FreeSid(sid);}
  }
}
'@
$vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(!$vs){throw 'No C++ toolchain'}
$vcvars=Join-Path ($vs|Select-Object -First 1) 'VC/Auxiliary/Build/vcvars64.bat'
$src=Join-Path $PSScriptRoot 'Test-SyntheticHandleTransfer.cpp'
$exe=Join-Path $work 'HandleProbe.exe'
Push-Location $work
try{
  $cmd='call "'+$vcvars+'" >nul && cl /nologo /W4 /WX /O2 /MT /EHsc /std:c++17 "'+$src+'" /Fe:"'+$exe+'" /link advapi32.lib'
  & cmd.exe /d /s /c $cmd
  if($LASTEXITCODE -ne 0 -or !(Test-Path $exe)){throw 'Native probe compile failed'}
}finally{Pop-Location}
$sid=$null
try{
  $sid=[HandleProbeProfile]::Create($profile)
  & icacls.exe $work /grant "*${sid}:(OI)(CI)(RX)" /T /Q | Out-Null
  if($LASTEXITCODE -ne 0){throw 'Scoped executable ACL failed'}
  & $exe $sid
  if($LASTEXITCODE -ne 0){throw 'Synthetic handle transfer fixture failed'}
}finally{
  if($sid){
    & icacls.exe $work /remove:g "*$sid" /T /Q | Out-Null
    if([HandleProbeProfile]::DeleteAppContainerProfile($profile) -ne 0){throw 'Disposable profile cleanup failed'}
  }
}
