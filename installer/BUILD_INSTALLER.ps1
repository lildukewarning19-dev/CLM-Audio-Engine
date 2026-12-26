# SPDX-License-Identifier: GPL-3.0-only
# Private developer build. The result is intentionally UNSIGNED and cannot install.
# Run in PowerShell 7 with Microsoft SDK/WDK SignTool and Python. Nothing is needed
# on the end-user PC other than Windows 11.
param(
  [Parameter(Mandatory=$true)][string]$ReleaseReview,
  [Parameter(Mandatory=$true)][string]$UnsignedManifest,
  [Parameter(Mandatory=$true)][string]$UnsignedRoot,
  [Parameter(Mandatory=$true)][string]$ReturnedManifest,
  [Parameter(Mandatory=$true)][string]$ReturnedRoot,
  [Parameter(Mandatory=$true)][string]$UnsignedApp,
  [Parameter(Mandatory=$true)][string]$SignedApp,
  [Parameter(Mandatory=$true)][string]$OutputDirectory
)
$ErrorActionPreference='Stop'
$sourceRoot=Split-Path -Parent $PSScriptRoot
$releaseApproval=Get-Content -LiteralPath $ReleaseReview -Raw | ConvertFrom-Json
$head=(& git -C $sourceRoot rev-parse HEAD).Trim()
if($LASTEXITCODE -ne 0 -or $head -cne $releaseApproval.source_commit){throw "Checkout must be the exact independently reviewed source commit."}
& git -C $sourceRoot diff --quiet HEAD --
if($LASTEXITCODE -ne 0){throw "Tracked source changes after approval; build blocked."}
# Existing verifier checks both signed driver catalogs and embedded PE trust policy,
# signed return hashes and exact reviewed INF/DLL contents.
& (Join-Path $sourceRoot 'deployment/VERIFY_SIGNED_RETURN.ps1') -UnsignedManifest $UnsignedManifest -UnsignedRoot $UnsignedRoot -ReturnedManifest $ReturnedManifest -ReturnedRoot $ReturnedRoot
$kit=Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
$tool=$null
foreach($candidate in @(Get-ChildItem -LiteralPath $kit -Recurse -File -Filter signtool.exe | Where-Object FullName -match '[\\/]x64[\\/]' | Sort-Object FullName -Descending)){
  $sig=Get-AuthenticodeSignature -LiteralPath $candidate.FullName
  if($sig.Status -eq 'Valid' -and $sig.SignerCertificate.Subject -match 'Microsoft'){$tool=$candidate.FullName;break}
}
if(-not $tool){throw 'Trusted Microsoft SignTool missing.'}
$stage=Join-Path ([IO.Path]::GetTempPath()) ('clm-setup-build-'+[guid]::NewGuid().ToString('N'))
try{
  & python (Join-Path $PSScriptRoot 'prepare_installer.py') --release-review $ReleaseReview --unsigned-manifest $UnsignedManifest --unsigned-root $UnsignedRoot --returned-manifest $ReturnedManifest --returned-root $ReturnedRoot --unsigned-app $UnsignedApp --signed-app $SignedApp --stage $stage
  if($LASTEXITCODE -ne 0){throw 'Installer review gate blocked packaging.'}
  $index=Get-Content -LiteralPath (Join-Path $stage 'payload-index.json') -Raw | ConvertFrom-Json
  foreach($item in $index.files){
    if($item.path -in @('app/CLM-Audio-Engine.exe','app/ClmControl.dll')){
      $file=Join-Path (Join-Path $stage 'payload') $item.path
      & $tool verify /pa /all /v $file
      if($LASTEXITCODE -ne 0){throw "App signature verification failed: $($item.path)"}
      $sig=Get-AuthenticodeSignature -LiteralPath $file
      if($sig.Status -ne 'Valid' -or $sig.SignatureType -ne 'Authenticode' -or -not $sig.SignerCertificate){throw 'Embedded app signature is not trusted.'}
      $pin=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($sig.SignerCertificate.RawData))
      if($pin -ne $item.signer){throw 'App certificate differs from approved signer.'}
    }
  }
  $csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
  $out=Join-Path $stage 'CLM-Setup-UNSIGNED.exe'
  $compileArgs=@('/nologo','/target:winexe','/platform:x64','/codepage:65001','/optimize+',"/out:$out","/win32manifest:$(Join-Path $PSScriptRoot 'Setup.manifest')",'/reference:System.dll','/reference:System.Core.dll','/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/reference:System.Management.dll')
  $i=0
  foreach($item in $index.files){
    $file=Join-Path (Join-Path $stage 'payload') $item.path
    if((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $item.sha256){throw 'Payload changed during review.'}
    $compileArgs+="/resource:$file,CLM.payload.$i"
    $i++
  }
  foreach($name in @('Setup.cs','SetupCore.cs','SetupTrust.cs','WindowsDeployment.cs')){$compileArgs+=(Join-Path $PSScriptRoot $name)}
  $compileArgs+=(Join-Path $stage 'ReleaseConfig.cs')
  & $csc @compileArgs
  if($LASTEXITCODE -ne 0){throw 'Setup compilation failed.'}
  if(Test-Path -LiteralPath $OutputDirectory){throw 'Choose a new private output directory.'}
  New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
  Copy-Item -LiteralPath $out,(Join-Path $stage 'payload-index.json') -Destination $OutputDirectory
  Get-FileHash -LiteralPath (Join-Path $OutputDirectory 'CLM-Setup-UNSIGNED.exe') -Algorithm SHA256 | Export-Csv -NoTypeInformation (Join-Path $OutputDirectory 'unsigned-setup-sha256.csv')
  Write-Host 'UNSIGNED installer compiled. Runtime trust gate denies it until authorized signing and independent return verification.'
}finally{if(Test-Path -LiteralPath $stage){Remove-Item -LiteralPath $stage -Recurse -Force}}
