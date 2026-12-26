# SPDX-License-Identifier: GPL-3.0-only
# REVIEWER ONLY. No installation, registry edits, signing, or catalog generation.
# Requires an independently reviewed exact unsigned INF/DLL package and WDK tools.
param(
  [Parameter(Mandatory=$true)][string]$Manifest,
  [Parameter(Mandatory=$true)][string]$PackageDirectory,
  [Parameter(Mandatory=$true)][ValidatePattern('^[A-Za-z0-9_,]+$')][string]$WindowsVersionList
)
$ErrorActionPreference = 'Stop'
$package = (Resolve-Path -LiteralPath $PackageDirectory).Path
& python (Join-Path $PSScriptRoot 'review_gate.py') --manifest $Manifest --package $package
if ($LASTEXITCODE -ne 0) { throw 'Review gate blocked WDK validation. No changes made.' }
$review = Get-Content -LiteralPath $Manifest -Raw | ConvertFrom-Json -AsHashtable
if ($review.source_commit -notmatch '^[0-9a-f]{40}$') { throw 'Exact reviewed source commit required.' }
$infverif = (Get-Command InfVerif.exe -ErrorAction Stop).Source
$inf2cat = (Get-Command Inf2Cat.exe -ErrorAction Stop).Source
# Use only independently trusted WDK installations. Unlike the synthetic CI fixture,
# this script is intended for the exact production candidate on a reviewer machine.
foreach ($tool in @($infverif,$inf2cat)) {
  $sig = Get-AuthenticodeSignature -LiteralPath $tool
  if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'Microsoft') {
    throw "Cannot establish trusted WDK tool: $tool"
  }
}
$root = Join-Path ([IO.Path]::GetTempPath()) ("clm-wdk-review-"+[guid]::NewGuid().ToString("N"))
try {
  $component = Join-Path $root 'component'
  $extension = Join-Path $root 'extension'
  New-Item -ItemType Directory -Path $component,$extension | Out-Null
  Copy-Item -LiteralPath (Join-Path $package 'CLM-ApoComponent.inf'),(Join-Path $package 'ClmApo.dll') -Destination $component
  Copy-Item -LiteralPath (Join-Path $package 'CLM-HS80-Extension.inf') -Destination $extension
  foreach($path in @((Join-Path $component 'CLM-ApoComponent.inf'),(Join-Path $component 'ClmApo.dll'),(Join-Path $extension 'CLM-HS80-Extension.inf'))){
    $file = Split-Path -Leaf $path
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $review.review.approved_unsigned_package_sha256[$file]){ throw "Staging digest mismatch: $file" }
  }
  foreach($inf in @((Join-Path $component 'CLM-ApoComponent.inf'),(Join-Path $extension 'CLM-HS80-Extension.inf'))){
    & $infverif /w /v $inf
    if ($LASTEXITCODE -ne 0) { throw "InfVerif /w failed: $inf" }
    & $infverif /h /v $inf
    if ($LASTEXITCODE -ne 0) { throw "InfVerif /h failed: $inf" }
  }
  foreach($dir in @($component,$extension)){
    & $inf2cat "/driver:$dir" "/os:$WindowsVersionList" /nocat /verbose
    if ($LASTEXITCODE -ne 0) { throw "Inf2Cat failed: $dir" }
  }
  if(@(Get-ChildItem -LiteralPath $root -Filter '*.cat' -File -Recurse).Count){throw 'Unexpected catalog created; staging copy will be removed.'}
  Write-Host 'PASS: unsigned INF package WDK checks. No catalog created, no driver installed, no signature granted.'
} finally {
  if(Test-Path -LiteralPath $root){Remove-Item -LiteralPath $root -Recurse -Force}
}
