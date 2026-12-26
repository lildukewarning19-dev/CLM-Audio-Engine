# SPDX-License-Identifier: GPL-3.0-only
# Developer/reviewer only. No installation, certificate-store changes or signing.
param(
    [Parameter(Mandatory=$true)][string]$UnsignedManifest,
    [Parameter(Mandatory=$true)][string]$UnsignedRoot,
    [Parameter(Mandatory=$true)][string]$ReturnedManifest,
    [Parameter(Mandatory=$true)][string]$ReturnedRoot
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $ReturnedRoot).Path
& python (Join-Path $PSScriptRoot 'signed_return_gate.py') --unsigned-manifest $UnsignedManifest --unsigned-root $UnsignedRoot --returned-manifest $ReturnedManifest --returned-root $root
if($LASTEXITCODE -ne 0){ throw 'Signed-return integrity gate denied verification.' }
$manifest = Get-Content -LiteralPath $ReturnedManifest -Raw | ConvertFrom-Json -AsHashtable
$kit = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
$tool = $null
foreach($candidate in @(Get-ChildItem -LiteralPath $kit -Recurse -File -Filter signtool.exe | Where-Object FullName -match '[\\/]x64[\\/]' | Sort-Object FullName -Descending)){
    $sig = Get-AuthenticodeSignature -LiteralPath $candidate.FullName
    if($sig.Status -eq 'Valid' -and $sig.SignerCertificate.Subject -match 'Microsoft'){
        $tool = $candidate.FullName
        break
    }
}
if(-not $tool){throw 'Trusted Microsoft x64 SignTool not found.'}
function Verify-Tool([string[]]$Arguments){
    & $tool @Arguments
    if($LASTEXITCODE -ne 0){throw "SignTool verification failed (exit $LASTEXITCODE)."}
}
function Verify-Publisher([string]$RelativePath){
    $file = Join-Path $root $RelativePath
    $sig = Get-AuthenticodeSignature -LiteralPath $file
    if($sig.Status -ne 'Valid' -or -not $sig.SignerCertificate){
        throw "Untrusted signature: $RelativePath"
    }
    if($sig.SignatureType -ne 'Authenticode'){throw "Expected embedded/PKCS7 signature: $RelativePath"}
    $fingerprint = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($sig.SignerCertificate.RawData))
    if($fingerprint -ne $manifest.signer_cert_sha256[$RelativePath]){
        throw "Signer differs from independently reviewed certificate: $RelativePath"
    }
    Write-Host "Trusted reviewed signer: $RelativePath | $($sig.SignerCertificate.Subject)"
}
$componentCat = Join-Path $root 'component/CLM-ApoComponent.cat'
$extensionCat = Join-Path $root 'extension/CLM-HS80-Extension.cat'
$dll = Join-Path $root 'component/ClmApo.dll'
# Policy and catalog membership checks. /kp covers driver signing;
# /pa checks standard Authenticode. The APO DLL also needs embedded PE trust.
foreach($cat in @($componentCat,$extensionCat)){
    Verify-Tool @('verify','/kp','/v',$cat)
    Verify-Tool @('verify','/pa','/v',$cat)
}
Verify-Tool @('verify','/kp','/v','/c',$componentCat,(Join-Path $root 'component/CLM-ApoComponent.inf'))
Verify-Tool @('verify','/kp','/v','/c',$componentCat,$dll)
Verify-Tool @('verify','/kp','/v','/c',$extensionCat,(Join-Path $root 'extension/CLM-HS80-Extension.inf'))
Verify-Tool @('verify','/pa','/all','/v',$dll)
foreach($path in @('component/CLM-ApoComponent.cat','extension/CLM-HS80-Extension.cat','component/ClmApo.dll')){
    Verify-Publisher $path
}
# Detect accidental post-check modifications before reporting a match.
& python (Join-Path $PSScriptRoot 'signed_return_gate.py') --unsigned-manifest $UnsignedManifest --unsigned-root $UnsignedRoot --returned-manifest $ReturnedManifest --returned-root $root
if($LASTEXITCODE -ne 0){throw 'Package changed during verification.'}
Write-Host 'PASS: exact reviewed signed return, trusted signer, catalog membership, and embedded PE signature. NOT a hardware qualification or installation authorization.'
