param(
    [string] $Ffmpeg,
    [string] $GstBin,
    [string] $FixtureDirectory,
    [switch] $GenerateOnly,
    [ValidateSet('720p30', '4K60')] [string] $Profile = '720p30',
    [string] $EnginePath = (Join-Path $PSScriptRoot 'runtime\engine')
)
$ErrorActionPreference = 'Stop'
if (@(@($Ffmpeg,$GstBin,$FixtureDirectory).Where({ $_ })).Count -ne 1) { throw 'Supply one of -Ffmpeg, -GstBin, or -FixtureDirectory.' }
if ($Ffmpeg) { $ff = (Resolve-Path -LiteralPath $Ffmpeg).Path }
$engine = (Resolve-Path -LiteralPath $EnginePath).Path
foreach ($name in 'WebKit2.dll','WebKitWebProcess.exe','WebKitNetworkProcess.exe') {
    if (!(Test-Path -LiteralPath (Join-Path $engine $name) -PathType Leaf)) { throw "Incomplete engine bundle: $name is missing." }
}
$test = Join-Path $PSScriptRoot ("TestResults\adaptive-" + [guid]::NewGuid().ToString('N'))
$fixtures = Join-Path $test 'video-fixtures'
$app = Join-Path $test 'app'
New-Item -ItemType Directory -Path $app,$fixtures -Force | Out-Null
# Filenames are stable for the existing --video-check harness. Profile marks
# the expected resolution and minimum playback length, not the actual result.
$names = 'progressive720.mp4','adaptive-video.mp4','adaptive-audio.mp4'
if ($FixtureDirectory) {
    foreach ($name in $names) {
        Copy-Item -LiteralPath (Join-Path $FixtureDirectory $name) -Destination $fixtures
    }
} elseif ($GstBin) {
    $bin = (Resolve-Path -LiteralPath $GstBin).Path
    $gst = Join-Path $bin 'gst-launch-1.0.exe'
    $w = 1280; $h = 720; $fps = 30; $seconds = 3
    if ($Profile -eq '4K60') { $w = 3840; $h = 2160; $fps = 60; $seconds = 8 }
    $videoFrames = $fps * $seconds
    $audioBuffers = [int][Math]::Ceiling($seconds * 48000 / 1024)
    $locations = $names | ForEach-Object { 'location="' + (Join-Path $fixtures $_).Replace('\','/') + '"' }
    $oldPath=$env:PATH
    try {
        $env:PATH="$bin;$env:PATH"
        $gstArgs = @(
            '-q','-e',
            'mp4mux','name=full','faststart=true','!','filesink',$locations[0],
            'mp4mux','name=onlyvideo','fragment-duration=1000','streamable=true','!','filesink',$locations[1],
            'mp4mux','name=onlyaudio','fragment-duration=1000','streamable=true','!','filesink',$locations[2],
            'videotestsrc','pattern=smpte',"num-buffers=$videoFrames",'!',"video/x-raw,format=I420,width=$w,height=$h,framerate=$fps/1",'!',
            'x264enc','speed-preset=ultrafast','tune=zerolatency',"key-int-max=$fps",'bitrate=14000','!','h264parse','!','tee','name=v',
            'v.','!','queue','max-size-time=0','max-size-bytes=0','max-size-buffers=0','!','full.video_0','v.','!','queue','max-size-time=0','max-size-bytes=0','max-size-buffers=0','!','onlyvideo.video_0',
            'audiotestsrc','wave=sine','freq=400',"num-buffers=$audioBuffers",'samplesperbuffer=1024','!','audio/x-raw,format=S16LE,rate=48000,channels=1','!',
            'voaacenc','bitrate=96000','!','aacparse','!','tee','name=a',
            'a.','!','queue','max-size-time=0','max-size-bytes=0','max-size-buffers=0','!','full.audio_0','a.','!','queue','max-size-time=0','max-size-bytes=0','max-size-buffers=0','!','onlyaudio.audio_0'
        )
        & $gst @gstArgs
        if ($LASTEXITCODE) { throw 'GStreamer fixture generation failed. Verify x264enc, voaacenc, and mp4mux are installed in the supplied runtime.' }
    } finally { $env:PATH=$oldPath }
} else {
    $size = '1280x720'; $fps = 30; $duration = 3; $level = '3.1'
    if ($Profile -eq '4K60') { $size = '3840x2160'; $fps = 60; $duration = 8; $level = '5.2' }
    $full = Join-Path $fixtures $names[0]
    & $ff -hide_banner -loglevel error -y -f lavfi -i "testsrc2=size=$($size):rate=$fps" -f lavfi -i 'sine=frequency=400:sample_rate=48000' -t $duration -pix_fmt yuv420p -c:v libx264 -profile:v high -level:v $level -crf 23 -preset ultrafast -g $fps -c:a aac -movflags +faststart $full
    if ($LASTEXITCODE) { throw 'Fixture encode failed. A full FFmpeg build with libx264 and AAC is required.' }
    & $ff -hide_banner -loglevel error -y -i $full -map 0:v:0 -c copy -movflags +frag_keyframe+empty_moov+default_base_moof (Join-Path $fixtures $names[1])
    if ($LASTEXITCODE) { throw 'Fragmented video encode failed.' }
    & $ff -hide_banner -loglevel error -y -i $full -map 0:a:0 -c copy -movflags +frag_keyframe+empty_moov+default_base_moof (Join-Path $fixtures $names[2])
    if ($LASTEXITCODE) { throw 'Fragmented audio encode failed.' }
}
if ($Profile -eq '4K60') { New-Item -ItemType File -Path (Join-Path $fixtures '4k60.marker') | Out-Null }
"Fixtures: $fixtures"
if ($GenerateOnly) { return }

dotnet build (Join-Path $PSScriptRoot 'Scarfari.csproj') -c Release --nologo -o $app
if ($LASTEXITCODE) { throw 'Scarfari test build failed.' }
Get-ChildItem -LiteralPath $engine -File | Copy-Item -Destination $app

$report=Join-Path $test 'playback.txt'
$p=Start-Process -FilePath (Join-Path $app 'Scarfari.exe') -WorkingDirectory $app -WindowStyle Hidden -ArgumentList @('--video-check',('"' + $report + '"')) -PassThru
if (!$p.WaitForExit(45000)) {
    $p.Kill()
    throw 'Playback check timed out.'
}
if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report }
"Report: $report"
exit $p.ExitCode
