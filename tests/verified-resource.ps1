# All inputs are synthetic. Never fetch a public file in this test.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../tools/verified-resource.ps1')
$folder = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('HexParty-Test-' + [guid]::NewGuid().ToString('N')))
$destination = Join-Path $folder.FullName 'fixture'
$hash = 'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad'
try {
    $state = @{ tries = 0 }
    $transfer = {
        param($url, $partial)
        $state.tries++
        if ($state.tries -eq 1) {
            [IO.File]::WriteAllText($partial,'ab')
            throw 'Simulated interrupted connection'
        }
        if ([IO.File]::ReadAllText($partial) -ne 'ab') { throw 'Partial bytes not retained' }
        [IO.File]::AppendAllText($partial,'c')
    }
    Get-HexPartyVerifiedResource $folder.FullName 'fixture' 'synthetic' $hash $transfer
    Get-HexPartyVerifiedResource $folder.FullName 'fixture' 'synthetic' $hash $transfer
    if ($state.tries -ne 2 -or [IO.File]::ReadAllText($destination) -ne 'abc') { throw 'Missing cache hit or retry' }
    $failed = $false
    try {
        Get-HexPartyVerifiedResource $folder.FullName 'fixture' 'synthetic' ('0' * 64) {
            param($url, $partial)
            [IO.File]::WriteAllText($partial,'wrong file')
        }
    } catch { $failed = $_.Exception.Message -like 'Unexpected SHA256*' }
    if (!$failed -or [IO.File]::ReadAllText($destination) -ne 'abc' -or
        @(Get-ChildItem -LiteralPath $folder.FullName -Filter '*.tmp').Count) { throw 'Failed integrity check' }
    Write-Host 'PASS build transfer resumes, reuses verified files and rejects invalid replacements'
} finally {
    if (Test-Path -LiteralPath $destination) { Remove-Item -LiteralPath $destination -Force }
    [IO.Directory]::Delete($folder.FullName, $false)
}
