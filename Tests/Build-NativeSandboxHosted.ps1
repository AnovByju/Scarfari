# Disposable GitHub standard Windows runner only. Never execute on a user's laptop.
# Builds the pinned upstream baseline plus the two sandbox experiment patches.
# This is not the unpublished local GStreamer/media-patched release runtime.
$ErrorActionPreference='Stop'
if (!$IsWindows -or $env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'This experiment requires a disposable GitHub-hosted Windows runner.'
}
$revision='47c7a5771df7f7cb01f3a7b7b618600ae120544e'
$repo=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$work=Join-Path $env:RUNNER_TEMP 'ScarfariNativeSandbox'
if (Test-Path -LiteralPath $work){throw 'Expected fresh runner staging folder'}
$source=Join-Path $work 'wk'
$buildRoot=Join-Path $work 'b'
$build=Join-Path $buildRoot 'Release'
$drive=$work.Substring(0,1)
function FreeGiB{[math]::Round((Get-PSDrive -Name $drive).Free/1GB,1)}
function CheckExit([string]$step){if($LASTEXITCODE -ne 0){throw "$step failed, exit=$LASTEXITCODE"}}
Write-Output "Native baseline: $revision; free space on build drive: $(FreeGiB) GiB; processor count $env:NUMBER_OF_PROCESSORS"
if((FreeGiB) -lt 9){throw 'Insufficient space even for source and configure attempt.'}
New-Item -ItemType Directory -Path $source | Out-Null
# Checkout the exact upstream revision without unrelated test corpora.
git -C $source init --quiet; CheckExit 'git init'
git -C $source config core.autocrlf false; CheckExit 'git autocrlf'
git -C $source config core.longpaths true; CheckExit 'git long paths'
git -C $source remote add origin https://github.com/WebKit/WebKit.git; CheckExit 'remote setup'
git -C $source sparse-checkout init --no-cone; CheckExit 'sparse init'
git -C $source sparse-checkout set --no-cone '/*' '!/LayoutTests/' '!/JSTests/' '!/PerformanceTests/' '!/ManualTests/' '!/WebDriverTests/'; CheckExit 'sparse source selection'
git -C $source fetch --depth=1 --filter=blob:none origin $revision; CheckExit 'fetch pinned source'
git -C $source checkout --detach FETCH_HEAD; CheckExit 'checkout native source'
if((git -C $source rev-parse HEAD).Trim() -ne $revision){throw 'Engine source revision mismatch'}
# Hosted Windows checkout may translate the patch files' line endings.
# Normalize only CRLF to LF and require exact previously verified bytes;
# never use git apply --ignore-whitespace to accept a mismatched source.
function ExactLfCopy([string]$inputFile,[string]$outputFile,[string]$expected) {
    $content=[IO.File]::ReadAllText($inputFile).Replace("`r`n","`n")
    [IO.File]::WriteAllText($outputFile,$content,[Text.UTF8Encoding]::new($false))
    $actual=(Get-FileHash -LiteralPath $outputFile -Algorithm SHA256).Hash
    if($actual -ne $expected){throw "Exact LF content mismatch for $([IO.Path]::GetFileName($inputFile)): $actual"}
}
$nativeSources=@{
    'Source/WebKit/UIProcess/Launcher/win/ProcessLauncherWin.cpp'='3206434de87a7bb9cf1a4f082d66ae419b973cf11a38f1666dd0fa4f0db8b89a'
    'Source/WebKit/Platform/IPC/win/ConnectionWin.cpp'='e9a3b95daf9860875be5f2caa17f05b9685db85807fa73495ef0ca86e5097364'
}
foreach($name in $nativeSources.Keys){
    $file=Join-Path $source $name
    ExactLfCopy $file $file $nativeSources[$name]
}
$patches=[ordered]@{
    '01-explicit-ipc-handle-list.patch'='b10e96e1506ed242a7198ae9cbe10e25ec144840cce96467e1845287ec6055ac'
    '02-web-content-appcontainer-experiment.patch'='757f21204ad9f3cf23b2e4e7b032043c57d3b4bff3d67858fb38152e8682bf96'
}
foreach($name in $patches.Keys){
    $original=Join-Path $repo "engine-experiments/windows-sandbox/$name"
    $patch=Join-Path $work $name
    ExactLfCopy $original $patch $patches[$name]
    git -C $source apply --check $patch; CheckExit "patch check $name"
    git -C $source apply $patch; CheckExit "patch apply $name"
    Write-Output "$name SHA256=$((Get-FileHash $patch -Algorithm SHA256).Hash)"
}
git -C $source diff --stat
Write-Output "Free space after source: $(FreeGiB) GiB"
# Import the developer environment locally; never emit its environment contents.
$vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(!$vs){throw 'No usable MSVC x64 developer tools on runner'}
$vcvars=Join-Path ($vs | Select-Object -First 1) 'VC/Auxiliary/Build/vcvars64.bat'
$cmd='call "'+$vcvars+'" >nul && set'
$developerVariables=& cmd.exe /d /s /c $cmd
CheckExit 'vcvars64'
foreach($line in $developerVariables){
    if($line -match '^([A-Za-z_][A-Za-z0-9_()]*)=(.*)$'){
        # Preserve captures before any other PowerShell -match overwrites $Matches.
        $key=$Matches[1];$value=$Matches[2]
        if($key -match '^(PATH|INCLUDE|LIB|LIBPATH|VS.*|VC.*|VSCMD.*|WindowsSDK.*|WindowsSdk.*|UniversalCRT.*|UCRT.*|VCTools.*|ExtensionSdkDir|Framework.*|NETFXSDKDir|__VSCMD.*)$'){
            [Environment]::SetEnvironmentVariable($key,$value,'Process')
        }
    }
}
# WebKit's pinned build uses clang-cl and vcpkg. Do not alter user/system paths.
$llvm=Join-Path ($vs | Select-Object -First 1) 'VC/Tools/Llvm/x64/bin'
if(!(Get-Command clang-cl.exe -ErrorAction SilentlyContinue) -and (Test-Path (Join-Path $llvm 'clang-cl.exe'))){$env:PATH="$llvm;$env:PATH"}
$gitBin=(Get-Command git.exe).Source
$gitUsr=Join-Path (Split-Path (Split-Path $gitBin -Parent) -Parent) 'usr/bin'
if(Test-Path $gitUsr){$env:PATH="$env:PATH;$gitUsr"}
$env:CC='clang-cl'
$env:CXX='clang-cl'
if(!(Get-Command gperf.exe -ErrorAction SilentlyContinue)){
    choco install gperf -y --no-progress
    CheckExit 'install gperf on disposable hosted runner'
    $env:PATH="$env:PATH;C:\ProgramData\chocolatey\bin"
}
foreach($tool in @('perl','python','ruby','cmake','ninja','clang-cl','gperf')){
    if(!(Get-Command $tool -ErrorAction SilentlyContinue)){throw "Missing $tool on hosted runner"}
}
if(!$env:VCPKG_ROOT -or !(Test-Path (Join-Path $env:VCPKG_ROOT 'vcpkg.exe'))){
    if(Test-Path 'C:\vcpkg\vcpkg.exe'){$env:VCPKG_ROOT='C:\vcpkg'}else{throw 'Hosted vcpkg installation not found'}
}
# The exact pinned libpsl data URL intermittently returned HTTP 503 in CI.
# Pre-stage the same upstream data using its official Git repository. Both the
# commit and registry SHA512 are checked; vcpkg still verifies its own hash.
$pslRevision='0ed17ee161ed2ae551c78f3b399ac8f2724d2154'
$pslExpected='7969c40b0600baf2786af0e6503b4282d487b6603418c41f28c3b39e9cd9320ac66c0d2e8fbfa2b794e461f26843e3479d60ec24ac5c0990fe8f0c6bfaeee69d'
$pslSource=Join-Path $work 'psl'
New-Item -ItemType Directory -Path $pslSource | Out-Null
git -C $pslSource init --quiet; CheckExit 'PSL git init'
git -C $pslSource config core.autocrlf false; CheckExit 'PSL LF source config'
git -C $pslSource fetch --quiet --depth=1 https://github.com/publicsuffix/list.git $pslRevision; CheckExit 'fetch pinned public suffix list'
git -C $pslSource checkout --quiet --detach FETCH_HEAD; CheckExit 'checkout pinned public suffix list'
if((git -C $pslSource rev-parse HEAD).Trim() -ne $pslRevision){throw 'PSL commit mismatch'}
$pslFile=Join-Path $pslSource 'public_suffix_list.dat'
if((Get-FileHash -LiteralPath $pslFile -Algorithm SHA512).Hash -ne $pslExpected){throw 'Pinned PSL SHA512 mismatch'}
$env:VCPKG_DOWNLOADS=Join-Path $work 'vcpkg-downloads'
New-Item -ItemType Directory -Path $env:VCPKG_DOWNLOADS | Out-Null
Copy-Item -LiteralPath $pslFile -Destination (Join-Path $env:VCPKG_DOWNLOADS 'libpsl-public_suffix_list-0ed17e.dat')
Write-Output 'Pinned public suffix list source verified by commit and SHA512.'
$env:WEBKIT_OUTPUTDIR=$buildRoot
$env:VCPKG_BINARY_SOURCES='clear'
$env:VCPKG_MAX_CONCURRENCY='2'
$env:CMAKE_BUILD_PARALLEL_LEVEL='2'
Write-Output "Toolchain:"
clang-cl --version; CheckExit 'clang version'
cmake --version; CheckExit 'cmake version'
& (Join-Path $env:VCPKG_ROOT 'vcpkg.exe') version; CheckExit 'vcpkg version'
Push-Location $source
try {
    # Disable test-only components for the first runtime build, retain the
    # upstream Windows graphics and video configuration. No claim that this
    # matches our unpublished local media-specific build.
    $overlay=(Join-Path $repo 'engine-experiments/native-dependencies/overlay-ports').Replace('\','/')
    $argsForCmake='-DENABLE_API_TESTS=OFF -DENABLE_LAYOUT_TESTS=OFF -DENABLE_MINIBROWSER=OFF -DCMAKE_EXPORT_COMPILE_COMMANDS=ON -DVCPKG_OVERLAY_PORTS="'+$overlay+'"'
    perl Tools/Scripts/build-webkit --win --release --generate-project-only "--cmakeargs=$argsForCmake"
    CheckExit 'WebKit configure with pinned source and vcpkg'
}finally{Pop-Location}
if(!(Test-Path (Join-Path $build 'build.ninja'))){throw 'Expected Ninja build files were not generated'}
$installedCurlVersion=Join-Path $build 'vcpkg_installed/x64-windows-webkit/share/curl/version'
if(!(Test-Path -LiteralPath $installedCurlVersion) -or (Get-Content -LiteralPath $installedCurlVersion -Raw).Trim() -ne '8.24.0'){throw 'Resolved native curl must be the verified 8.24.0 overlay.'}
Write-Output 'Resolved native curl 8.24.0 overlay.'
$installedStatus=Join-Path $build 'vcpkg_installed/vcpkg/status'
if(!(Test-Path -LiteralPath $installedStatus)){throw 'Missing vcpkg resolved package status'}
$records=(Get-Content -LiteralPath $installedStatus -Raw) -split '(?:\r?\n){2,}'
$expected=@{brotli='1.2.1';expat='2.11.0';libjxl='0.13.0'}
foreach($pkg in $expected.Keys){
    $nameRegex='(?m)^Package: '+[regex]::Escape($pkg)+'\s*$'
    $versionRegex='(?m)^Version: '+[regex]::Escape($expected[$pkg])+'(?:#[0-9]+)?\s*$'
    $target=@($records|Where-Object {$_ -match $nameRegex -and $_ -match '(?m)^Architecture: x64-windows-webkit\s*$' -and $_ -match '(?m)^Status: install ok installed\s*$'})
    if(!$target -or @($target|Where-Object {$_ -match $versionRegex}).Count -ne $target.Count){throw "Resolved native $pkg does not match $($expected[$pkg]) overlay"}
    Write-Output "Resolved native $pkg $($expected[$pkg]) overlay."
}

Write-Output "Free after configure: $(FreeGiB) GiB"
# Start with actual patched native translation units, when separately addressable.
# If unified compilation is enabled, locate generated files that include them.
$targets=@()
$targetLines=& ninja -C $build -t targets all; CheckExit 'list real Ninja targets'
foreach($line in $targetLines){
    if($line -match '^(.+(?:ProcessLauncherWin|ConnectionWin)\.cpp\.obj):'){$targets+=$Matches[1]}
}
if($targets.Count -lt 2){
    $generated=Get-ChildItem -LiteralPath $build -Recurse -File -Filter 'UnifiedSource*.cpp' | Select-String -SimpleMatch -Pattern 'ProcessLauncherWin.cpp','ConnectionWin.cpp' | Select-Object -ExpandProperty Path -Unique
    foreach($g in $generated){
        $leaf=[regex]::Escape([IO.Path]::GetFileName($g))
        foreach($line in $targetLines){if($line -match "^(.+$leaf\.obj):" -and $Matches[1] -match '(?i)WebKit'){$targets+=$Matches[1]}}
    }
}
$targets=@($targets|Select-Object -Unique)
if($targets.Count){
    Write-Output "Compiling native WebKit object targets first: $($targets.Count)"
    ninja -C $build -j2 @targets
    CheckExit 'native patched WebKit object compile'
    Write-Output 'Native object compile completed (not yet a linked engine).'
}else{Write-Output 'Separate object targets not located; full build will compile the patched files.'}
if((FreeGiB) -lt 12){throw 'Remaining hosted disk space too small for full runtime link and isolated browser test; no release claim.'}
cmake --build $build --parallel 2
CheckExit 'full upstream native runtime build'
# Require actual engine and helpers, not merely a successful object or shell build.
$required=@('WebKit2.dll','JavaScriptCore.dll','WebKitWebProcess.exe','WebKitNetworkProcess.exe')
$native=Get-ChildItem -LiteralPath $build -Recurse -File -Filter 'WebKit2.dll' | Where-Object {
    $dir=$_.DirectoryName
    ($required | Where-Object {!(Test-Path -LiteralPath (Join-Path $dir $_))}).Count -eq 0
} | Select-Object -First 1
if(!$native){throw 'Linked native runtime or helpers missing'}
foreach($name in $required){Write-Output "$name SHA256=$((Get-FileHash -LiteralPath (Join-Path $native.DirectoryName $name)).Hash)"}
# Record public build dependency versions. Not a complete reviewed SBOM.
$status=Join-Path $build 'vcpkg_installed/vcpkg/status'
if(Test-Path $status){Get-Content $status | Where-Object {$_ -match '^(Package|Version|Architecture):'}}
# Run the actual patched engine in the Scarfari shell, isolated synthetic data.
dotnet restore (Join-Path $repo 'Scarfari.csproj') --locked-mode; CheckExit 'managed restore'
dotnet build (Join-Path $repo 'Scarfari.csproj') -c Release --no-restore; CheckExit 'managed build'
$app=Join-Path $work 'candidate-app'
Copy-Item -LiteralPath (Join-Path $repo 'bin/Release/net8.0-windows') -Destination $app -Recurse
Get-ChildItem -LiteralPath $native.DirectoryName -File | Where-Object {$_.Extension -notin @('.pdb','.lib','.exp','.ilk')} | Copy-Item -Destination $app -Force
Get-ChildItem -LiteralPath $native.DirectoryName -Directory | Copy-Item -Destination $app -Recurse -Force
$deps=Join-Path $build 'vcpkg_installed/x64-windows-webkit/bin'
if(Test-Path $deps){
    Get-ChildItem -LiteralPath $deps -File -Filter '*.dll' | ForEach-Object {
        $target=Join-Path $app $_.Name
        if(!(Test-Path -LiteralPath $target)){Copy-Item -LiteralPath $_.FullName -Destination $target}
    }
}
$testRoot=Join-Path $work 'isolated-test'
& (Join-Path $repo 'Tests/Test-WebContentSandbox.ps1') -CandidateApp $app -WorkDirectory $testRoot
Write-Output 'Hosted pinned upstream WebKit experiment finished. This is not proof of release-runtime qualification.'
