param([Parameter(Mandatory)][string]$Payload,[Parameter(Mandatory)][string]$Output,[Parameter(Mandatory)][string]$Wix)
$ErrorActionPreference='Stop'
$Payload=(Resolve-Path -LiteralPath $Payload).Path
if(!(Test-Path "$Payload\scarfari-installed.marker") -or !(Test-Path "$Payload\Scarfari.exe") -or !(Test-Path "$Payload\coreclr.dll")){throw 'Missing complete self-contained payload'}
if(!(Test-Path -LiteralPath "$Payload\LICENSE") -or !(Test-Path -LiteralPath "$Payload\THIRD_PARTY_NOTICES.md") -or !(Test-Path -LiteralPath "$Payload\Licenses")){throw 'Copy LICENSE, LICENSE-SCOPE.md, THIRD_PARTY_NOTICES.md and Licenses into the staged payload before packaging.'}
$work=Split-Path -Parent $Output
New-Item -ItemType Directory $work -Force|Out-Null
function Id([string]$s){[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($s.ToLowerInvariant()))).Substring(0,28)}
function Esc([string]$s){[Security.SecurityElement]::Escape($s)}
$refs=[Collections.Generic.List[string]]::new()
$xml=[Text.StringBuilder]::new()
function Line([string]$s){[void]$xml.AppendLine($s)}
function DirectoryContents([string]$path,[string]$rel,[string]$id){
  $component="C_"+(Id $rel)
  $refs.Add($component)
  $guid=[Guid]::new([byte[]]([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes("Scarfari.MSI.Component/"+$rel.ToLowerInvariant()))[0..15]))
  Line "<Component Id='$component' Guid='$guid'>"
  Line "<RegistryValue Root='HKCU' Key='Software\Scarfari\InstallerComponents' Name='$component' Type='integer' Value='1' KeyPath='yes'/>"
  foreach($f in Get-ChildItem -LiteralPath $path -File|Sort-Object Name){
    if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse point in payload'}
    $fid=if($rel -eq '' -and $f.Name -eq 'Scarfari.exe'){'ScarfariExe'}else{'F_'+(Id ($rel+'/'+$f.Name))}
    Line "<File Id='$fid' Source='$(Esc $f.FullName)'/>"
  }
  Line "<RemoveFolder Id='R_$(Id $rel)' Directory='$id' On='uninstall'/>"
  Line '</Component>'
  foreach($d in Get-ChildItem -LiteralPath $path -Directory|Sort-Object Name){
    if($d.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse point in payload'}
    $child=$rel+'/'+$d.Name;$did='D_'+(Id $child)
    Line "<Directory Id='$did' Name='$(Esc $d.Name)'>";DirectoryContents $d.FullName $child $did;Line '</Directory>'
  }
}
Line '<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs" xmlns:ui="http://wixtoolset.org/schemas/v4/wxs/ui">'
Line '<Package Name="Scarfari v1 RC2" Manufacturer="Anov Byju" Version="1.0.0" UpgradeCode="1f116a30-35ec-49e6-82b5-557346d52306" Scope="perUser" InstallerVersion="500">'
Line '<MajorUpgrade AllowSameVersionUpgrades="yes" DowngradeErrorMessage="A newer version of Scarfari is already installed."/>'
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
Line '<WixVariable Id="WixUILicenseRtf" Value="PreviewNotice.rtf"/>'
Line '</Package></Wix>'
# Keep the UI notice clear: this is an unsigned RC, not a security-cleared release.
'{\rtf1\ansi Scarfari v1 release candidate.\par Experimental, unsigned browser for local evaluation only. The native WebKit/GStreamer dependency review and signing are incomplete. Do not use for sensitive browsing. Windows default-app choices remain under your control.}' | Set-Content -LiteralPath (Join-Path $work 'PreviewNotice.rtf') -Encoding ascii
$wxs=Join-Path $work 'Scarfari.wxs'
$xml.ToString().Replace('SourceFile="Scarfari.exe"','SourceFile="'+(Esc (Join-Path $Payload 'Scarfari.exe'))+'"')|Set-Content -LiteralPath $wxs -Encoding utf8
Push-Location $work
try{& $Wix build $wxs -arch x64 -ext WixToolset.UI.wixext -o $Output
if($LASTEXITCODE -ne 0){throw 'WiX build failed'}}finally{Pop-Location}
Get-Item -LiteralPath $Output|Select-Object FullName,Length
