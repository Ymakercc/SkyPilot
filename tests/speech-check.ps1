# PowerShell 7, Windows Chinese desktop SAPI voice, no live microphone.
param([Parameter(Mandatory=$true)][string]$SpeechDirectory)
$ErrorActionPreference = 'Stop'
$runtime = (Resolve-Path $SpeechDirectory).Path
$python = Join-Path $runtime 'python/python.exe'
$work = Join-Path ([IO.Path]::GetTempPath()) ('SkyPilot-' + [guid]::NewGuid())
New-Item -ItemType Directory -Path "$work/screens" -Force | Out-Null
Write-Output "Test fixtures and screenshots in $work"
$reader = New-Object -ComObject SAPI.SpVoice
$voices = $reader.GetVoices()
for ($i=0; $i -lt $voices.Count; $i++) {
    if ($voices.Item($i).Id -match 'ZH-CN') { $reader.Voice=$voices.Item($i) }
}
if ($reader.Voice.Id -notmatch 'ZH-CN') { throw 'A simplified Chinese SAPI desktop voice is required.' }
$sentences = @(
    '请在记事本里写四行春天的小诗。','请帮我写一首描写春天的诗。','设置按钮在哪里？','今天的会议改到下午三点。','打开记事本，写一首春天的诗。',
    '写一首关于春天的四行诗。','请写一首小诗，主题是春天。','请在记事本里写一首关于春天的诗。','帮我写一首春天的诗。','请打开记事本，写一首关于春天的诗。',
    '请为我写一首赞美秋天的小诗。','帮我写一首七言绝句。','在记事本里写一段旅行计划。','把明天的安排改到上午九点半。','请写一首关于大海的诗。',
    '帮我打开设置。','请帮我写一首描写西湖的古诗。','请用四句话介绍北京。','用记事本写一首描写冬天的小诗。','请帮我写一首咏梅的诗。'
)
$matching = 0
$durations = @()
function Normalize-SpeechText([string]$Value) {
    return ($Value -replace '[\p{P}\s]','').Replace('9','九')
}
for ($n=1; $n -le $sentences.Count; $n++) {
    $phrase = $sentences[$n-1]
    $file = if ($n -eq 10) { "$work/mandarin.wav" } else { "$work/case$n.wav" }
    $reader.Rate = if ($n -le 10) { 0 } else { (($n-10) % 3)-1 }
    $stream = New-Object -ComObject SAPI.SpFileStream
    $stream.Format.Type = 18
    $stream.Open($file,3,$false)
    try { $reader.AudioOutputStream=$stream; [void]$reader.Speak($phrase) }
    finally { $stream.Close() }
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $res = & $python -I -B -X utf8 "$runtime/worker.py" --wav $file | Select-Object -Last 1 | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0) { throw "Worker error on sample $n" }
    $durations += $timer.ElapsedMilliseconds
    if ((Normalize-SpeechText $phrase) -eq (Normalize-SpeechText $res.text)) { $matching++ }
    Write-Output "$n $phrase => $($res.text)"
}
$ordered = $durations | Sort-Object
Write-Output "$matching/20 matched, median $(($ordered[9]+$ordered[10])/2) ms"
& $python -I -B -c "import sys,wave;w=wave.open(sys.argv[1],'wb');w.setparams((1,2,16000,0,'NONE',''));w.writeframes(bytes(64000));w.close()" "$work/silence.wav"
Set-Content "$work/invalid.wav" -Value invalid
dotnet run --project "$PSScriptRoot/SkyPilot.Checks" -c Release -- "$work/screens" "$runtime" "$work"
if ($LASTEXITCODE -ne 0) { throw 'Integration checks failed.' }
