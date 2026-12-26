param(
    [Parameter(Mandatory=$true)][string]$Candidate,
    [Parameter(Mandatory=$true)][string]$GStreamerRuntime,
    [Parameter(Mandatory=$true)][string]$ReportDirectory,
    [switch]$Endurance
)
$ErrorActionPreference='Stop'
$Candidate=(Resolve-Path -LiteralPath $Candidate).Path
$GStreamerRuntime=(Resolve-Path -LiteralPath $GStreamerRuntime).Path
$app=Join-Path $Candidate 'app'
New-Item -ItemType Directory -Path $ReportDirectory -Force | Out-Null
$ReportDirectory=(Resolve-Path -LiteralPath $ReportDirectory).Path
if(!(Test-Path -LiteralPath "$app\Scarfari.exe") -or !(Test-Path -LiteralPath "$Candidate\gst-registry.bin")){throw 'Missing verified runtime candidate'}
if(!(Test-Path -LiteralPath "$GStreamerRuntime\lib\gstreamer-1.0")){throw 'Missing GStreamer runtime'}
$fixtures=Join-Path $Candidate 'video-fixtures'
if(!(Test-Path -LiteralPath $fixtures)){throw 'Missing synthetic silent video fixtures'}
if(!(Test-Path -LiteralPath "$ReportDirectory\video-fixtures")){Copy-Item -LiteralPath $fixtures -Destination "$ReportDirectory\video-fixtures" -Recurse}
$env:SCARFARI_ISOLATED_PREVIEW='1'
$env:SCARFARI_TEST_PROFILE='1'
$env:SCARFARI_PREVIEW_KEEP_SIGNIN=''
$env:SCARFARI_PREVIEW_SHOW_INPUT_DEBUG='0'
$env:SCARFARI_QA_OFFSCREEN_VIDEO='1'
$env:GST_REGISTRY=Join-Path $Candidate 'gst-registry.bin'
$env:GST_REGISTRY_UPDATE='no'
$env:GST_PLUGIN_PATH=''
$env:GST_PLUGIN_SYSTEM_PATH=Join-Path $GStreamerRuntime 'lib\gstreamer-1.0'
$env:PATH="$app;$GStreamerRuntime\bin;$env:PATH"
$flags=@('SCARFARI_EXPERIMENT_WIN_HTML_FULLSCREEN','SCARFARI_EXPERIMENT_WIN_FRAME_METADATA','SCARFARI_EXPERIMENT_WIN_NATIVE_IMAGE','SCARFARI_EXPERIMENT_WIN_DIRECT_RGB','SCARFARI_EXPERIMENT_MAPPED_RGB','SCARFARI_EXPERIMENT_WIN_FALLBACK_REPAINT','SCARFARI_WIN_MAP_VIDEO','SCARFARI_WIN_LOCAL_PAINT','SCARFARI_WIN_LOCAL_PRESENT','SCARFARI_WIN_DIRECT_BLIT','SCARFARI_WIN_FRAME_TASK','SCARFARI_WIN_RENDER_TASK','SCARFARI_WIN_D3D12_SINK','SCARFARI_WIN_AV_PACING','SCARFARI_WIN_LIGHT_VIDEO','SCARFARI_WIN_COALESCE_REPAINT')
foreach($flag in $flags){[Environment]::SetEnvironmentVariable($flag,'1','Process')}
$tests=@(
 @{Name='tahoe';Arg='tahoe-chrome';Env=@{}},
 @{Name='settings-security';Arg='settings';Env=@{}},
 @{Name='login-profile';Arg='navigation';Env=@{SCARFARI_QA_LOGIN_WINDOWS='1'}},
 @{Name='password-form';Arg='navigation';Env=@{SCARFARI_QA_PASSWORD_FORM='1';SCARFARI_QA_PASSWORD_MUTATION='1'}},
 @{Name='native-file-drop';Arg='navigation';Env=@{SCARFARI_QA_ADDRESS_DROP='1';SCARFARI_QA_NATIVE_DROP='1'}},
 @{Name='web-links';Arg='navigation';Env=@{SCARFARI_QA_LINKS='1'}},
 @{Name='renderer-recovery';Arg='renderer-recovery';Env=@{}},
 @{Name='search-popup';Arg='search-popup';Env=@{}},
 @{Name='sidebar-motion';Arg='sidebar-motion';Env=@{}},
 @{Name='overview-style';Arg='overview-style';Env=@{}},
 @{Name='overview-rapid';Arg='overview-style';Env=@{SCARFARI_QA_RAPID_PINCH='1'}},
 @{Name='native-keyboard';Arg='overview-style';Env=@{SCARFARI_QA_KEYBOARD='1'}},
 @{Name='pip-fullscreen';Arg='navigation';Env=@{SCARFARI_QA_MEDIA_PRESENTATION='1'}},
 @{Name='pip-mse';Arg='navigation';Env=@{SCARFARI_QA_MEDIA_PRESENTATION='1';SCARFARI_QA_MEDIA_MSE='1'}},
 @{Name='native-scroll';Arg='navigation';Env=@{SCARFARI_QA_NATIVE_SCROLL='1'}},
 @{Name='streaming-scroll';Arg='navigation';Env=@{SCARFARI_QA_STREAM_CHAT='1'}},
 @{Name='navigation-cadence';Arg='navigation';Env=@{SCARFARI_QA_NAV_CADENCE='1'}},
 @{Name='tab-scale-sleep';Arg='blank';Env=@{SCARFARI_QA_TAB_MEMORY='1'}},
 @{Name='save-sheet';Arg='save-sheet';Env=@{}},
 @{Name='download-feedback';Arg='download-feedback';Env=@{}},
 @{Name='crash-log';Arg='crash-log';Env=@{}},
 @{Name='dark-glass';Arg='dark-glass';Env=@{}}
)
if($Endurance){$tests+=@{Name='endurance';Arg='navigation';Env=@{SCARFARI_QA_MEDIA_PRESENTATION='1';SCARFARI_QA_MEDIA_CHURN='1';SCARFARI_QA_MEDIA_CHURN_SECONDS='1800'}}}
$log=Join-Path $ReportDirectory 'suite-summary.jsonl'
if(Test-Path -LiteralPath $log){throw 'Use a fresh report directory; previous results must not be overwritten.'}
$failures=0
foreach($test in $tests){
 foreach($key in $test.Env.Keys){[Environment]::SetEnvironmentVariable($key,$test.Env[$key],'Process')}
 $report=Join-Path $ReportDirectory ($test.Name+'.txt')
 $timer=[Diagnostics.Stopwatch]::StartNew()
 $p=Start-Process -FilePath (Join-Path $app 'Scarfari.exe') -WorkingDirectory $app -ArgumentList @("--"+$test.Arg+"-check",('"'+$report+'"')) -WindowStyle Hidden -PassThru
 $maximum=if($test.Name -eq 'endurance'){2100000}else{90000}
 if(!$p.WaitForExit($maximum)){try{$p.Kill();$p.WaitForExit()}catch{};$code=-999}else{$code=$p.ExitCode}
 $timer.Stop()
 $result=if(Test-Path -LiteralPath $report){[IO.File]::ReadAllText($report).Trim()}else{'No report generated'}
 $passed=$code -eq 0 -and $result -match '(?m)^PASS'
 if($test.Name -eq 'sidebar-motion'){$passed=$code -eq 0 -and $result -match 'Reduced motion snap=True' -and $result -match 'seam failures=0' -and $result -match 'chrome jumps=0' -and $result -match 'Favorites failures=0' -and $result -match 'restored=True'}
 if($test.Name -eq 'native-scroll' -or $test.Name -eq 'streaming-scroll'){
   if($result -match '"p95":"?([0-9.]+)"?'){$p95=[double]::Parse($Matches[1],[Globalization.CultureInfo]::InvariantCulture);$passed=$passed -and $p95 -le 33}else{$passed=$false}
   if($test.Name -eq 'native-scroll'){
     # Timer scheduling varies under shared laptop load. Gate actual loss, not a hardcoded count.
     if($result -match 'posted=(\d+); nativeSeen=(\d+)'){
       $posted=[int]$Matches[1];$seen=[int]$Matches[2]
       $passed=$passed -and $posted -ge 90 -and $seen -eq $posted
       if($result -match '"wheels":(\d+)'){$passed=$passed -and [int]$Matches[1] -eq $posted}else{$passed=$false}
     }else{$passed=$false}
   }
 }
 if($test.Name -eq 'navigation-cadence'){
   if($result -match 'Real tab activation callback return: n=24 median=[0-9.]+ms p90=([0-9.]+)ms max=([0-9.]+)ms'){
      $p90=[double]::Parse($Matches[1],[Globalization.CultureInfo]::InvariantCulture);$max=[double]::Parse($Matches[2],[Globalization.CultureInfo]::InvariantCulture);$passed=$passed -and $p90 -le 100 -and $max -le 250
   }else{$passed=$false}
 }
 if($test.Name -eq 'endurance' -and $timer.Elapsed.TotalSeconds -lt 1800){$passed=$false}
 if(!$passed){$failures++}
 $obj=[pscustomobject]@{Test=$test.Name;Gate=if($passed){'PASS'}else{'FAIL'};Exit=$code;Seconds=[Math]::Round($timer.Elapsed.TotalSeconds,2);Result=$result}
 $json=$obj|ConvertTo-Json -Compress
 $json | Add-Content -LiteralPath $log -Encoding utf8
 Write-Output $json
 foreach($key in $test.Env.Keys){[Environment]::SetEnvironmentVariable($key,$null,'Process')}
}
if($failures){exit 1}
