param(
    [Parameter(Mandatory)] [string] $RuntimeBin,
    [Parameter(Mandatory)] [string] $FixtureDirectory,
    [switch] $SoftwareOnly
)

$ErrorActionPreference='Stop'
$bin=(Resolve-Path -LiteralPath $RuntimeBin).Path
$fixture=(Resolve-Path -LiteralPath $FixtureDirectory).Path
$launch=Join-Path $bin 'gst-launch-1.0.exe'
$inspect=Join-Path $bin 'gst-inspect-1.0.exe'
$video=Join-Path $fixture 'adaptive-video.mp4'
$audio=Join-Path $fixture 'adaptive-audio.mp4'
foreach($file in $launch,$inspect,$video,$audio){
    if(!(Test-Path -LiteralPath $file -PathType Leaf)){ throw "Missing input: $file" }
}
$job=Join-Path $PSScriptRoot ('TestResults\gst-split-'+[guid]::NewGuid().ToString('N'))
New-Item -Path $job -ItemType Directory -Force | Out-Null
$env:GST_REGISTRY=Join-Path $job 'registry.bin'
$env:GST_PLUGIN_PATH=''
$env:GST_PLUGIN_SYSTEM_PATH=Join-Path (Split-Path -Parent $bin) 'lib\gstreamer-1.0'
$env:Path=$bin+';'+$env:Path
$plugins=@()
foreach($name in 'd3d11h264dec','d3d11download','mfh264dec','avdec_h264','mfaacdec','avdec_aac','fdkaacdec','vp9dec','d3d11vp9dec','av1dec','dav1ddec','opusdec'){
    # Use the exit code, not the plugin marketing text.
    & $inspect $name *> $null
    if(!$LASTEXITCODE){$plugins+=$name}
}
"Found plugins: $($plugins -join ', ')"
$aac=@('avdec_aac','mfaacdec','fdkaacdec') | Where-Object { $_ -in $plugins } | Select-Object -First 1
if(!$aac){ throw 'No AAC decoder in this isolated runtime.' }
$videoDecoders=@('d3d11h264dec','mfh264dec','avdec_h264') | Where-Object {
    (!$SoftwareOnly -or $_ -eq 'avdec_h264') -and $_ -in $plugins -and ($_ -ne 'd3d11h264dec' -or 'd3d11download' -in $plugins)
}
foreach($vdec in $videoDecoders){
    $target=Join-Path $job ($vdec+'.out')
    $errors=Join-Path $job ($vdec+'.err')
    $gstVideo=$video.Replace([char]92,[char]47)
    $gstAudio=$audio.Replace([char]92,[char]47)
    $graph=@('-m','-v','filesrc',(("location="""+$gstVideo+"""")),'!','qtdemux','!','queue','!','h264parse','!',$vdec,'!')
    if($vdec -eq 'd3d11h264dec'){ $graph+=@('d3d11download','!') }
    $graph+=@('video/x-raw','!','fakesink','name=video_out','silent=false','sync=true',
        'filesrc',(("location="""+$gstAudio+"""")),'!','qtdemux','!','queue','!','aacparse','!',$aac,'!',
        'audio/x-raw','!','fakesink','name=audio_out','silent=false','sync=true')
    $info=[System.Diagnostics.ProcessStartInfo]::new($launch)
    $info.WorkingDirectory=$bin
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    $info.RedirectStandardOutput=$true
    $info.RedirectStandardError=$true
    $info.Environment['GST_REGISTRY_UPDATE']='no'
    foreach($arg in $graph) { $info.ArgumentList.Add($arg) }
    $p=[System.Diagnostics.Process]::Start($info)
    $readOut=$p.StandardOutput.ReadToEndAsync()
    $readErr=$p.StandardError.ReadToEndAsync()
    if(!$p.WaitForExit(22000)){
        $p.Kill()
        [void]$p.WaitForExit(5000)
        "Timed out for $vdec"
    }
    $trace=$readOut.GetAwaiter().GetResult()
    [IO.File]::WriteAllText($target,$trace)
    [IO.File]::WriteAllText($errors,$readErr.GetAwaiter().GetResult())
    $videoBuffers=[regex]::Matches($trace,'(?im)video_out.*last-message\s*=\s*chain').Count
    $audioBuffers=[regex]::Matches($trace,'(?im)audio_out.*last-message\s*=\s*chain').Count
    $videoCaps=($trace -split '\r?\n' | Where-Object {$_ -match 'video_out.*caps.*video/x-raw.*width=\(int\)1280.*height=\(int\)720'} | Select-Object -First 1)
    $audioCaps=($trace -split '\r?\n' | Where-Object {$_ -match 'audio_out.*caps.*audio/x-raw'} | Select-Object -First 1)
    $eos=$trace -match '(?im)Got EOS|eos from element'
    "$vdec + $aac : Exit=$($p.ExitCode) 720pRaw=$([bool]$videoCaps) RawAudio=$([bool]$audioCaps) VideoBuffers=$videoBuffers AudioBuffers=$audioBuffers EOS=$eos"
    if($p.ExitCode -eq 0 -and $videoCaps -and $audioCaps -and $eos -and $videoBuffers -ge 60 -and $audioBuffers -ge 90){
        "PASS: two separate fMP4 tracks reached their decoded sinks under one GStreamer playback clock."
        "Trace: $target"
        exit 0
    }
    Get-Content -LiteralPath $errors | Select-Object -First 8
}
throw "No candidate decoded both tracks. See $job."
