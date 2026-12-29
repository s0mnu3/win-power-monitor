$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot
try {
    dotnet restore .\WattTray.csproj --locked-mode
    if ($LASTEXITCODE) { throw "Restore failed" }
    dotnet publish .\WattTray.csproj -c Release --no-restore -p:DebugType=None -o .\dist\WattTray
    if ($LASTEXITCODE) { throw "Publish failed" }
    & .\dist\WattTray\WattTray.exe --test | Out-Host
    if ($LASTEXITCODE) { throw "Self-test failed" }
    # Link to screenshots without bundling the image gallery or loading it automatically.
    $readme = Get-Content -Raw -Encoding UTF8 -LiteralPath .\README.md
    $readme -replace '!\[([^\]]+)\]\(docs/([^)]+)\)', '[$1](https://github.com/s0mnu3/win-power-monitor/blob/main/docs/$2)' |
        Set-Content -Encoding UTF8 -LiteralPath .\dist\WattTray\README.md
    Copy-Item -LiteralPath .\CHANGELOG.md,.\install.ps1 -Destination .\dist\WattTray
    New-Item -ItemType Directory -Path .\dist\WattTray\licenses -Force | Out-Null
    Copy-Item -Path .\licenses\*.txt -Destination .\dist\WattTray\licenses
    Compress-Archive -LiteralPath .\dist\WattTray -DestinationPath .\dist\WattTray-win-x64.zip -Force -CompressionLevel Optimal
    $hash=(Get-FileHash .\dist\WattTray-win-x64.zip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  WattTray-win-x64.zip" | Set-Content -Encoding ascii .\dist\SHA256SUMS.txt
    Get-Content .\dist\SHA256SUMS.txt
}
finally { Pop-Location }
