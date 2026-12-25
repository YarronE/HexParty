# Build-time resources only. Each attempt can continue the private partial
# file. A transport success alone must never replace a verified dependency.
function Receive-HexPartyResource([string]$url, [string]$partial) {
    $curl = Join-Path ([Environment]::SystemDirectory) 'curl.exe'
    $resume = (Test-Path -LiteralPath $partial) -and (Get-Item -LiteralPath $partial).Length -gt 0
    if (!(Test-Path -LiteralPath $curl)) {
        Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $partial -TimeoutSec 150 -Resume:$resume
        return
    }
    # Ignore per-user curl configuration. Allow HTTPS redirects for the model CDN.
    $PSNativeCommandUseErrorActionPreference = $false
    $options = @('--disable','--silent','--fail','--location','--max-redirs','8',
        '--proto','=https','--proto-redir','=https','--connect-timeout','20','--max-time','150',
        '--max-filesize','20971520','--output',$partial)
    if ($resume) { $options += @('--continue-at','-') }
    & $curl @options $url
    $status = $LASTEXITCODE
    if ($status -eq 0) { return }
    if ($status -eq 33 -and $resume) {
        # The host declined a byte range. Restart this transfer on the next attempt.
        Remove-Item -LiteralPath $partial -Force
    }
    throw "Resource transfer failed (curl $status)"
}

function Get-HexPartyVerifiedResource(
    [string]$directory, [string]$name, [string]$url, [string]$sha256,
    [scriptblock]$transfer = ${function:Receive-HexPartyResource}
) {
    $dest = Join-Path $directory $name
    if ((Test-Path -LiteralPath $dest) -and (Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash -eq $sha256) {
        return
    }
    $tmp = "$dest.$([Guid]::NewGuid().ToString('N')).tmp"
    try {
        for ($attempt = 1; $attempt -le 4; $attempt++) {
            Write-Host "Fetching $name ($attempt/4)"
            try {
                & $transfer $url $tmp
                break
            } catch {
                if ($attempt -eq 4) { throw }
                Start-Sleep -Milliseconds (400 * $attempt)
            }
        }
        if ((Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash -ne $sha256) {
            throw "Unexpected SHA256 for $name. Check the upstream resource before updating the pinned hash."
        }
        Move-Item -LiteralPath $tmp -Destination $dest -Force
    } finally {
        if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Force }
    }
}
