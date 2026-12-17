# From the Unity project root. Tested with Zig 0.13.0 and whisper.cpp v1.9.6 x64.
param([string]$Zig = "zig")
$ErrorActionPreference = "Stop"
$dest = 'Assets/StreamingAssets/GTM300Whisper/Release'
$include = 'ExternalData/CICP/whisper-headers'
$worker = 'ExternalData/CICP/gtm-whisper.exe'
if (!(Test-Path -LiteralPath "$dest/whisper.dll")) { throw 'Install the local whisper.cpp runtime first.' }
New-Item -ItemType Directory -Force -Path $include | Out-Null
$headers = @{
    'include/whisper.h' = 'A7D19F7FEB5BE52426628FF07E0602DE28A30DC4312D0D0603E1E536753F76DD'
    'ggml/include/ggml.h' = 'BDB0E75BE8EEB1FC14A742015025505F5810D8200CBB40BDA7E981101413440B'
    'ggml/include/ggml-cpu.h' = '316279E004CDEB8E6EF78599ACB602BF79A8ABDF897FED9FD1914808C1518C6E'
    'ggml/include/ggml-backend.h' = '34464DA4B46314C710CD634626578C6F2A6811431D41EDDAF5E8AA77082FEA2A'
    'ggml/include/ggml-alloc.h' = 'D114067F9099C4A0E2BBC0625C676D4894D9CF0EA27168EE072C7DE0E71BB51D'
    'LICENSE' = '94F29BBED6A22C35B992C5C6EBF0E7C92F13B836B90F36F461C9CF2F0F1D010D'
}
foreach ($path in $headers.Keys) {
    $file = Join-Path $include (Split-Path $path -Leaf)
    if (!(Test-Path -LiteralPath $file)) {
        Invoke-WebRequest -UseBasicParsing -Uri "https://raw.githubusercontent.com/ggml-org/whisper.cpp/v1.9.6/$path" -OutFile $file
    }
    if ((Get-FileHash -LiteralPath $file).Hash -ne $headers[$path]) { throw "Unexpected hash for $path" }
}
& $Zig cc -target x86_64-windows-gnu -O2 -s -std=c11 "-I$include" Tools/GTM300WhisperWorker.c -o $worker
if ($LASTEXITCODE -ne 0) { throw 'Worker compilation failed' }
Copy-Item -LiteralPath $worker -Destination $dest
Copy-Item -LiteralPath "$include/LICENSE" -Destination "$dest/whisper-license.txt"
Write-Output 'Installed gtm-whisper.exe'
