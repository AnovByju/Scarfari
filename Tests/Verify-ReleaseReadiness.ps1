param(
    [Parameter(Mandatory=$true)][string]$Candidate,
    [Parameter(Mandatory=$true)][string]$GStreamerRuntime
)
$ErrorActionPreference='Stop'
$Candidate=(Resolve-Path -LiteralPath $Candidate).Path
$GStreamerRuntime=(Resolve-Path -LiteralPath $GStreamerRuntime).Path
$failures=New-Object 'System.Collections.Generic.List[string]'
function Fail([string]$message){$failures.Add($message);Write-Output "BLOCKED: $message"}
$app=Join-Path $Candidate 'app'
# A minimum lifted from the currently reviewed official advisory, not a promise of future safety.
$gst=Join-Path $GStreamerRuntime 'bin\gst-inspect-1.0.exe'
if(Test-Path -LiteralPath $gst){
    $versionText=& $gst --version
    $match=[regex]::Match(($versionText -join ' '),'version (\d+\.\d+\.\d+)')
    if(!$match.Success -or [version]$match.Groups[1].Value -lt [version]'1.28.10'){Fail 'GStreamer must be upgraded to a currently patched release (at least 1.28.10 for GST-SA-2026-0110).'}
    foreach($name in @('gstreamer-1.0-0.dll','gstcodecparsers-1.0-0.dll')){
        $bundled=Join-Path $app $name;$runtime=Join-Path "$GStreamerRuntime\bin" $name
        if((Test-Path -LiteralPath $bundled) -and (Test-Path -LiteralPath $runtime)){
            if((Get-FileHash -LiteralPath $bundled -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $runtime -Algorithm SHA256).Hash){Fail "Bundled and staging runtime mismatch: $name"}
        }else{Fail "Missing runtime DLL for identity check: $name"}
    }
}else{Fail 'Cannot identify the GStreamer staging runtime.'}
foreach($name in @('Scarfari.exe','Scarfari.dll','WebKit2.dll','WebKitWebProcess.exe','JavaScriptCore.dll')){
    $path=Join-Path $app $name
    if(!(Test-Path -LiteralPath $path)){Fail "Missing release binary: $name";continue}
    $signature=Get-AuthenticodeSignature -LiteralPath $path
    if($signature.Status -ne 'Valid'){Fail "Unverified Authenticode signature: $name ($($signature.Status))"}
}
$hashFile=Join-Path $Candidate 'release-integrity.sha256'
$seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
if(!(Test-Path -LiteralPath $app -PathType Container)){Fail 'Missing candidate app directory.'}
elseif((Get-Item -LiteralPath $app).Attributes -band [IO.FileAttributes]::ReparsePoint){Fail 'Candidate app directory is a reparse point.'}
elseif(Get-ChildItem -LiteralPath $app -Force -Recurse | Where-Object {($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0} | Select-Object -First 1){Fail 'Candidate app contains a reparse point.'}
if(!(Test-Path -LiteralPath $hashFile -PathType Leaf)){Fail 'Missing packaged file-integrity manifest.'}
elseif((Get-Item -LiteralPath $hashFile).Attributes -band [IO.FileAttributes]::ReparsePoint){Fail 'Manifest is a reparse point.'}
else{
    foreach($line in Get-Content -LiteralPath $hashFile){
        if($line -notmatch '^([A-Fa-f0-9]{64})\s+(.+)$'){Fail 'Invalid integrity entry';continue}
        $hash=$Matches[1];$relative=$Matches[2]
        if([IO.Path]::IsPathRooted($relative) -or $relative -match '[:\x00-\x1f]' -or (($relative -split '[\\/]') -contains '..')){Fail 'Invalid manifest relative path';continue}
        try{$file=[IO.Path]::GetFullPath((Join-Path $Candidate $relative))}catch{Fail 'Invalid manifest full path';continue}
        if(!$file.StartsWith($Candidate.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or !(Test-Path -LiteralPath $file -PathType Leaf)){Fail 'Invalid manifest file scope or missing binary';continue}
        if(!$seen.Add($file)){Fail 'Duplicate integrity entry';continue}
        $node=Get-Item -LiteralPath $file
        $reparse=$false
        while($node -and $node.FullName -ne $Candidate){
            if($node.Attributes -band [IO.FileAttributes]::ReparsePoint){$reparse=$true;break}
            $node=if($node -is [IO.FileInfo]){$node.Directory}else{$node.Parent}
        }
        if($reparse){Fail 'Manifest path contains a reparse point';continue}
        if((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $hash){Fail "Packaged hash mismatch: $([IO.Path]::GetFileName($file))"}
    }
    if($seen.Count -lt 5){Fail 'Incomplete packaged integrity manifest.'}
    if(Test-Path -LiteralPath $app -PathType Container){
        foreach($file in Get-ChildItem -LiteralPath $app -File -Force -Recurse){
            if(!$seen.Contains($file.FullName)){Fail "Unlisted packaged file: $($file.Name)"}
        }
    }
}
# Require a reviewed component/version inventory and a dated human/native advisory attestation.
$sbom=Join-Path $Candidate 'native-sbom.cdx.json'
if(!(Test-Path -LiteralPath $sbom)){Fail 'Missing verified native component/SBOM provenance.'}else{
    try{$bom=Get-Content -LiteralPath $sbom -Raw | ConvertFrom-Json -ErrorAction Stop;if($bom.bomFormat -ne 'CycloneDX' -or !$bom.components){Fail 'Invalid or incomplete CycloneDX native SBOM.'}}catch{Fail 'Cannot parse native SBOM.'}
}
$attestation=Join-Path $Candidate 'native-advisory-review.json'
if(!(Test-Path -LiteralPath $attestation)){Fail 'Missing verified upstream WebKit/GStreamer/custom patch advisory review.'}else{
    try{
        $review=Get-Content -LiteralPath $attestation -Raw | ConvertFrom-Json -ErrorAction Stop
        $reviewed=[DateTimeOffset]::Parse($review.reviewedAt)
        if($reviewed -gt [DateTimeOffset]::UtcNow.AddMinutes(5) -or $reviewed -lt [DateTimeOffset]::UtcNow.AddDays(-7)){Fail 'Advisory review is stale or invalid.'}
        if(!$review.reviewer -or !$review.webkitRevision -or !$review.gstreamerVersion -or !$review.evidence -or $review.PSObject.Properties.Name -notcontains 'blockingFindings'){Fail 'Advisory review lacks provenance or blockers.'}
        elseif(@($review.blockingFindings).Count -gt 0){Fail 'Native advisory review contains blocking findings.'}
    }catch{Fail 'Invalid advisory review attestation.'}
}
if($failures.Count){Write-Output "RELEASE GATE FAILED: $($failures.Count) blockers";exit 1}
Write-Output 'PASS: configured release readiness gates; not a security certification.'
