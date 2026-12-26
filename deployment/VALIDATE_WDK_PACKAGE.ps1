# SPDX-License-Identifier: GPL-3.0-only
# DEVELOPMENT ONLY. No installation, registry edits, signing, or catalog generation.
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
$infverif = (Get-Command InfVerif.exe -ErrorAction Stop).Source
$inf2cat = (Get-Command Inf2Cat.exe -ErrorAction Stop).Source
$component = Join-Path $package 'CLM-ApoComponent.inf'
$extension = Join-Path $package 'CLM-HS80-Extension.inf'
& $infverif /w /v $component $extension
if ($LASTEXITCODE -ne 0) { throw 'InfVerif failed.' }
& $infverif /h /v $component $extension
if ($LASTEXITCODE -ne 0) { throw 'Hardware submission INF validation failed.' }
& $inf2cat "/driver:$package" "/os:$WindowsVersionList" /nocat /verbose
if ($LASTEXITCODE -ne 0) { throw 'Inf2Cat validation failed.' }
Write-Host 'PASS: unsigned INF package WDK checks. No catalog created, no driver installed, no signature granted.'
