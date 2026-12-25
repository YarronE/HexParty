# Model files are pinned at build time and never fetched when the application starts.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $dir = New-Item -ItemType Directory -Force -Path 'desktop/models'
    . (Join-Path $PSScriptRoot 'verified-resource.ps1')
    Get-HexPartyVerifiedResource $dir.FullName 'rec.onnx' 'https://huggingface.co/SWHL/RapidOCR/resolve/main/PP-OCRv4/ch_PP-OCRv4_rec_infer.onnx?download=true' '48fc40f24f6d2a207a2b1091d3437eb3cc3eb6b676dc3ef9c37384005483683b'
    Get-HexPartyVerifiedResource $dir.FullName 'ppocr_keys_v1.txt' 'https://raw.githubusercontent.com/PaddlePaddle/PaddleOCR/main/ppocr/utils/ppocr_keys_v1.txt' 'a1c84d9bdb9ab29043c58896224d32941783eb821629618416dcb08f12886492'
    Get-HexPartyVerifiedResource $dir.FullName 'riotgames.pem' 'https://static.developer.riotgames.com/docs/lol/riotgames.pem' 'da884275737f024b33c93ae5d28bdb002768a3cb73752ab40254a32218193521'
    node tools/desktop.mjs
    if ($LASTEXITCODE -ne 0) { throw 'UI build failed' }
    & (Join-Path $PSScriptRoot 'desktop-icon.ps1')
} finally { Pop-Location }
