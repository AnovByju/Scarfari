# This uses the real installer generator but a synthetic dummy app.
# Never distribute or mistake the resulting MSI for Scarfari.
$ErrorActionPreference='Stop'
if(!$IsWindows -or $env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted'){
    throw 'Disposable hosted Windows runner required.'
}
$root=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$work=Join-Path $env:RUNNER_TEMP 'ScarfariInstallerSynthetic'
if(Test-Path -LiteralPath $work){throw 'Expected clean test directory'}
if(Test-Path 'HKCU:\Software\Scarfari'){throw 'Existing Scarfari registry keys; refusing installer experiment'}
$profile=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Scarfari'
if(Test-Path -LiteralPath $profile){throw 'Existing Scarfari profile; refusing installer experiment'}
$defaultInstall=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs/Scarfari'
if(Test-Path -LiteralPath $defaultInstall){throw 'Existing Scarfari installation; refusing installer experiment'}
New-Item -ItemType Directory -Path $work,$profile | Out-Null
$sentinel=Join-Path $profile 'synthetic-user-data.txt'
'preserve throughout installer tests' | Set-Content -LiteralPath $sentinel
function CheckExit([string]$action){if($LASTEXITCODE -ne 0){throw "$action failed: $LASTEXITCODE"}}
$tools=Join-Path $work 'wix'
dotnet tool install --tool-path $tools wix --version 5.0.2 --source https://api.nuget.org/v3/index.json
CheckExit 'install WiX tool in disposable folder'
$wix=Join-Path $tools 'wix.exe'
& $wix extension add -g WixToolset.UI.wixext/5.0.2
CheckExit 'get matching UI extension'
$project=Join-Path $work 'fixture'
dotnet new console --name Scarfari --framework net8.0 --no-restore --output $project
CheckExit 'create synthetic project'
Copy-Item -LiteralPath (Join-Path $root 'Assets/Brand/Scarfari.ico') -Destination (Join-Path $project 'Scarfari.ico')
$projPath=Join-Path $project 'Scarfari.csproj'
[xml]$proj=Get-Content -LiteralPath $projPath -Raw
$group=$proj.Project.PropertyGroup
$icon=$proj.CreateElement('ApplicationIcon')
$icon.InnerText='Scarfari.ico'
[void]$group.AppendChild($icon)
$proj.Save($projPath)
'Console.WriteLine("Synthetic installer test app; not Scarfari browser.");' | Set-Content -LiteralPath (Join-Path $project 'Program.cs')
$payload=Join-Path $work 'payload'
dotnet publish $projPath -c Release -r win-x64 --self-contained true -o $payload
CheckExit 'publish synthetic fixture'
foreach($name in @('LICENSE','LICENSE-SCOPE.md','THIRD_PARTY_NOTICES.md','Licenses')){
    Copy-Item -LiteralPath (Join-Path $root $name) -Destination $payload -Recurse
}
$marker=Join-Path $payload 'scarfari-installed.marker'
'fixture A' | Set-Content -LiteralPath $marker
$msiA=Join-Path $work 'package-a/Scarfari-synthetic-A.msi'
& (Join-Path $root 'Installer/Build-Msi.ps1') -Payload $payload -Output $msiA -Wix $wix
if(!(Test-Path -LiteralPath $msiA -PathType Leaf)){throw 'First MSI not created'}
'fixture B' | Set-Content -LiteralPath $marker
$msiB=Join-Path $work 'package-b/Scarfari-synthetic-B.msi'
& (Join-Path $root 'Installer/Build-Msi.ps1') -Payload $payload -Output $msiB -Wix $wix -PackageVersion '1.0.1'
if(!(Test-Path -LiteralPath $msiB -PathType Leaf)){throw 'Second MSI not created'}
# Check actual MSI metadata (do not infer it from the filename).
function MsiProperty([string]$path,[string]$key){
    $installer=New-Object -ComObject WindowsInstaller.Installer
    $db=$installer.GetType().InvokeMember('OpenDatabase','InvokeMethod',$null,$installer,@($path,0))
    $view=$db.GetType().InvokeMember('OpenView','InvokeMethod',$null,$db,@('SELECT `Property`, `Value` FROM `Property`'))
    $view.GetType().InvokeMember('Execute','InvokeMethod',$null,$view,$null)|Out-Null
    while($rec=$view.GetType().InvokeMember('Fetch','InvokeMethod',$null,$view,$null)){
        if($rec.GetType().InvokeMember('StringData','GetProperty',$null,$rec,@(1)) -eq $key){return $rec.GetType().InvokeMember('StringData','GetProperty',$null,$rec,@(2))}
    }
    throw "MSI property missing: $key"
}
if((MsiProperty $msiA 'ProductVersion') -ne '1.0.0' -or (MsiProperty $msiB 'ProductVersion') -ne '1.0.1' -or (MsiProperty $msiB 'ProductName') -notmatch 'Preview'){throw 'Actual preview MSI metadata differs from intended version/channel'}
if((MsiProperty $msiA 'UpgradeCode') -ne (MsiProperty $msiB 'UpgradeCode')){throw 'Upgrade family changed'}
$stableOut=Join-Path $work 'must-not-build/Scarfari-stable.msi'
$blocked=$false
try{& (Join-Path $root 'Installer/Build-Msi.ps1') -Payload $payload -Output $stableOut -Wix $wix -Channel Stable -PackageVersion '1.0.1'}catch{$blocked=$_.Exception.Message -match 'verified runtime and approved signer'}
if(!$blocked -or (Test-Path -LiteralPath $stableOut)){throw 'Stable packaging did not reject missing signer/runtime'}
Write-Output 'PASS: actual preview versions and stable credential gate.'
# Fail-closed manifest test: never substitute this fixture for a release.
$gateDir=Join-Path $work 'manifest-fixture'
$gateApp=Join-Path $gateDir 'app'
$gateGst=Join-Path $gateDir 'gst'
New-Item -ItemType Directory -Path $gateApp,$gateGst | Out-Null
$entries=@()
foreach($n in 1..6){
    $file=Join-Path $gateApp "fixture-$n.txt"
    "synthetic test file $n" | Set-Content -LiteralPath $file
    if($n -le 5){$entries+=((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash+"  app\fixture-$n.txt")}
}
$entries+=$entries[0]
$entries|Set-Content -LiteralPath (Join-Path $gateDir 'release-integrity.sha256')
$gateOutput=& pwsh -NoProfile -NonInteractive -File (Join-Path $root 'Tests/Verify-ReleaseReadiness.ps1') -Candidate $gateDir -GStreamerRuntime $gateGst 2>&1 | Out-String
if($LASTEXITCODE -eq 0 -or $gateOutput -notmatch 'Duplicate integrity entry' -or $gateOutput -notmatch 'Unlisted packaged file: fixture-6.txt'){Write-Output $gateOutput;throw 'Manifest gate did not reject duplicate and unlisted files'}
Write-Output 'PASS: manifest gate rejects duplicate entries and unlisted payload files.'
$custom=Join-Path $work 'custom install with spaces'
$shortcut=Join-Path ([Environment]::GetFolderPath('Programs')) 'Scarfari.lnk'
function InvokeMsi([string]$mode,[string]$msi,[string]$label,[string]$directory=''){
    $log=Join-Path $work "$label.log"
    $arguments="$mode `"$msi`" /qn /norestart /l*v `"$log`""
    if($directory){$arguments+=" INSTALLFOLDER=`"$directory`""}
    $process=Start-Process -FilePath 'msiexec.exe' -ArgumentList $arguments -Wait -PassThru
    if($process.ExitCode -ne 0){
        if(Test-Path -LiteralPath $log){Get-Content -LiteralPath $log -Tail 75 | Write-Output}
        throw "$label MSI exit code $($process.ExitCode)"
    }
    Write-Output "PASS: $label returned 0"
}
function AssertInstalled([string]$directory){
    $exe=Join-Path $directory 'Scarfari.exe'
    if(!(Test-Path -LiteralPath $exe -PathType Leaf)){throw 'Installed executable missing from requested path'}
    if(!(Test-Path -LiteralPath (Join-Path $directory 'coreclr.dll') -PathType Leaf)){throw 'Self-contained runtime missing'}
    if(!(Test-Path -LiteralPath $shortcut -PathType Leaf)){throw 'Start menu shortcut missing'}
    $remembered=Get-ItemPropertyValue -Path 'HKCU:\Software\Scarfari\Installer' -Name 'InstallFolder'
    if($remembered.TrimEnd('\') -ne $directory.TrimEnd('\')){throw 'Installer did not remember the actual install directory'}
    $registration=Get-ItemPropertyValue -Path 'HKCU:\Software\RegisteredApplications' -Name 'Scarfari'
    if($registration -ne 'Software\Scarfari\Capabilities'){throw 'Default-browser capabilities not registered'}
    $command=(Get-Item -LiteralPath 'HKCU:\Software\Classes\Scarfari.URL\shell\open\command').GetValue('')
    if(!$command.Contains($exe,[StringComparison]::OrdinalIgnoreCase)){throw 'Registered browser command has wrong path'}
    $exit=Start-Process -FilePath $exe -WorkingDirectory $directory -PassThru -Wait
    if($exit.ExitCode -ne 0){throw 'Synthetic installed application did not launch'}
    if((Get-Content -LiteralPath $sentinel -Raw).Trim() -ne 'preserve throughout installer tests'){throw 'User-profile sentinel changed'}
}
function AssertRemoved([string]$directory){
    if(Test-Path -LiteralPath $directory){
        Write-Output ('UNINSTALL LEFTOVER DIRECTORY: '+$directory)
        Get-ChildItem -LiteralPath $directory -Force -Recurse | Select-Object -First 40 -ExpandProperty FullName | Write-Output
        throw 'Requested install directory remains after clean uninstall'
    }
    if(Test-Path -LiteralPath $shortcut){throw 'Start menu shortcut remains after uninstall'}
    if(Test-Path 'HKCU:\Software\Classes\Scarfari.URL'){throw 'URL registration remains after uninstall'}
    $registration=(Get-ItemProperty -Path 'HKCU:\Software\RegisteredApplications' -ErrorAction SilentlyContinue).Scarfari
    if($registration){throw 'Default-browser registration remains after uninstall'}
    if((Get-Content -LiteralPath $sentinel -Raw).Trim() -ne 'preserve throughout installer tests'){throw 'User-profile sentinel missing/changed after uninstall'}
}
$active=$null
try{
    InvokeMsi '/i' $msiA 'default-install'
    $active=$msiA
    AssertInstalled $defaultInstall
    InvokeMsi '/x' $msiA 'default-uninstall'
    $active=$null
    AssertRemoved $defaultInstall
    InvokeMsi '/i' $msiA 'custom-install' $custom
    $active=$msiA
    AssertInstalled $custom
    InvokeMsi '/i' $msiB 'newer-version-upgrade'
    $active=$msiB
    AssertInstalled $custom
    if((Get-Content -LiteralPath (Join-Path $custom 'scarfari-installed.marker') -Raw).Trim() -ne 'fixture B'){throw 'Upgrade did not replace the packaged marker'}
    $downgradeLog=Join-Path $work 'downgrade.log'
    $process=Start-Process -FilePath 'msiexec.exe' -ArgumentList "/i `"$msiA`" /qn /norestart /l*v `"$downgradeLog`"" -Wait -PassThru
    if($process.ExitCode -eq 0){throw 'Older preview incorrectly installed over newer package'}
    if((Get-Content -LiteralPath $downgradeLog -Raw) -notmatch 'A newer version of Scarfari is already installed'){throw 'Old MSI failed for an unverified reason'}
    AssertInstalled $custom
    if((Get-Content -LiteralPath (Join-Path $custom 'scarfari-installed.marker') -Raw).Trim() -ne 'fixture B'){throw 'Failed downgrade modified new payload'}
    Write-Output 'PASS: older preview rejected, newer payload unchanged.'
    InvokeMsi '/x' $msiB 'custom-uninstall'
    $active=$null
    AssertRemoved $custom
    Write-Output 'PASS: actual WiX generator with synthetic payload: clean install, custom directory, versioned upgrade, downgrade rejection, uninstall, shortcut, registration and profile sentinel. Actual browser MSI remains untested.'
}finally{
    if($active){try{InvokeMsi '/x' $active 'cleanup-uninstall'}catch{Write-Warning 'Synthetic cleanup failed; disposable runner will be destroyed.'}}
}

# A deliberately failing child gate leaves $LASTEXITCODE nonzero; all required
# assertions above completed and cleanup executed before this explicit success.
exit 0
