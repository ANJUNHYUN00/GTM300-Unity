# Run after GTM300 > 8e. Keep the full local development build intact.
param([string]$Build = "Build/GTM300_PT", [string]$Output = "Build/GTM300_PT_Windows.zip")
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = (Resolve-Path -LiteralPath $Build).Path
$data = "GTM300_PT_Data/StreamingAssets"
$required = @("GTM300_PT.exe", "UnityPlayer.dll", "$data/GTM300Whisper/Release/whisper-cli.exe",
    "$data/GTM300Whisper/Release/gtm-whisper.exe",
    "$data/GTM300Whisper/ggml-base.bin", "$data/SignVideos/SignManifest.json", "$data/SignVideos/PT/idle.png")
foreach ($entry in $required) {
    if (!(Test-Path -LiteralPath (Join-Path $root $entry) -PathType Leaf)) { throw "Missing $entry" }
}
$plugin = Join-Path $root "GTM300_PT_Data/Plugins/x86_64/opencv_world341.dll"
if ((Get-Item -LiteralPath $plugin).Length -lt 1MB) { throw "Fetch OpenCV with git lfs pull before building." }
$manifest = Get-Content -LiteralPath (Join-Path $root "$data/SignVideos/SignManifest.json") -Raw -Encoding UTF8 | ConvertFrom-Json
$clips = @($manifest.items | Where-Object { $_.path })
foreach ($clip in $clips) {
    if (!(Test-Path -LiteralPath (Join-Path $root "$data/$($clip.path)"))) { throw "Missing $($clip.path)" }
}
# CreateNew refuses to overwrite an existing archive.
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
$zip = [IO.Compression.ZipFile]::Open($destination, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in Get-ChildItem -LiteralPath $root -Recurse -File) {
        $relative = $file.FullName.Substring($root.Length+1).Replace('\','/')
        if ($relative -match '^(PTChecks/|.*_BurstDebugInformation_DoNotShip/)' -or
            $relative -like '*/ggml-base-complete.bin' -or
            ($relative -like '*/GTM300Whisper/Release/*.exe' -and $file.Name -notin @('whisper-cli.exe','gtm-whisper.exe'))) { continue }
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, "GTM300_PT/$relative",
            [IO.Compression.CompressionLevel]::Fastest) | Out-Null
    }
} finally {
    $zip.Dispose()
}
Write-Output "Packed $($clips.Count) signs in $Output"
