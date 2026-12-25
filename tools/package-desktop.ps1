#Requires -Version 7.2
# Only explicitly listed files enter the portable archive.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    & "$root/tests/verified-resource.ps1"
    node --test tests/*.test.cjs
    if ($LASTEXITCODE -ne 0) { throw 'Recommendation and scoring tests failed' }
    & "$PSScriptRoot/prepare-desktop.ps1"
    $project = 'desktop/HexParty.Desktop.csproj'
    $version = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
    $scratch = New-Item -ItemType Directory -Force -Path ".cache/publish-$([guid]::NewGuid().ToString('N'))"
    $bin = Join-Path $scratch.FullName 'bin'
    $stage = New-Item -ItemType Directory -Path (Join-Path $scratch.FullName 'HexParty')
    $notices = New-Item -ItemType Directory -Path (Join-Path $stage.FullName 'third-party')

    dotnet restore $project --locked-mode --source https://api.nuget.org/v3/index.json
    if ($LASTEXITCODE -ne 0) { throw 'Dependency restore failed' }
    dotnet publish $project --configuration Release --no-restore --output $bin
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
    $exe = Join-Path $stage.FullName 'HexParty.exe'
    Copy-Item -LiteralPath "$bin/HexParty.exe" -Destination $exe
    Copy-Item -LiteralPath 'dist/HexParty.html','LICENSE','NOTICE.md','使用说明.md' -Destination $stage.FullName
    Copy-Item -LiteralPath 'desktop/third-party/Apache-2.0.txt','desktop/third-party/MODEL_LICENSES.md' -Destination $notices.FullName
    $assets = Get-Content 'desktop/obj/project.assets.json' -Raw | ConvertFrom-Json -AsHashtable
    $versions = @{}
    foreach ($key in $assets.libraries.Keys) {
        $pair = $key.Split('/')
        $versions[$pair[0]] = $pair[1]
    }
    foreach ($framework in $assets.project.frameworks.Values) {
        foreach ($package in $framework.downloadDependencies) {
            $versions[$package.name] = $package.version.TrimStart('[').Split(',')[0].Trim()
        }
    }
    function Copy-LicenseFiles([string]$id, [string[]]$files) {
        $folder = $id.ToLowerInvariant() + '/' + $versions[$id]
        foreach ($file in $files) {
            $found = $false
            foreach ($path in $assets.packageFolders.Keys) {
                $source = Join-Path $path "$folder/$file"
                if (Test-Path -LiteralPath $source) {
                    $dest = "$id-$file"
                    if (!$dest.EndsWith('.txt',[StringComparison]::OrdinalIgnoreCase)) { $dest += '.txt' }
                    Copy-Item -LiteralPath $source -Destination (Join-Path $notices.FullName $dest)
                    $found = $true
                    break
                }
            }
            if (!$found) { throw "License missing for $folder/$file" }
        }
    }
    Copy-LicenseFiles 'Microsoft.NETCore.App.Runtime.win-x64' @('LICENSE.TXT','THIRD-PARTY-NOTICES.TXT')
    Copy-LicenseFiles 'Microsoft.WindowsDesktop.App.Runtime.win-x64' @('LICENSE')
    Copy-LicenseFiles 'Microsoft.ML.OnnxRuntime' @('LICENSE','ThirdPartyNotices.txt')
    Copy-LicenseFiles 'Microsoft.ML.OnnxRuntime.Managed' @('LICENSE.txt','ThirdPartyNotices.txt')
    Copy-LicenseFiles 'System.Numerics.Tensors' @('LICENSE.TXT','THIRD-PARTY-NOTICES.TXT')
    Copy-LicenseFiles 'Microsoft.Web.WebView2' @('LICENSE.txt','NOTICE.txt')

    foreach ($test in '--self-test','--smoke-test') {
        $outLog = Join-Path $scratch.FullName "$test-output.log"
        $errLog = Join-Path $scratch.FullName "$test-errors.log"
        $process = Start-Process -FilePath $exe -WorkingDirectory $stage.FullName -ArgumentList $test -PassThru -WindowStyle Hidden -RedirectStandardOutput $outLog -RedirectStandardError $errLog
        if (!$process.WaitForExit(120000)) { throw "Test timed out $test" }
        Get-Content -LiteralPath $outLog,$errLog
        if ($process.ExitCode -ne 0) { throw "Test failed $test, exit $($process.ExitCode)" }
    }
    $zipName = "HexParty-$version-win-x64.zip"
    $archive = Join-Path $scratch.FullName $zipName
    [IO.Compression.ZipFile]::CreateFromDirectory($stage.FullName, $archive, [IO.Compression.CompressionLevel]::Optimal, $true, [Text.Encoding]::UTF8)
    $dest = New-Item -ItemType Directory -Force -Path 'dist/HexParty-Desktop'
    Copy-Item -LiteralPath "$exe","$($stage.FullName)/HexParty.html","$($stage.FullName)/LICENSE","$($stage.FullName)/NOTICE.md","$($stage.FullName)/使用说明.md" -Destination $dest.FullName -Force
    $null = New-Item -ItemType Directory -Force -Path (Join-Path $dest.FullName 'third-party')
    Get-ChildItem -LiteralPath $notices.FullName -File | Copy-Item -Destination (Join-Path $dest.FullName 'third-party') -Force
    Copy-Item -LiteralPath $archive -Destination 'dist/' -Force
    Get-FileHash -Algorithm SHA256 -LiteralPath "dist/$zipName","dist/HexParty-Desktop/HexParty.exe" | Format-List
} finally { Pop-Location }
