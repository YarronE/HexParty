# Model files are pinned at build time and never fetched when the application starts.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $dir = New-Item -ItemType Directory -Force -Path 'desktop/models'
    function Get-VerifiedResource([string]$name, [string]$url, [string]$sha256) {
        $dest = Join-Path $dir.FullName $name
        if ((Test-Path -LiteralPath $dest) -and ((Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash -eq $sha256)) {
            return
        }
        $tmp = "$dest.$([Guid]::NewGuid().ToString('N')).tmp"
        try {
            Write-Host "Fetching $name"
            Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $tmp -TimeoutSec 150
            if ((Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash -ne $sha256) {
                throw "Unexpected SHA256 for $name. Check the upstream resource before updating the pinned hash."
            }
            Move-Item -LiteralPath $tmp -Destination $dest -Force
        } finally {
            if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Force }
        }
    }
    Get-VerifiedResource 'rec.onnx' 'https://huggingface.co/SWHL/RapidOCR/resolve/main/PP-OCRv4/ch_PP-OCRv4_rec_infer.onnx' '48fc40f24f6d2a207a2b1091d3437eb3cc3eb6b676dc3ef9c37384005483683b'
    Get-VerifiedResource 'ppocr_keys_v1.txt' 'https://raw.githubusercontent.com/PaddlePaddle/PaddleOCR/main/ppocr/utils/ppocr_keys_v1.txt' 'a1c84d9bdb9ab29043c58896224d32941783eb821629618416dcb08f12886492'
    Get-VerifiedResource 'riotgames.pem' 'https://static.developer.riotgames.com/docs/lol/riotgames.pem' 'da884275737f024b33c93ae5d28bdb002768a3cb73752ab40254a32218193521'
    node tools/desktop.mjs
    if ($LASTEXITCODE -ne 0) { throw 'UI build failed' }
    & (Join-Path $PSScriptRoot 'desktop-icon.ps1')
} finally { Pop-Location }
