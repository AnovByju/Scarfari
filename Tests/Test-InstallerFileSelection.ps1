# Exercise WiX source generation with empty fixtures only. Never build or install an MSI.
$ErrorActionPreference = 'Stop'
$builder = Join-Path $PSScriptRoot '../Installer/Build-Msi.ps1'
$root = Join-Path ([IO.Path]::GetTempPath()) ('Scarfari-file-test-' + [guid]::NewGuid())
$app = Join-Path $root 'app'
$keep = @(
    'Scarfari.exe', 'coreclr.dll', 'scarfari-installed.marker', 'LICENSE',
    'LICENSE-SCOPE.md', 'THIRD_PARTY_NOTICES.md', 'Licenses/GStreamer/LICENSE',
    'gst/bin/gst-inspect-1.0.exe', 'gst/bin/gstvalidate-1.0-0.dll',
    'gst/lib/gstreamer-1.0/playback.dll', 'WebKit.resources/WebInspectorUI/Main.js'
)
$omit = @(
    'gst/bin/gst-shell', 'gst/share/gstreamer/gst-env', 'gst/bin/gst-validate-launcher',
    'gst/bin/gst-validate-1.0.exe', 'gst/bin/gst-validate-media-check-1.0.exe',
    'gst/bin/gst-validate-rtsp-server-1.0.exe', 'gst/bin/gst-validate-transcoding-1.0.exe',
    'gst/lib/gst-validate-launcher/python/launcher/main.py', 'gst/lib/site-packages/gi/module.py',
    'gst/share/gstreamer-1.0/validate/scenarios/test.scenario'
)
New-Item -ItemType Directory -Path $root | Out-Null
try {
    foreach($name in $keep + $omit){
        $file = Join-Path $app $name
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file)) | Out-Null
        [IO.File]::WriteAllBytes($file, [byte[]]@())
    }
    function Stop-BeforeWix { throw 'Reached WiX boundary' }
    try {
        & $builder -Payload $app -Output (Join-Path $root 'unused.msi') -Wix Stop-BeforeWix -PackageVersion '1.0.1'
        throw 'Expected the generator to reach the WiX boundary'
    } catch {
        if($_.Exception.Message -ne 'Reached WiX boundary'){throw}
    }
    [xml]$xml = Get-Content -LiteralPath (Join-Path $root 'Scarfari.wxs') -Raw
    $actual = foreach($node in $xml.SelectNodes("//*[local-name()='File']")){
        [IO.Path]::GetRelativePath($app, $node.Source).Replace('\','/')
    }
    if(Compare-Object $keep $actual){throw 'Unexpected installer file list'}
    foreach($name in $omit){
        if(!(Test-Path -LiteralPath (Join-Path $app $name))){throw 'Generator modified input files'}
    }
    'Installer file selection passed'
} finally {
    if((Resolve-Path -LiteralPath $root).Path -eq $root -and
       (Split-Path -Leaf $root) -match '^Scarfari-file-test-[a-f0-9-]{36}$'){
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
