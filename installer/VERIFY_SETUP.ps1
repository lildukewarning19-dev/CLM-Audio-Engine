# SPDX-License-Identifier: GPL-3.0-only
# Reviewer only. Compare the returned setup to the exact original build and
# verify its expected signer. Does not execute the returned setup.
param(
 [Parameter(Mandatory=$true)][string]$UnsignedSetup,
 [Parameter(Mandatory=$true)][string]$SignedSetup,
 [Parameter(Mandatory=$true)][string]$PayloadIndex,
 [Parameter(Mandatory=$true)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ReviewedUnsignedSetupSha256,
 [Parameter(Mandatory=$true)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ReviewedIndexSha256
)
$ErrorActionPreference='Stop'
if((Get-FileHash -LiteralPath $UnsignedSetup -Algorithm SHA256).Hash -ne $ReviewedUnsignedSetupSha256 -or (Get-FileHash -LiteralPath $PayloadIndex -Algorithm SHA256).Hash -ne $ReviewedIndexSha256){throw 'Original review digest mismatch.'}
$index=Get-Content -LiteralPath $PayloadIndex -Raw | ConvertFrom-Json
# Strict PE comparison excludes only checksum, certificate table and alignment.
& python (Join-Path $PSScriptRoot 'verify_setup_payload.py') $UnsignedSetup $SignedSetup
if($LASTEXITCODE -ne 0){throw 'Returned setup PE payload changed.'}
$kit=Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
$tool=$null
foreach($candidate in @(Get-ChildItem -LiteralPath $kit -Recurse -File -Filter signtool.exe | Where-Object FullName -match '[\\/]x64[\\/]' | Sort-Object FullName -Descending)){
 $s=Get-AuthenticodeSignature -LiteralPath $candidate.FullName
 if($s.Status -eq 'Valid' -and $s.SignerCertificate.Subject -match 'Microsoft'){$tool=$candidate.FullName;break}
}
if(-not $tool){throw 'Trusted Microsoft SignTool missing.'}
& $tool verify /pa /all /v $SignedSetup
if($LASTEXITCODE -ne 0){throw 'Returned setup signature is not trusted.'}
$sig=Get-AuthenticodeSignature -LiteralPath $SignedSetup
if($sig.Status -ne 'Valid' -or $sig.SignatureType -ne 'Authenticode' -or -not $sig.SignerCertificate){throw 'Expected trusted embedded signature.'}
$pin=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($sig.SignerCertificate.RawData))
if($pin -ne $index.setup_signer){throw 'Unexpected installer signer.'}
Get-FileHash -LiteralPath $SignedSetup -Algorithm SHA256
if($index.mode -eq 'signed_lab'){Write-Host 'PASS: signed laboratory setup. NOT a publicly qualified release.'}
elseif($index.mode -eq 'release'){Write-Host 'PASS: reviewed release setup signature and original PE match. Publish only after owner approval.'}
else{throw 'Unknown release mode.'}
