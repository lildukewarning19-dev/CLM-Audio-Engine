# SPDX-License-Identifier: GPL-3.0-only
# CI ONLY. A synthetic non-target fixture for WDK syntax/signability checks.
# This never installs a driver, assigns a real publisher ID, signs, produces
# catalogs or publishes the temporary INF files as artifacts.
param([Parameter(Mandatory=$true)][string]$ApoDll)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or -not $env:RUNNER_TEMP) {
    throw 'CI only. Do not run this fixture on a personal Windows PC.'
}
$sourceDll = (Resolve-Path -LiteralPath $ApoDll).Path
$root = Join-Path $env:RUNNER_TEMP ("clm-wdk-fixture-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $root | Out-Null
function Find-WdkTool([string]$Name,[string[]]$Roots) {
    $candidates = @()
    $command = Get-Command $Name -ErrorAction SilentlyContinue
    if ($command) { $candidates += Get-Item -LiteralPath $command.Source }
    foreach ($dir in $Roots) {
        if (Test-Path -LiteralPath $dir) {
            $candidates += @(Get-ChildItem -LiteralPath $dir -Filter $Name -File -Recurse -ErrorAction SilentlyContinue)
        }
    }
    $candidates = @($candidates | Where-Object { $_.FullName -notmatch '[\\/](arm|arm64)[\\/]' } | Sort-Object @{Expression={ if($_.FullName -match '[\\/]x64[\\/]'){0}else{1}}}, @{Expression={$_.VersionInfo.FileVersion};Descending=$true})
    if(-not $candidates.Count){ Write-Host ('No candidates for ' + $Name) }
    foreach($f in $candidates){
        $sig = Get-AuthenticodeSignature -LiteralPath $f.FullName
        Write-Host ('Tool candidate: ' + $f.FullName + ' | signature: ' + $sig.Status + ' | signer: ' + $sig.SignerCertificate.Subject)
        if($sig.Status -eq 'Valid' -and $sig.SignerCertificate.Subject -match 'Microsoft'){
            return $f.FullName
        }
    }
    return $null
}
try {
    $sdk = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10'
    $roots = @((Join-Path $sdk 'Tools'),(Join-Path $sdk 'bin'))
    $infverif = Find-WdkTool 'InfVerif.exe' $roots
    $inf2cat = Find-WdkTool 'Inf2Cat.exe' $roots
    if (-not $infverif -or -not $inf2cat) {
        Write-Host 'Installing pinned official Microsoft WDK NuGet package into temporary CI directory.'
        $nuget = (Get-Command nuget.exe -ErrorAction Stop).Source
        $packages = Join-Path $root 'wdk'
        & $nuget install Microsoft.Windows.WDK.x64 -Version 10.0.26100.6584 -OutputDirectory $packages -Source 'https://api.nuget.org/v3/index.json' -NonInteractive -DirectDownload
        if ($LASTEXITCODE -ne 0) { throw 'Microsoft WDK package download failed.' }
        $roots += $packages
        $infverif = Find-WdkTool 'InfVerif.exe' $roots
        $inf2cat = Find-WdkTool 'Inf2Cat.exe' $roots
    }
    if (-not $infverif -or -not $inf2cat) {
        # Microsoft's documented WDK 26100.6584 installer for VS2022, on the disposable hosted runner only.
        Write-Host 'Trying the official signed full WDK installer in CI.'
        $setup = Join-Path $root 'wdksetup.exe'
        Invoke-WebRequest -Uri 'https://go.microsoft.com/fwlink/?linkid=2335869' -OutFile $setup
        $sig = Get-AuthenticodeSignature -LiteralPath $setup
        if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'Microsoft') { throw 'WDK setup publisher signature not verified.' }
        $proc = Start-Process -FilePath $setup -ArgumentList '/quiet /norestart' -Wait -PassThru
        if ($proc.ExitCode -ne 0) { throw ('Microsoft WDK installation did not complete: ' + $proc.ExitCode) }
        $infverif = Find-WdkTool 'InfVerif.exe' $roots
        $inf2cat = Find-WdkTool 'Inf2Cat.exe' $roots
    }
    if (-not $infverif -or -not $inf2cat) { throw 'Trusted InfVerif or Inf2Cat not found. WDK validation was NOT performed.' }
    Write-Host ('InfVerif version: ' + (Get-Item $infverif).VersionInfo.FileVersion)
    Write-Host ('Inf2Cat version: ' + (Get-Item $inf2cat).VersionInfo.FileVersion)
    $component = Join-Path $root 'component'
    $extension = Join-Path $root 'extension'
    New-Item -ItemType Directory -Path $component,$extension | Out-Null
    $fixturePublisher = 'CLM WDK SYNTAX FIXTURE NOT A REAL PUBLISHER'
    $fixtureComponent = 'VEN_TST0&AID_CLM0'
    # This root device identifier has no relationship to the real Corsair target.
    $fixtureModel = 'ROOT\CLM_WDK_SYNTAX_FIXTURE'
    $componentText = Get-Content (Join-Path $PSScriptRoot 'CLM-ApoComponent.inf.template') -Raw
    $componentText = $componentText.Replace('@APPROVED_DATE@','01/01/2024').Replace('@VERIFIED_PUBLISHER@',$fixturePublisher).Replace('@APPROVED_COMPONENT_HWID@',('SWC\'+$fixtureComponent))
    $extensionText = Get-Content (Join-Path $PSScriptRoot 'CLM-HS80-Extension.inf.template') -Raw
    $extensionText = $extensionText.Replace('@APPROVED_DATE@','01/01/2024').Replace('@VERIFIED_PUBLISHER@',$fixturePublisher).Replace('@APPROVED_COMPONENT_ID_WITHOUT_SWC_PREFIX@',$fixtureComponent).Replace('USB\VID_1B1C&PID_0A88&MI_00',$fixtureModel)
    if ($componentText -match '@[A-Z0-9_]+@' -or $extensionText -match '@[A-Z0-9_]+@' -or $extensionText -match 'VID_1B1C' -or $extensionText -notmatch 'ROOT\\CLM_WDK_SYNTAX_FIXTURE') {
        throw 'Unexpected fixture substitution. No validation performed.'
    }
    $componentInf = Join-Path $component 'CLM-ApoComponent.inf'
    $extensionInf = Join-Path $extension 'CLM-HS80-Extension.inf'
    [IO.File]::WriteAllText($componentInf,$componentText,[Text.Encoding]::ASCII)
    [IO.File]::WriteAllText($extensionInf,$extensionText,[Text.Encoding]::ASCII)
    Copy-Item -LiteralPath $sourceDll -Destination (Join-Path $component 'ClmApo.dll')
    Write-Host 'VALIDATION ONLY: non-target synthetic publisher/model, no actual package qualification.'
    $failures = @()
    foreach ($inf in @($componentInf,$extensionInf)) {
        foreach ($mode in @('/w','/h')) {
            Write-Host "InfVerif $mode $(Split-Path -Leaf $inf)"
            & $infverif $mode /v $inf
            if($LASTEXITCODE -ne 0){$failures += "InfVerif $mode $(Split-Path -Leaf $inf) returned $LASTEXITCODE"}
        }
    }
    foreach ($dir in @($component,$extension)) {
        Write-Host "Inf2Cat /nocat $(Split-Path -Leaf $dir)"
        & $inf2cat "/driver:$dir" '/os:10_NI_X64,10_GE_X64' /nocat /verbose
        if($LASTEXITCODE -ne 0){$failures += "Inf2Cat $(Split-Path -Leaf $dir) returned $LASTEXITCODE"}
    }
    if(@(Get-ChildItem -LiteralPath $component,$extension -Filter '*.cat' -File -Recurse).Count -ne 0){throw 'Unexpected catalog created; fixture will be removed.'}
    if($failures.Count){throw ('WDK syntax fixture failed: ' + ($failures -join '; '))}
    Write-Host 'PASS: WDK synthetic INF syntax and signability checks (22H2/24H2). No actual hardware package, catalog, or signature.'
} finally {
    if(Test-Path -LiteralPath $root){Remove-Item -LiteralPath $root -Force -Recurse}
}
