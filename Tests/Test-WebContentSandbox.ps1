# Experimental staging-only probe. Requires PowerShell 7 on Windows.
param(
    [Parameter(Mandatory=$true)][string]$CandidateApp,
    [Parameter(Mandatory=$true)][string]$WorkDirectory
)
$ErrorActionPreference='Stop'
if (!$IsWindows) { throw 'Windows test computer required.' }
$source=(Resolve-Path -LiteralPath $CandidateApp).Path
$work=[IO.Path]::GetFullPath($WorkDirectory)
if (Test-Path -LiteralPath $work) { throw 'A fresh staging directory is required.' }
if ($work.StartsWith($source.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or $work -eq $source) {
    throw 'Staging directory must be separate from the candidate.'
}
$required=@('Scarfari.exe','WebKit2.dll','WebKitWebProcess.exe','WebKitNetworkProcess.exe')
foreach ($name in $required) {
    if (!(Test-Path -LiteralPath (Join-Path $source $name) -PathType Leaf)) { throw "Candidate is missing $name" }
}
if ((Get-Item -LiteralPath $source).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Candidate is a reparse point.' }
if (Get-ChildItem -LiteralPath $source -Recurse -Force | Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint} | Select-Object -First 1) {
    throw 'Candidate contains reparse points.'
}
New-Item -ItemType Directory -Path $work | Out-Null
$app=Join-Path $work 'app'
Copy-Item -LiteralPath $source -Destination $app -Recurse
$exe=Join-Path $app 'Scarfari.exe'
$webExe=Join-Path $app 'WebKitWebProcess.exe'
$report=Join-Path $work 'navigation-fixture.txt'
$tokenReport=Join-Path $work 'renderer-tokens.json'
$stdoutReport=Join-Path $work 'fixture-stdout.txt'
$stderrReport=Join-Path $work 'fixture-stderr.txt'
$profile='Scarfari.SandboxTest.'+[Guid]::NewGuid().ToString('N')
# All process and token queries are read-only and scoped to the just-launched fixture.
Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
public static class ScarfariSandboxProbe {
    [DllImport("userenv.dll", CharSet=CharSet.Unicode)]
    static extern int CreateAppContainerProfile(string name, string display, string desc, IntPtr caps, uint count, out IntPtr sid);
    [DllImport("userenv.dll", CharSet=CharSet.Unicode)]
    public static extern int DeleteAppContainerProfile(string name);
    [DllImport("advapi32.dll")] static extern IntPtr FreeSid(IntPtr sid);
    [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr OpenProcess(uint access,bool inherit,int pid);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool QueryFullProcessImageName(IntPtr p,uint flags,StringBuilder path,ref uint size);
    [DllImport("advapi32.dll",SetLastError=true)]
    static extern bool OpenProcessToken(IntPtr p,uint access,out IntPtr token);
    [DllImport("advapi32.dll",SetLastError=true)]
    static extern bool GetTokenInformation(IntPtr token,int cls,IntPtr data,uint size,out uint length);

    public static string Create(string name) {
        IntPtr sid;
        int hr=CreateAppContainerProfile(name,name,"Disposable Scarfari staging probe",IntPtr.Zero,0,out sid);
        if(hr!=0) throw new InvalidOperationException("CreateAppContainerProfile HRESULT=0x"+hr.ToString("X8"));
        try {return new SecurityIdentifier(sid).Value;} finally {if(sid!=IntPtr.Zero)FreeSid(sid);}
    }
    static IntPtr Query(IntPtr token,int cls,out uint length) {
        GetTokenInformation(token,cls,IntPtr.Zero,0,out length);
        if(length==0 || Marshal.GetLastWin32Error()!=122) throw new Win32Exception(Marshal.GetLastWin32Error());
        IntPtr data=Marshal.AllocHGlobal(checked((int)length));
        if(!GetTokenInformation(token,cls,data,length,out length)) {
            int err=Marshal.GetLastWin32Error(); Marshal.FreeHGlobal(data); throw new Win32Exception(err);
        }
        return data;
    }
    public static string[] Inspect(int pid,string expectedPath) {
        IntPtr p=OpenProcess(0x1000,false,pid);
        if(p==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
        try {
            uint size=32768;
            var path=new StringBuilder((int)size);
            if(!QueryFullProcessImageName(p,0,path,ref size))throw new Win32Exception(Marshal.GetLastWin32Error());
            if(!String.Equals(path.ToString(),expectedPath,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Unexpected renderer image path");
            IntPtr token;
            if(!OpenProcessToken(p,8,out token))throw new Win32Exception(Marshal.GetLastWin32Error());
            try {
                uint len; int isContainer; string sid=""; int caps;
                IntPtr data=Query(token,29,out len);
                try {isContainer=Marshal.ReadInt32(data);} finally {Marshal.FreeHGlobal(data);}
                data=Query(token,31,out len);
                try {var ptr=Marshal.ReadIntPtr(data); if(ptr!=IntPtr.Zero)sid=new SecurityIdentifier(ptr).Value;} finally {Marshal.FreeHGlobal(data);}
                data=Query(token,30,out len);
                try {caps=Marshal.ReadInt32(data);} finally {Marshal.FreeHGlobal(data);}
                return new[]{isContainer.ToString(),sid,caps.ToString()};
            } finally {CloseHandle(token);}
        } finally {CloseHandle(p);}
    }
}
'@
$old=@{}
$envs=@{
    SCARFARI_WEB_SANDBOX_PROFILE=$profile
    SCARFARI_ISOLATED_PREVIEW='1'
    SCARFARI_TEST_PROFILE='1'
    SCARFARI_PREVIEW_KEEP_SIGNIN=''
    SCARFARI_QA_LOGIN_WINDOWS='1'
    SCARFARI_QA_OFFSCREEN_VIDEO='1'
    GST_REGISTRY_UPDATE='no'
}
# Clear other fixture switches to prevent accidentally selecting a public-site test.
foreach ($item in Get-ChildItem Env:) {
    if ($item.Name.StartsWith('SCARFARI_QA_') -and !$envs.ContainsKey($item.Name)) {$envs[$item.Name]=$null}
}
$results=[Collections.Generic.List[object]]::new()
$seen=[Collections.Generic.HashSet[int]]::new()
$sid=$null;$p=$null;$profileCreated=$false;$failure=$null
try {
    $sid=[ScarfariSandboxProbe]::Create($profile)
    $profileCreated=$true
    & icacls.exe $app /grant "*${sid}:(OI)(CI)(RX)" /T /Q | Out-Null
    if ($LASTEXITCODE -ne 0){throw 'Could not grant the sandbox SID read/execute on the disposable app copy.'}
    foreach($key in $envs.Keys){
        $old[$key]=[Environment]::GetEnvironmentVariable($key,'Process')
        [Environment]::SetEnvironmentVariable($key,$envs[$key],'Process')
    }
    $p=Start-Process -FilePath $exe -WorkingDirectory $app -ArgumentList @('--navigation-check',('"'+$report+'"')) -WindowStyle Hidden -RedirectStandardOutput $stdoutReport -RedirectStandardError $stderrReport -PassThru
    $timer=[Diagnostics.Stopwatch]::StartNew()
    while(!$p.HasExited -and $timer.Elapsed.TotalSeconds -lt 90) {
        $id=$p.Id
        foreach($child in @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$id AND Name='WebKitWebProcess.exe'")){
            $rendererPid=[int]$child.ProcessId
            if(!$seen.Add($rendererPid)){continue}
            try{
                $values=[ScarfariSandboxProbe]::Inspect($rendererPid,$webExe)
                $ok=$values[0] -eq '1' -and $values[1] -eq $sid -and $values[2] -eq '0'
                $results.Add([pscustomobject]@{PID=$rendererPid;AppContainer=$values[0];ExpectedSid=($values[1] -eq $sid);CapabilityCount=$values[2];Pass=$ok})
                if(!$ok){throw 'Actual WebContent renderer token did not match the experimental policy.'}
            }catch{
                $results.Add([pscustomobject]@{PID=$rendererPid;Pass=$false;Error=$_.Exception.Message})
                throw
            }
        }
        Start-Sleep -Milliseconds 150
        $p.Refresh()
    }
    if(!$p.HasExited){throw 'Synthetic navigation fixture timed out.'}
    if($seen.Count -eq 0){throw 'No actual WebContent renderer was observed.'}
    if($p.ExitCode -ne 0 -or !(Test-Path -LiteralPath $report) -or (Get-Content -LiteralPath $report -Raw) -notmatch '(?m)^PASS'){
        throw 'Synthetic navigation fixture failed. Inspect fixture output.'
    }
}catch{$failure=$_.Exception.Message}
finally {
    if($null -ne $p -and !$p.HasExited){try{$p.Kill($true); $p.WaitForExit(10000)|Out-Null}catch{if(!$failure){$failure='Could not stop the isolated fixture.'}}}
    foreach($key in $old.Keys){[Environment]::SetEnvironmentVariable($key,$old[$key],'Process')}
    if($profileCreated){
        & icacls.exe $app /remove:g "*$sid" /T /Q | Out-Null
        if($LASTEXITCODE -ne 0 -and !$failure){$failure='Could not remove disposable app ACL.'}
        $hr=[ScarfariSandboxProbe]::DeleteAppContainerProfile($profile)
        if($hr -ne 0 -and !$failure){$failure='Could not remove disposable AppContainer profile.'}
    }
    $evidence=[ordered]@{
        Pass=(!$failure -and $seen.Count -gt 0)
        Scope='Experimental WebContent token + functional navigation only'
        CandidateExeHash=(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
        EngineHash=(Get-FileHash -LiteralPath (Join-Path $app 'WebKit2.dll') -Algorithm SHA256).Hash
        RendererExeHash=(Get-FileHash -LiteralPath $webExe -Algorithm SHA256).Hash
        Renderers=$results.ToArray()
        Failure=$failure
    }
    $evidence | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $tokenReport -Encoding utf8
}
# Only print bounded synthetic-run evidence on a disposable hosted Windows
# runner. Locally, the original reports remain in staging for private review.
if($env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted'){
    if($null -ne $p -and $p.HasExited){Write-Output "Navigation fixture process exit code: $($p.ExitCode)"}
    Write-Output "Observed renderers: $($seen.Count); token evidence:"
    Get-Content -LiteralPath $tokenReport -Tail 70 | ForEach-Object {Write-Output ("fixture: " + $_.Substring(0,[Math]::Min($_.Length,1200)))}
    foreach($path in @($report,$stdoutReport,$stderrReport)){
        Write-Output "Fixture evidence: $([IO.Path]::GetFileName($path))"
        if(Test-Path -LiteralPath $path){
            Get-Content -LiteralPath $path -Tail 40 | ForEach-Object {Write-Output ("fixture: " + $_.Substring(0,[Math]::Min($_.Length,1200)))}
        }else{Write-Output 'Fixture report not created.'}
    }
}
if($failure){throw $failure}
Write-Output 'PASS: experimental WebContent token and synthetic navigation. Not a complete sandbox qualification.'
