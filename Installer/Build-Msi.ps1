param(
 [Parameter(Mandatory)][string]$Payload,
 [Parameter(Mandatory)][string]$Output,
 [Parameter(Mandatory)][string]$Wix,
 [ValidateSet('Preview','Stable')][string]$Channel='Preview',
 [string]$PackageVersion='1.0.0',
 [string]$GStreamerRuntime,
 [string]$ExpectedSignerThumbprint
)
$ErrorActionPreference='Stop'
$Payload=(Resolve-Path -LiteralPath $Payload).Path
if($PackageVersion -notmatch '^(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,4})$'){throw 'Use a three-field Windows Installer version.'}
$version=[version]$PackageVersion
if($version.Major -gt 255 -or $version.Minor -gt 255 -or $version.Build -gt 65535){throw 'Windows Installer version field out of range.'}
$stable=$Channel -eq 'Stable'
if($stable){
  # The actual earlier RC2 MSI already used 1.0.0. A greater three-field
  # version makes downgrade protection meaningful; fourth fields do not.
  if($version -le [version]'1.0.0'){throw 'Stable package must be newer than the existing 1.0.0 RC2 MSI.'}
  if(!$GStreamerRuntime -or $ExpectedSignerThumbprint -notmatch '^[A-Fa-f0-9]{40}$'){throw 'Stable packaging requires the verified runtime and approved signer certificate thumbprint.'}
  if([IO.Path]::GetFileName($Payload) -ne 'app'){throw 'Stable packaging requires the exact verified candidate app directory.'}
  $candidate=Split-Path -Parent $Payload
  & pwsh -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot '../Tests/Verify-ReleaseReadiness.ps1') -Candidate $candidate -GStreamerRuntime $GStreamerRuntime
  if($LASTEXITCODE -ne 0){throw 'Release readiness verification failed; no stable package created.'}
  foreach($name in @('Scarfari.exe','Scarfari.dll','WebKit2.dll','WebKitWebProcess.exe','JavaScriptCore.dll','libEGL.dll','libGLESv2.dll','WebKitNetworkProcess.exe','WebKitGPUProcess.exe','ScarfariAdGuardBundle.dll')){
    $sig=Get-AuthenticodeSignature -LiteralPath (Join-Path $Payload $name)
    if($sig.Status -ne 'Valid' -or !$sig.TimeStamperCertificate -or $sig.SignerCertificate.Thumbprint -ne $ExpectedSignerThumbprint){throw "Stable file missing expected valid timestamped signature: $name"}
  }
}
$productName=if($stable){"Scarfari $PackageVersion"}elseif($PackageVersion -eq '1.0.0'){'Scarfari v1 RC2'}else{"Scarfari $PackageVersion Preview"}
$noticeFile=if($stable){'ReleaseNotice.rtf'}else{'PreviewNotice.rtf'}
if(!(Test-Path "$Payload\scarfari-installed.marker") -or !(Test-Path "$Payload\Scarfari.exe") -or !(Test-Path "$Payload\coreclr.dll")){throw 'Missing complete self-contained payload'}
if(!(Test-Path -LiteralPath "$Payload\LICENSE") -or !(Test-Path -LiteralPath "$Payload\THIRD_PARTY_NOTICES.md") -or !(Test-Path -LiteralPath "$Payload\Licenses")){throw 'Copy LICENSE, LICENSE-SCOPE.md, THIRD_PARTY_NOTICES.md and Licenses into the staged payload before packaging.'}
$outputPath=[IO.Path]::GetFullPath($Output)
if($outputPath.StartsWith($Payload.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'MSI output must be outside the payload.'}
$work=Split-Path -Parent $outputPath
$Output=$outputPath
New-Item -ItemType Directory $work -Force|Out-Null
function Id([string]$s){[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($s.ToLowerInvariant()))).Substring(0,28)}
function Esc([string]$s){[Security.SecurityElement]::Escape($s)}
$refs=[Collections.Generic.List[string]]::new()
$xml=[Text.StringBuilder]::new()
function Line([string]$s){[void]$xml.AppendLine($s)}
# W63 uses native GStreamer. Leave its SDK shell, Python bindings and
# validation harness out of the browser. Paths are relative to the app root.
$developmentPaths = @(
  '/gst/bin/gst-shell'
  '/gst/share/gstreamer/gst-env'
  '/gst/bin/gst-validate-launcher'
  '/gst/bin/gst-validate-1.0.exe'
  '/gst/bin/gst-validate-media-check-1.0.exe'
  '/gst/bin/gst-validate-rtsp-server-1.0.exe'
  '/gst/bin/gst-validate-transcoding-1.0.exe'
  '/gst/lib/gst-validate-launcher'
  '/gst/lib/site-packages'
  '/gst/share/gstreamer-1.0/validate'
)
function Test-DevelopmentPath([string]$relativePath){
  if($relativePath -notin $developmentPaths){return $false}
  # Never silently change a candidate after its signed contents were checked.
  if($stable){throw "Remove development files before verifying the stable candidate: $relativePath"}
  return $true
}
function DirectoryContents([string]$path,[string]$rel,[string]$id){
  $component="C_"+(Id $rel)
  $refs.Add($component)
  $guid=[Guid]::new([byte[]]([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes("Scarfari.MSI.Component/"+$rel.ToLowerInvariant()))[0..15]))
  Line "<Component Id='$component' Guid='$guid'>"
  Line "<RegistryValue Root='HKCU' Key='Software\Scarfari\InstallerComponents' Name='$component' Type='integer' Value='1' KeyPath='yes'/>"
  foreach($f in Get-ChildItem -LiteralPath $path -File -Force|Sort-Object Name){
    if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse point in payload'}
    if(Test-DevelopmentPath ($rel+'/'+$f.Name)){continue}
    $fid=if($rel -eq '' -and $f.Name -eq 'Scarfari.exe'){'ScarfariExe'}else{'F_'+(Id ($rel+'/'+$f.Name))}
    Line "<File Id='$fid' Source='$(Esc $f.FullName)'/>"
  }
  Line "<RemoveFolder Id='R_$(Id $rel)' Directory='$id' On='uninstall'/>"
  Line '</Component>'
  foreach($d in Get-ChildItem -LiteralPath $path -Directory -Force|Sort-Object Name){
    if($d.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse point in payload'}
    $child=$rel+'/'+$d.Name
    if(Test-DevelopmentPath $child){continue}
    $did='D_'+(Id $child)
    Line "<Directory Id='$did' Name='$(Esc $d.Name)'>";DirectoryContents $d.FullName $child $did;Line '</Directory>'
  }
}
Line '<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs" xmlns:ui="http://wixtoolset.org/schemas/v4/wxs/ui">'
Line ('<Package Name="'+(Esc $productName)+'" Manufacturer="Anov Byju" Version="'+(Esc $PackageVersion)+'" UpgradeCode="1f116a30-35ec-49e6-82b5-557346d52306" Scope="perUser" InstallerVersion="500">')
if($stable){Line '<MajorUpgrade DowngradeErrorMessage="A newer version of Scarfari is already installed."/>'}else{Line '<MajorUpgrade AllowSameVersionUpgrades="yes" DowngradeErrorMessage="A newer version of Scarfari is already installed."/>'}
# Preserve the user's selected per-user install path across maintenance and upgrades.
Line '<Property Id="PREVIOUSINSTALLFOLDER" Secure="yes"><RegistrySearch Id="RememberScarfariInstallFolder" Root="HKCU" Key="Software\Scarfari\Installer" Name="InstallFolder" Type="raw"/></Property>'
Line '<SetProperty Id="INSTALLFOLDER" Value="[PREVIOUSINSTALLFOLDER]" Before="CostInitialize" Sequence="both" Condition="PREVIOUSINSTALLFOLDER AND NOT INSTALLFOLDER"/>'
Line '<MediaTemplate EmbedCab="yes" CompressionLevel="low"/>'
Line '<Icon Id="ScarfariIcon" SourceFile="Scarfari.exe"/>'
Line '<Property Id="ARPPRODUCTICON" Value="ScarfariIcon"/>'
Line '<Property Id="ARPURLINFOABOUT" Value="https://github.com/AnovByju/Scarfari"/>'
Line '<StandardDirectory Id="LocalAppDataFolder"><Directory Id="ProgramsDir" Name="Programs"><Directory Id="INSTALLFOLDER" Name="Scarfari">'
DirectoryContents $Payload '' 'INSTALLFOLDER'
Line '<Component Id="BrowserRegistration" Guid="*">'
Line '<RegistryValue Root="HKCU" Key="Software\Scarfari\Installer" Name="InstallFolder" Type="string" Value="[INSTALLFOLDER]"/>'
Line '<RegistryValue Root="HKCU" Key="Software\RegisteredApplications" Name="Scarfari" Type="string" Value="Software\Scarfari\Capabilities" KeyPath="yes"/>'
Line '<RegistryValue Root="HKCU" Key="Software\Scarfari\Capabilities" Name="ApplicationName" Type="string" Value="Scarfari"/>'
Line '<RegistryValue Root="HKCU" Key="Software\Scarfari\Capabilities" Name="ApplicationDescription" Type="string" Value="WebKit browser for Windows"/>'
Line '<RegistryValue Root="HKCU" Key="Software\Scarfari\Capabilities" Name="ApplicationIcon" Type="string" Value="[#ScarfariExe],0"/>'
Line '<RegistryValue Root="HKCU" Key="Software\Scarfari\Capabilities\URLAssociations" Name="http" Type="string" Value="Scarfari.URL"/>'
Line '<RegistryValue Root="HKCU" Key="Software\Scarfari\Capabilities\URLAssociations" Name="https" Type="string" Value="Scarfari.URL"/>'
Line '<RegistryValue Root="HKCU" Key="Software\Classes\Scarfari.URL" Type="string" Value="Scarfari Web Link"/>'
Line '<RegistryValue Root="HKCU" Key="Software\Classes\Scarfari.URL" Name="URL Protocol" Type="string" Value=""/>'
Line '<RegistryValue Root="HKCU" Key="Software\Classes\Scarfari.URL\DefaultIcon" Type="string" Value="[#ScarfariExe],0"/>'
Line '<RegistryValue Root="HKCU" Key="Software\Classes\Scarfari.URL\shell\open\command" Type="string" Value="&quot;[#ScarfariExe]&quot; &quot;%1&quot;"/>'
Line '<Shortcut Id="StartScarfari" Directory="ProgramMenuFolder" Name="Scarfari" Target="[#ScarfariExe]" WorkingDirectory="INSTALLFOLDER" Icon="ScarfariIcon"/>'
Line '</Component></Directory></Directory></StandardDirectory>'
Line '<StandardDirectory Id="ProgramMenuFolder"/>'
Line '<Feature Id="Main" Title="Scarfari" Level="1"><ComponentRef Id="BrowserRegistration"/>'
foreach($ref in $refs){Line "<ComponentRef Id='$ref'/>"}
Line '</Feature>'
Line '<ui:WixUI Id="WixUI_Minimal"/>'
Line ('<WixVariable Id="WixUILicenseRtf" Value="'+$noticeFile+'"/>')
Line '</Package></Wix>'
# Preview warnings remain explicit. Stable metadata is gated above, and the
# outer MSI still needs a trusted signature and exact-file install testing.
$notice=if($stable){
  '{\rtf1\ansi Scarfari '+$PackageVersion+'.\par WebKit browser for Windows. Windows default-app choices remain under your control. See the included license and third-party notices.}'
}else{
  '{\rtf1\ansi Scarfari release candidate.\par Experimental, unsigned browser for local evaluation only. The native WebKit/GStreamer dependency review and signing are incomplete. Do not use for sensitive browsing. Windows default-app choices remain under your control.}'
}
$notice | Set-Content -LiteralPath (Join-Path $work $noticeFile) -Encoding ascii
$wxs=Join-Path $work 'Scarfari.wxs'
$xml.ToString().Replace('SourceFile="Scarfari.exe"','SourceFile="'+(Esc (Join-Path $Payload 'Scarfari.exe'))+'"')|Set-Content -LiteralPath $wxs -Encoding utf8
Push-Location $work
try{& $Wix build $wxs -arch x64 -ext WixToolset.UI.wixext -o $Output
if($LASTEXITCODE -ne 0){throw 'WiX build failed'}}finally{Pop-Location}
Get-Item -LiteralPath $Output|Select-Object FullName,Length
