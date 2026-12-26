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
        # Validate the Microsoft author signature on the exact official NuGet
        # archive before extracting it. Individual Inf2Cat Authenticode can
        # return UnknownError for the internal build-tools cert. In this CI
        # only, the validated outer package supplies cryptographic provenance.
        # The production driver trust requirements are NOT changed.
        try {
            $nuget = (Get-Command nuget.exe -ErrorAction Stop).Source
            $package = Join-Path $root 'Microsoft.Windows.WDK.x64.10.0.26100.6584.nupkg'
            Invoke-WebRequest -Uri 'https://api.nuget.org/v3-flatcontainer/microsoft.windows.wdk.x64/10.0.26100.6584/microsoft.windows.wdk.x64.10.0.26100.6584.nupkg' -OutFile $package
            # Microsoft documented author certificates (2026 update, including
            # older certificates for previously signed packages).
            $pins = '3F9001EA83C560D712C24CF213C3D312CB3BFF51EE89435D3430BD06B5D0EECE;AA12DA22A49BCE7D5C1AE64CC1F3D892F150DA76140F210ABD2CBFFCA2C18A27;566A31882BE208BE4422F7CFD66ED09F5D4524A5994F50CCC8B05EC0528C1353;9A1B131BEE0605433056A4EA3815478A8E177961A968C6C0027C1093D1FEB630'
            & $nuget verify -Signatures $package -CertificateFingerprint $pins -NonInteractive -Verbosity detailed
            if ($LASTEXITCODE -ne 0) { throw 'Official WDK NuGet author signature did not verify.' }
            $packages = Join-Path $root 'verified-wdk'
            [System.IO.Compression.ZipFile]::ExtractToDirectory($package,$packages)
            Write-Host ('Verified Microsoft WDK package SHA256: ' + (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash)
            if (-not $infverif) { $infverif = Find-WdkTool 'InfVerif.exe' @($packages) }
            if (-not $inf2cat) {
                $candidate = @(Get-ChildItem -LiteralPath $packages -Recurse -Filter Inf2Cat.exe -File | Where-Object FullName -match '[\\/]x86[\\/]')
                if($candidate.Count -ne 1){ throw 'Unexpected Inf2Cat layout inside verified WDK archive.' }
                $sig = Get-AuthenticodeSignature -LiteralPath $candidate[0].FullName
                if($sig.Status -eq 'Valid' -and $sig.SignerCertificate.Subject -match 'Microsoft'){
                    $inf2cat = $candidate[0].FullName
                } elseif($sig.Status -eq 'UnknownError' -and $sig.SignerCertificate.Subject -match 'O=Microsoft Corporation'){
                    Write-Host 'CI ONLY: Inf2Cat individual signature UnknownError; using exact binary in Microsoft author-signed, verified NuGet archive.'
                    Write-Host ('Individual Authenticode message: ' + $sig.StatusMessage)
                    $inf2cat = $candidate[0].FullName
                } else {
                    throw ('Inf2Cat signature status not accepted: ' + $sig.Status)
                }
            }
        } catch {
            Write-Warning ('WDK tool provenance unavailable: ' + $_.Exception.Message)
        }
    }
    if ($infverif) { Write-Host ('InfVerif version: ' + (Get-Item $infverif).VersionInfo.FileVersion) }
    else { Write-Warning 'Trusted InfVerif not available.' }
    if ($inf2cat) { Write-Host ('Inf2Cat version: ' + (Get-Item $inf2cat).VersionInfo.FileVersion) }
    else { Write-Warning 'Trusted Inf2Cat not available.' }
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
    if(-not $infverif){$failures += "InfVerif NOT RUN (tool trust)"}
    else { foreach ($inf in @($componentInf,$extensionInf)) {
        foreach ($mode in @('/w','/h')) {
            Write-Host "InfVerif $mode $(Split-Path -Leaf $inf)"
            & $infverif $mode /v $inf
            if($LASTEXITCODE -ne 0){$failures += "InfVerif $mode $(Split-Path -Leaf $inf) returned $LASTEXITCODE"}
        }
    }
    }
    if(-not $inf2cat){$failures += "Inf2Cat NOT RUN (tool trust)"}
    else { foreach ($dir in @($component,$extension)) {
        Write-Host "Inf2Cat /nocat $(Split-Path -Leaf $dir)"
        & $inf2cat "/driver:$dir" '/os:10_NI_X64,10_GE_X64' /nocat /verbose
        if($LASTEXITCODE -ne 0){$failures += "Inf2Cat $(Split-Path -Leaf $dir) returned $LASTEXITCODE"}
    }
    }
    if(@(Get-ChildItem -LiteralPath $component,$extension -Filter '*.cat' -File -Recurse).Count -ne 0){throw 'Unexpected catalog created; fixture will be removed.'}
    if($failures.Count){throw ('WDK syntax fixture failed: ' + ($failures -join '; '))}
    Write-Host 'PASS: WDK synthetic INF syntax and signability checks (22H2/24H2). No actual hardware package, catalog, or signature.'
} finally {
    if(Test-Path -LiteralPath $root){Remove-Item -LiteralPath $root -Force -Recurse}
}
