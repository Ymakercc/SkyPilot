# Build a speech folder next to an existing SkyPilot.exe. Requires Python 3.13 x64 and pip.
param([Parameter(Mandatory=$true)][string]$AppDirectory)
$ErrorActionPreference = 'Stop'
$root = Join-Path (Resolve-Path $AppDirectory) 'speech'
$python = Join-Path $root 'python'
$model = Join-Path $root 'model'
if ((Test-Path $python) -or (Test-Path $model)) { throw 'Use a fresh output directory.' }
python -c "import sys;assert sys.version_info[:2]==(3,13) and sys.maxsize>2**32"
if ($LASTEXITCODE -ne 0) { throw 'Requires Python 3.13 x64.' }
New-Item -ItemType Directory -Path $python,$model -Force | Out-Null
function Get-VerifiedFile([string]$Url,[string]$Path,[string]$Hash) {
    curl.exe -fLsS --retry 3 --output $Path $Url
    if ($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath $Path).Hash -ne $Hash) {
        throw "Download or SHA-256 check failed for $Path"
    }
}
$archive = Join-Path ([IO.Path]::GetTempPath()) ("python-" + [guid]::NewGuid() + ".zip")
Get-VerifiedFile 'https://www.python.org/ftp/python/3.13.2/python-3.13.2-embed-amd64.zip' $archive '1E803610B140CBF69DFA2CEAAEB39651BEF75A239C381289E827C30862A27B93'
Expand-Archive -LiteralPath $archive -DestinationPath $python
Remove-Item -LiteralPath $archive
Set-Content -LiteralPath "$python/python313._pth" -Value @('python313.zip','.','packages','import site') -Encoding ascii
python -m pip install --target "$python/packages" --only-binary=:all: --no-compile -r "$PSScriptRoot/requirements.txt"
if ($LASTEXITCODE -ne 0) { throw 'pip failed.' }
$base = 'https://huggingface.co/Systran/faster-whisper-base/resolve/ebe41f70d5b6dfa9166e2c581c45c9c0cfc57b66'
Get-VerifiedFile "$base/config.json" "$model/config.json" '56A6D8110D311F19C8F0471E562832C7527F146B567275BFCA59FCF7C184DA9A'
Get-VerifiedFile "$base/model.bin" "$model/model.bin" 'D01C3014881C9C6F3133C182F3D2887EB6CA1C789A7538C5C007196857A0A6A9'
Get-VerifiedFile "$base/tokenizer.json" "$model/tokenizer.json" 'FB7B63191E9BB045082C79FD742A3106A12C99513AB30DF4A0D47FA6CB6FD0AB'
Get-VerifiedFile "$base/vocabulary.txt" "$model/vocabulary.txt" '34CE3FE1C5041027B3F8D42912270993F986DBC4BB34CF27F951E34A1E453913'
Copy-Item -LiteralPath "$PSScriptRoot/Whisper-LICENSE.txt" -Destination "$model/LICENSE.txt"
Copy-Item -LiteralPath "$PSScriptRoot/worker.py" -Destination $root
& "$python/python.exe" -I -B "$PSScriptRoot/test_worker.py"
if ($LASTEXITCODE -ne 0) { throw 'Speech self-test failed.' }
