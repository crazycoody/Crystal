$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath (Join-Path $PSScriptRoot '../..')
try {
    $root = 'Build/Crystal-win-x64'
    # Keep publishing independent of Avalonia user-profile log permissions.
    dotnet publish Client/Client.csproj -p:UsedAvaloniaProducts= -f net8.0 -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "$root/Client"
    if ($LASTEXITCODE) { throw 'Client publish failed' }
    dotnet publish Tests/MacWorld -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "$root/Helpers/MacWorld"
    if ($LASTEXITCODE) { throw 'Local server publish failed' }
    Copy-Item -Path @('LICENSE*', 'THIRD-PARTY-NOTICES.md', 'Client/Platform/README.md', 'Client/Platform/Windows.txt', 'Tests/check-windows.ps1', 'Tests/check-portable.py', 'Tests/check-partial-assets.py', 'Tests/check-patch.py', 'Tests/check-installed-assets.py', 'Tests/check-live-assets.py') -Destination $root
} finally {
    Pop-Location
}
