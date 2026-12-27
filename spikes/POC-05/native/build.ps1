# Host wrapper: builds the POC-05 native SQLCipher libraries in Docker.
# Usage: pwsh native/build.ps1 [-Target linux-x64|win-x64|android-arm64|all]
param(
  [ValidateSet('linux-x64','win-x64','android-arm64','all')]
  [string]$Target = 'all'
)
$ErrorActionPreference = 'Stop'
$nativeDir = $PSScriptRoot
$spikeDir  = Split-Path -Parent $nativeDir
$image     = 'poc05-native'

Write-Host ">> docker build $image"
docker build -t $image $nativeDir
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$targets = if ($Target -eq 'all') { @('linux-x64','win-x64','android-arm64') } else { @($Target) }
foreach ($t in $targets) {
  Write-Host ">> building $t"
  docker run --rm -v "${spikeDir}:/work" $image /work/native/build.sh $t
  if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
Write-Host ">> all requested targets built"
