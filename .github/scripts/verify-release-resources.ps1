param(
  [Parameter(Mandatory = $true)]
  [string]$GlobalDll,
  [Parameter(Mandatory = $true)]
  [string]$ExeFullPath,
  [Parameter(Mandatory = $true)]
  [string]$ExpectedMixSha256
)

$ErrorActionPreference = 'Stop'

$globalAsm = [System.Reflection.Assembly]::LoadFrom($GlobalDll)
$globalResources = $globalAsm.GetManifestResourceNames()
foreach ($localeRes in @(
  'Cirnix.Global.Localization.Resources.zh-TW.json',
  'Cirnix.Global.Localization.Resources.zh-CN.json',
  'Cirnix.Global.Localization.Resources.ko-KR.json'
)) {
  if ($globalResources -notcontains $localeRes) {
    throw "Missing embedded locale resource in Cirnix.Global.dll: $localeRes"
  }
}

$mixBytes = [Cirnix.Global.Properties.Resources]::Cirnix
if ($null -eq $mixBytes -or $mixBytes.Length -eq 0) {
  throw 'Embedded Cirnix.mix resource is empty.'
}

$sha = [System.Security.Cryptography.SHA256]::Create()
try {
  $embeddedHash = ([System.BitConverter]::ToString($sha.ComputeHash($mixBytes))).Replace('-', '').ToLowerInvariant()
} finally {
  $sha.Dispose()
}

Write-Host "Embedded Cirnix.mix SHA-256: $embeddedHash"
if ($embeddedHash -ne $ExpectedMixSha256) {
  throw "Embedded Cirnix.mix hash mismatch: expected '$ExpectedMixSha256', got '$embeddedHash'"
}

$exeAsm = [System.Reflection.Assembly]::ReflectionOnlyLoad([System.IO.File]::ReadAllBytes($ExeFullPath))
$exeResources = $exeAsm.GetManifestResourceNames()
$requiredResources = @(
  'costura.cirnix.forms.dll.compressed',
  'costura.cirnix.global.dll.compressed',
  'costura.cirnix.keyhook.dll.compressed',
  'costura.cirnix.memory.dll.compressed',
  'costura.cirnix.worker.dll.compressed',
  'costura.cirnolib.dll.compressed',
  'costura.cirnolib.format.dll.compressed',
  'costura.cirnolib.jass.dll.compressed',
  'costura.cirnolib.mpq.dll.compressed',
  'costura.metroframework.dll.compressed',
  'costura.modernfolderbrowserdialog.dll.compressed',
  'costura.naudio.dll.compressed',
  'costura.newtonsoft.json.dll.compressed',
  'costura32.magick.native-q8-x86.dll.compressed'
)
foreach ($res in $requiredResources) {
  if ($exeResources -notcontains $res) {
    throw "Missing Costura embedded resource in Cirnix.exe: $res"
  }
}

foreach ($forbiddenRes in @(
  'costura.cirnix.serverstatus.dll.compressed',
  'costura.websocket-sharp.dll.compressed'
)) {
  if ($exeResources -contains $forbiddenRes) {
    throw "Legacy removed dependency is still embedded in Cirnix.exe: $forbiddenRes"
  }
}

Write-Host "Verified embedded locales, Cirnix.mix hash, and Costura resources."
