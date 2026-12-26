# SPDX-License-Identifier: GPL-3.0-only
# Compile all installer implementation paths with blocked configuration.
# No signed payload, no UAC request, no device operations, no installer artifact.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$scratch=Join-Path ([IO.Path]::GetTempPath()) ('clm-setup-ci-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
try{
  $test=Join-Path $scratch 'test-transaction.exe'
  & $csc /nologo /platform:x64 /target:exe /codepage:65001 "/out:$test" /reference:System.Core.dll (Join-Path $PSScriptRoot 'SetupCore.cs') (Join-Path $root 'tests/installer_transaction_test.cs')
  if($LASTEXITCODE -ne 0){throw 'Installer transaction test compilation failed.'}
  & $test
  if($LASTEXITCODE -ne 0){throw 'Installer transaction tests failed.'}
  $out=Join-Path $scratch 'CLM-Setup-BLOCKED.exe'
  $compile=@('/nologo','/platform:x64','/target:winexe','/codepage:65001','/optimize+',"/out:$out","/win32manifest:$(Join-Path $PSScriptRoot 'Preview.manifest')",'/reference:System.dll','/reference:System.Core.dll','/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/reference:System.Management.dll')
  foreach($name in @('Setup.cs','SetupCore.cs','SetupTrust.cs','WindowsDeployment.cs','PendingConfig.cs')){$compile+=(Join-Path $PSScriptRoot $name)}
  & $csc @compile
  if($LASTEXITCODE -ne 0){throw 'Blocked setup compilation failed.'}
  Write-Host 'PASS: complete setup source compiled with blocked configuration, no payload or install authorization. No setup artifact published.'
} finally {Remove-Item -LiteralPath $scratch -Force -Recurse}
