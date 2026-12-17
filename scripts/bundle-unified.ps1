<#
.SYNOPSIS
    Builds the unified all-in-one LIME Harness Windows x64 bundle containing:
      - LIME Harness.exe (self-contained .NET 10 WinForms + WebView2)
      - runtimes\strata\  (headless Strata Node host, control, and runtime resources)
      - runtimes\dsh\     (headless DeepSeek Harness CLI & primary runtime; preserves all ~/.dsh plugins!)
      - Adapters\       (verified Qwen4-35B-A3B Loop adapter and license)
      - THIRD_PARTY_NOTICES.md

.DESCRIPTION
    Pulls Strata (MIT, Niko1221/Strata) and DeepSeek Harness (MIT, deepseek-ai/deepseek-harness)
    from either your local Windows installs (%LOCALAPPDATA%\Programs\...) or downloads and extracts
    the official Windows releases cleanly via 7-Zip so zero separate installers are needed by end users.
#>
[CmdletBinding()]
param(
    [string]$OutputDir = "dist\LIME-Harness-Unified-win-x64",
    [string]$ZipPath = "dist\LIME-Harness-v4.7.4-Unified-win-x64.zip",
    [switch]$PreferLocalInstalls,
    [switch]$SkipZip
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
Push-Location $RepoRoot

function Find-7Zip {
    $candidates = @(
        (Get-Command 7z -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -ErrorAction SilentlyContinue),
        "C:\Program Files\7-Zip\7z.exe",
        "C:\Program Files (x86)\7-Zip\7z.exe"
    ) | Where-Object { $_ -and (Test-Path $_) }
    return $candidates | Select-Object -First 1
}

try {
    $FullOut = Join-Path $RepoRoot $OutputDir
    $StageTmp = Join-Path $RepoRoot ("dist\_stage_" + [guid]::NewGuid().ToString("N"))
    if (Test-Path -LiteralPath $FullOut) { throw "Choose a new -OutputDir to avoid mixing old files into the bundle." }
    New-Item -ItemType Directory -Force -Path $FullOut, $StageTmp | Out-Null

    Write-Host "[1/4] Publishing LIME Harness (.NET 10 self-contained win-x64)..." -ForegroundColor Green
    dotnet publish "LocalAIStarterPack\LocalAIStarterPack.csproj" `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -o $FullOut
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

    foreach ($guide in @("visual","interface","game","research","engineering")) {
        if (-not (Test-Path -LiteralPath (Join-Path $FullOut "Knowledge\lime-$guide.md") -PathType Leaf)) {
            throw "Missing bundled LIME guide: $guide"
        }
    }

    $StrataDest = Join-Path $FullOut "runtimes\strata"
    $DshDest = Join-Path $FullOut "runtimes\dsh"
    New-Item -ItemType Directory -Force -Path $StrataDest, $DshDest | Out-Null

    $SevenZip = Find-7Zip

    # =========================================================================
    # 2. Stage Strata Headless Runtime (MIT — Niko1221/Strata)
    # =========================================================================
    Write-Host "[2/4] Staging Strata headless runtime..." -ForegroundColor Green
    $LocalStrata = Join-Path $env:LOCALAPPDATA "Programs\Strata"
    if ($PreferLocalInstalls -and (Test-Path $LocalStrata)) {
        Write-Host "      Copying from local Strata install: $LocalStrata"
        Copy-Item -Path (Join-Path $LocalStrata "*") -Destination $StrataDest -Recurse -Force
    }
    else {
        $latestJson = Invoke-RestMethod -Uri "https://github.com/Niko1221/Strata/releases/latest/download/latest.json"
        $strataVer = $latestJson.version
        $strataUrl = $latestJson.platforms.'windows-x86_64'.url
        if (-not $strataUrl) { throw "Could not resolve Strata windows-x86_64 release URL." }

        $strataExe = Join-Path $StageTmp "Strata-$strataVer-setup.exe"
        Write-Host "      Downloading Strata v$strataVer from $strataUrl"
        Invoke-WebRequest -Uri $strataUrl -OutFile $strataExe

        if (-not $SevenZip) { throw "7-Zip (7z.exe) is required to unpack NSIS installers cleanly. Install 7-Zip or pass -PreferLocalInstalls." }
        $strataExtract = Join-Path $StageTmp "strata_extracted"
        & $SevenZip x $strataExe "-o$strataExtract" -y | Out-Null

        # Copy headless runtime resources (node, host, control, engine-bundle) without NSIS metadata
        foreach ($item in @("resources", "node", "host", "control", "engine-bundle", "strata-desktop.exe")) {
            $src = Join-Path $strataExtract $item
            if (Test-Path $src) {
                Copy-Item -Path $src -Destination $StrataDest -Recurse -Force
            }
        }
        Set-Content -Path (Join-Path $StrataDest "version.txt") -Value $strataVer -Encoding UTF8
    }

    # =========================================================================
    # 3. Stage DeepSeek Harness Headless Runtime (MIT — deepseek-ai/deepseek-harness)
    # =========================================================================
    Write-Host "[3/4] Staging DeepSeek Harness headless runtime..." -ForegroundColor Green
    $LocalDsh = Join-Path $env:LOCALAPPDATA "Programs\DeepSeek Harness"
    if ($PreferLocalInstalls -and (Test-Path $LocalDsh)) {
        Write-Host "      Copying from local DeepSeek Harness install: $LocalDsh"
        Copy-Item -Path (Join-Path $LocalDsh "*") -Destination $DshDest -Recurse -Force
    }
    else {
        $feedResp = Invoke-WebRequest -Uri "https://download.deepseek.com/dsh-desk/feeds/win-x64/nightly.yml" -UseBasicParsing
        $feedYml = if ($feedResp.Content -is [byte[]]) { [System.Text.Encoding]::UTF8.GetString($feedResp.Content) } else { [string]$feedResp.Content }
        $verMatch = [regex]::Match($feedYml, "(?m)^version:\s*['""]?([^\s'""]+)['""]?")
        $urlMatch = [regex]::Match($feedYml, "https://[^\s'""]+deepseek-harness[^\s'""]+\.exe", [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
        if (-not $urlMatch.Success) { throw "Could not resolve DeepSeek Harness Windows release URL from feed." }

        $dshVer = if ($verMatch.Success) { $verMatch.Groups[1].Value } else { "latest" }
        $dshUrl = $urlMatch.Value
        $dshExe = Join-Path $StageTmp "deepseek-harness-$dshVer-win-x64.exe"
        Write-Host "      Downloading DeepSeek Harness v$dshVer from $dshUrl"
        Invoke-WebRequest -Uri $dshUrl -OutFile $dshExe

        if (-not $SevenZip) { throw "7-Zip (7z.exe) is required to unpack DeepSeek Harness installer. Install 7-Zip or pass -PreferLocalInstalls." }
        $dshExtract = Join-Path $StageTmp "dsh_extracted"
        & $SevenZip x $dshExe "-o$dshExtract" -y | Out-Null

        # NSIS electron-builder wraps payload in $PLUGINSDIR\app-64.7z
        $app64 = Get-ChildItem -Path $dshExtract -Recurse -Filter "app-64.7z" | Select-Object -First 1
        if ($app64) {
            & $SevenZip x $app64.FullName "-o$DshDest" -y | Out-Null
        }
        else {
            Copy-Item -Path (Join-Path $dshExtract "*") -Destination $DshDest -Recurse -Force
        }
        Set-Content -Path (Join-Path $DshDest "version.txt") -Value $dshVer -Encoding UTF8
    }

    # Pin the published Strata sidecar, separate from ESP and the model weights.
    $adapterName = "Qwen4-35B-A3B-Loop.safetensors"
    $adapterHash = "072faae7c344eaa807fa19c0e6c2a1d87bec7503452f5403be75d05e2210b7f2"
    $adapterDir = Join-Path $FullOut "Adapters"
    New-Item -ItemType Directory -Force -Path $adapterDir | Out-Null
    $vectorName = "Qwen4-35B-A3B-experimental-speed-projection.gguf"
    $vectorPath = Join-Path $adapterDir $vectorName
    if ((Get-FileHash -LiteralPath $vectorPath -Algorithm SHA256).Hash -ne "c457b10f1e9996c04fde29cdb7aef5f7d63ab0920785f89b6958f5bb8c0704de") {
        throw "Qwen4 projection checksum mismatch."
    }
    $adapterPath = Join-Path $adapterDir $adapterName
    $adapterUri = "https://huggingface.co/strata-engine/Qwen4-35B-A3B-Strata/resolve/7075570aadec5c33168c9295521d032bc2b83c48/$adapterName"
    Write-Host "      Staging Qwen4 35B Loop adapter (147 MB)"
    Invoke-WebRequest -Uri $adapterUri -OutFile $adapterPath -MaximumRetryCount 3 -RetryIntervalSec 5
    if ((Get-FileHash -LiteralPath $adapterPath -Algorithm SHA256).Hash -ne $adapterHash) {
        throw "Unexpected Qwen4 35B adapter checksum. The bundle will not be published."
    }
    Copy-Item -LiteralPath "docs\licenses\Qwen4-Loop-Apache-2.0.txt" -Destination $adapterDir

    # Include third-party notices
    if (Test-Path (Join-Path $RepoRoot "THIRD_PARTY_NOTICES.md")) {
        Copy-Item -Path (Join-Path $RepoRoot "THIRD_PARTY_NOTICES.md") -Destination $FullOut -Force
    }
    if (Test-Path (Join-Path $RepoRoot "LICENSE")) {
        Copy-Item -Path (Join-Path $RepoRoot "LICENSE") -Destination $FullOut -Force
    }

    Copy-Item -LiteralPath "docs\chat-studio.md","docs\START-HERE.txt" -Destination $FullOut
    foreach ($file in @("LIME Harness.exe","runtimes\strata\node\node.exe","runtimes\strata\host\server\index.mjs",
        "runtimes\dsh\DeepSeek Harness.exe","runtimes\dsh\resources\app.asar","runtimes\dsh\resources\runtime\cli\bin\dsh.cmd")) {
        if (-not (Test-Path -LiteralPath (Join-Path $FullOut $file) -PathType Leaf)) { throw "Incomplete bundle, missing $file" }
    }
    if (-not $SkipZip) {
        Write-Host "[4/4] Packaging unified portable archive: $ZipPath" -ForegroundColor Green
        $FullZip = Join-Path $RepoRoot $ZipPath
        if (Test-Path -LiteralPath $FullZip) { throw "Choose a new -ZipPath to preserve the previous archive." }
        $ZipParent = Split-Path -Parent $FullZip
        if ($ZipParent) { New-Item -ItemType Directory -Force -Path $ZipParent | Out-Null }
        if ($SevenZip) {
            Push-Location -LiteralPath $FullOut
            try {
                & $SevenZip a -tzip -mx=3 $FullZip "*" "-x!LIME Harness.pdb" "-x!Microsoft.Web.WebView2*.xml" | Out-Null
                if ($LASTEXITCODE -ne 0) { throw "7-Zip packaging failed." }
            }
            finally { Pop-Location }
            & $SevenZip t $FullZip | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "Archive integrity check failed." }
        }
        else {
            Compress-Archive -Path (Join-Path $FullOut "*") -DestinationPath $FullZip -Force
        }
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $archive = [IO.Compression.ZipFile]::OpenRead($FullZip)
        try {
            foreach ($entry in @("LIME Harness.exe", "START-HERE.txt", "Adapters/$adapterName", "Adapters/$vectorName", "Adapters/Qwen4-Loop-Apache-2.0.txt")) {
                if (-not $archive.GetEntry($entry)) { throw "Missing at ZIP root: $entry" }
            }
        }
        finally { $archive.Dispose() }
        $hash = (Get-FileHash -LiteralPath $FullZip -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $([IO.Path]::GetFileName($FullZip))" | Set-Content -LiteralPath "$FullZip.sha256" -Encoding Ascii
        Write-Host "Done! Unified bundle ready at: $FullZip" -ForegroundColor Cyan
    }
    else {
        Write-Host "Done! Unified bundle directory ready at: $FullOut" -ForegroundColor Cyan
    }
}
finally {
    if ($StageTmp -and (Test-Path -LiteralPath $StageTmp)) {
        Remove-Item -LiteralPath $StageTmp -Recurse -Force -ErrorAction SilentlyContinue
    }
    Pop-Location
}
