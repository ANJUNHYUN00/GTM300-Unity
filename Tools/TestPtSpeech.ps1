# Replay PT samples through the Windows player without opening a microphone.
param(
    [string]$Build = 'Build/GTM300_PT',
    [switch]$Fast, [switch]$Rapid, [switch]$Burst,
    [switch]$Quiet, [switch]$Hum, [string]$Samples, [switch]$Study,
    [ValidateRange(-10,10)][int]$VoiceRate = 0, [switch]$Exact,
    [ValidateRange(1,10)][int]$Cycles = 1, [switch]$Stall
)
$ErrorActionPreference = 'Stop'
if ($Quiet -and $Hum) { throw 'Choose one input condition.' }
if ($Fast -and $Rapid) { throw 'Choose one gap duration.' }
if ($Samples -and $VoiceRate -ne 0) { throw 'VoiceRate applies only to generated speech.' }
$player = (Resolve-Path -LiteralPath (Join-Path $Build 'GTM300_PT.exe')).Path
$checks = Join-Path (Split-Path $player -Parent) 'PTChecks'
New-Item -ItemType Directory -Force -Path $checks | Out-Null
$source = Get-Content -LiteralPath 'Assets/Scripts/GTM300/GTM300PtLexicon.cs' -Encoding UTF8 -Raw
$list = [regex]::Match($source, '(?s)string\[\] Phrases\s*=\s*\{(.*?)\};').Groups[1].Value
$phrases = [regex]::Matches($list, '"([^"]+)"')
$order = [regex]::Match($source, 'DemoOrder\s*=\s*\{([^}]+)\}').Groups[1].Value.Split(',')
if ($phrases.Count -ne 22 -or $order.Count -ne 10) { throw 'Check the PT phrase list.' }
if ($Samples) {
    $dir = Get-Item -LiteralPath $Samples
    if (-not $dir.PSIsContainer) { throw 'Expected a directory of 16 kHz mono WAV files.' }
    foreach ($value in $order) {
        $file = Join-Path $dir.FullName ("test" + [int]$value + ".wav")
        if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing $file" }
    }
} else {
    # Do not reuse or overwrite the standard samples for a different speech rate.
    $synthesisDir = $checks
    if ($VoiceRate -ne 0) {
        $synthesisDir = Join-Path $checks "HeamiRate$VoiceRate"
        $dir = New-Item -ItemType Directory -Force -Path $synthesisDir
    }
    Add-Type -AssemblyName System.Speech
    $voice = New-Object System.Speech.Synthesis.SpeechSynthesizer
    try {
        $voice.SelectVoice('Microsoft Heami Desktop')
        $voice.Rate = $VoiceRate
        $format = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(16000,[System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen,[System.Speech.AudioFormat.AudioChannel]::Mono)
        foreach ($value in $order) {
            $n = [int]$value
            $wav = Join-Path $synthesisDir "test$n.wav"
            if (Test-Path -LiteralPath $wav) { continue }
            $voice.SetOutputToWaveFile($wav,$format)
            $voice.Speak($phrases[$n-1].Groups[1].Value)
            $voice.SetOutputToNull()
        }
    } finally {
        $voice.Dispose()
    }
}
$log = Join-Path $checks ('latency-' + (Get-Date -Format 'yyyyMMdd-HHmmssfff') + '.log')
$options = '-gtmPtSmoke -gtmPtLatency -screen-fullscreen 0 -screen-width 1440 -screen-height 810'
if ($Fast) { $options += ' -gtmPtFast' }
if ($Rapid) { $options += ' -gtmPtRapid' }
if ($Study) { $options += ' -gtmPtStudy' }
if ($Stall) { $options += ' -gtmPtStall' }
if ($Cycles -gt 1) { $options += " -gtmPtCycles $Cycles" }
if ($Quiet) { $options += ' -gtmPtQuiet' }
if ($Hum) { $options += ' -gtmPtHum' }
if ($Samples -or $VoiceRate -ne 0) { $options += ' -gtmPtSamples "' + $dir.FullName + '"' }
if ($Burst) { $options += ' -gtmPtBurst' }
$process = Start-Process -FilePath $player -WindowStyle Hidden -PassThru -Wait -ArgumentList ($options + ' -logFile "' + $log + '"')
$result = Select-String -LiteralPath $log -Encoding UTF8 -Pattern '^\[(PT-LAG|PT-CYCLE|PT-SIGNS|PT-HIGHLIGHT|PT-FRAMES|PT-HOLD|PT-STALL|PT-SYNC|PT-DEVICE|GTM300-STT-WORKER)\]' | ForEach-Object { $_.Line }
$result
$expected = $order.Count * $Cycles
if (!($result -match "results=$expected extra=0 ")) { throw "Unexpected sentence count in $log" }
if (($Samples -or $VoiceRate -ne 0) -and !($result -match 'PT-LAG\] externalSamples=True')) { throw 'Player did not confirm the external samples.' }
if ($Exact -and !($result -match 'PT-LAG\] characterErrors=0/[1-9][0-9]*$')) { throw "Caption mismatch or missing utterance in $log" }
if ($Rapid -and !($result -match 'PT-LAG\] gapMs=480 ')) { throw 'Player did not confirm rapid mode.' }
if ($Stall -and !($result -match 'PT-STALL\] success=True')) { throw "Check the forced recovery in $log" }
if ($result -match 'PT-FRAMES\] .*longHolds=[1-9]') { throw "Unexpected sign frame hold of 400 ms or more in $log" }
if ($Study -and (!($result -match 'PT-LAG\] study=True') -or !($result -match "match=$expected/$expected "))) { throw "Check the study vocabulary in $log" }
if ($Quiet -and !($result -match 'PT-LAG\] quiet=True')) { throw 'Player did not confirm quiet mode.' }
if ($Hum -and !($result -match 'hum=True')) { throw 'Player did not confirm background noise.' }
if ($process.ExitCode -ne 0 -or !($result -match 'PT-LAG\] .*success=True') -or !($result -match 'PT-SIGNS\] success=True') -or
    !($result -match 'PT-SYNC\] success=True') -or !($result -match 'WORKER\] ready') -or $result -match 'fallback') {
    throw "Check the STT results in $log"
}
