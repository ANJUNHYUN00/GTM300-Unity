# Pack the team's VP9 alpha masters as synchronized RGB + matte for Windows Media Foundation.
param([string]$Ffmpeg = "ffmpeg", [string]$Source = "ExternalData/CICP/rig",
      [string]$Destination = "Assets/StreamingAssets/SignVideos/PT")
$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force -Path $Destination | Out-Null

# The SignAvatar_v2 masters run at 29.97 fps with a neutral pose at both ends.
# Measure frame-to-frame luma differences, including the hands inside the silhouette.
# Retime before splitting the colour and matte so they can never drift apart.
function Get-SignTimingFilter([string]$Path) {
    $stats = & $Ffmpeg -v error -threads 3 -i $Path -vf 'scale=216:216,signalstats,metadata=mode=print:key=lavfi.signalstats.YDIF:file=-' -an -f null -
    if ($LASTEXITCODE -ne 0) { throw "Motion scan failed: $Path" }
    $diff = @($stats | ForEach-Object {
        if ($_ -match '^lavfi.signalstats.YDIF=(.+)$') { [double]$Matches[1] }
    })
    if ($diff.Count -lt 30) { throw "Unexpected frame count: $Path" }
    # Only shorten still edges. Retain at least two frames around the transition.
    $first = 0
    $end = $diff.Count
    while ($first -lt 6 -and $diff[$first+2] -lt 0.12) { $first++ }
    while ($end -gt $diff.Count-6 -and $diff[$end-2] -lt 0.12) { $end-- }
    # Preserve short pauses and soften long holds while retaining the whole gesture.
    $pts = 'N'
    $start = $first
    for ($i = $first; $i -le $end; $i++) {
        if ($i -lt $end -and $diff[$i] -lt 0.32) { continue }
        if ($i-$start -ge 14) {
            $pts += "-0.45*clip(N-$($start-$first),0,$($i-$start))"
        }
        $start = $i+1
    }
    return "trim=start_frame=${first}:end_frame=${end},setpts='($pts)/(60*TB)',fps=30"
}

foreach ($clip in Get-ChildItem -LiteralPath $Source -Filter "*.webm") {
    if ($clip.BaseName -notmatch '^\d\d[qb]?$') { throw "Expected card ID as filename: $clip" }
    $out = Join-Path $Destination ($clip.BaseName + ".mp4")
    $temp = Join-Path $Source ($clip.BaseName + ".timed.mp4")
    $timing = Get-SignTimingFilter $clip.FullName
    $filter = "[0:v]$timing,split=2[c][a];[c]scale=864:864:flags=lanczos,format=yuv420p[rgb];[a]alphaextract,scale=864:864:in_range=full:out_range=tv,format=yuv420p[mask];[rgb][mask]hstack"
    & $Ffmpeg -y -v error -xerror -c:v libvpx-vp9 -threads 4 -i $clip.FullName -filter_complex $filter -an -map_metadata -1 -c:v libx264 -crf 15 -preset veryfast -threads 5 -pix_fmt yuv420p -color_primaries bt709 -color_trc bt709 -colorspace bt709 -bf 0 -g 30 -movflags +faststart $temp
    if ($LASTEXITCODE -ne 0) { throw "Encoding failed: $clip" }
    & $Ffmpeg -v error -xerror -i $temp -f null -
    if ($LASTEXITCODE -ne 0) { throw "Decoding failed: $clip" }
    Copy-Item -LiteralPath $temp -Destination $out
    Write-Output $out
}
& $Ffmpeg -y -v error -xerror -i (Join-Path $destination '30.mp4') -frames:v 1 -update 1 (Join-Path $destination 'idle.png')
if ($LASTEXITCODE -ne 0) { throw "Idle frame extraction failed" }
