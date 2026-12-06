param(
    [string[]]$Weights = @('Regular', 'Semibold'),
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $repoRoot 'Assets\Fonts'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$wantedFiles = $Weights | ForEach-Object { "MiSans-$_.ttf" }
$allPresent = $true
foreach ($f in $wantedFiles) {
    $targetPath = Join-Path $outDir $f
    if (-not (Test-Path $targetPath) -or (Get-Item $targetPath).Length -lt 100000) {
        $allPresent = $false
        break
    }
}

if ($allPresent -and -not $Force) {
    Write-Host "Official MiSans fonts already present in $outDir ($($wantedFiles -join ', '))."
    exit 0
}

$url = 'https://cdn.cnbj1.fds.api.mi-img.com/vipmlmodel/font/MiSans/MiSans.zip'
$cacheDir = Join-Path $env:TEMP 'VoltDock_FontCache'
New-Item -ItemType Directory -Force -Path $cacheDir | Out-Null
$zipPath = Join-Path $cacheDir 'MiSans.zip'

if (-not (Test-Path $zipPath) -or (Get-Item $zipPath).Length -lt 10000000 -or $Force) {
    $downloaded = $false
    for ($attempt = 1; $attempt -le 3; $attempt++) {
        try {
            Write-Host "Fetching official unmodified MiSans package from Xiaomi CDN (attempt $attempt/3)..."
            Invoke-WebRequest -Uri $url -OutFile $zipPath -TimeoutSec 120
            if ((Test-Path $zipPath) -and (Get-Item $zipPath).Length -ge 10000000) {
                $downloaded = $true
                break
            }
        }
        catch {
            Write-Warning "Attempt $attempt failed: $($_.Exception.Message)"
            if ($attempt -lt 3) { Start-Sleep -Seconds 3 }
        }
    }
    if (-not $downloaded) {
        throw "Failed to download MiSans.zip from $url after 3 attempts."
    }
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
try {
    $extracted = 0
    foreach ($entry in $archive.Entries) {
        if ($entry.FullName -like '__MACOSX*' -or $entry.Length -eq 0) {
            continue
        }
        if ($wantedFiles -contains $entry.Name) {
            $dst = Join-Path $outDir $entry.Name
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dst, $true)

            # Verify valid TrueType sfnt header (0x00 0x01 0x00 0x00)
            $hdr = New-Object byte[] 4
            $fs = [IO.File]::OpenRead($dst)
            try { [void]$fs.Read($hdr, 0, 4) } finally { $fs.Dispose() }
            if ($hdr[0] -ne 0 -or $hdr[1] -ne 1 -or $hdr[2] -ne 0 -or $hdr[3] -ne 0) {
                throw "Invalid TrueType header in $($entry.Name)"
            }
            $extracted++
            Write-Host ("Extracted: " + $entry.Name + " (" + [math]::Round((Get-Item $dst).Length / 1MB, 2) + " MB)")
        }
    }

    if ($extracted -ne $wantedFiles.Count) {
        throw "Expected $($wantedFiles.Count) MiSans font files, extracted $extracted."
    }
}
finally {
    $archive.Dispose()
}

Write-Host "MiSans build-time fonts ready in $outDir (unmodified official Xiaomi TTFs)."
