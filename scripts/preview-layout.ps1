param([switch]$NoWatch, [ValidateRange(1024,65535)][int]$Port = 5180)
$ErrorActionPreference = 'Stop'
$previewProject = Join-Path $PSScriptRoot '../src/Nocturne.Preview/Nocturne.Preview.csproj'
$previewUrl = "http://127.0.0.1:$Port"
Write-Host "Nocturne layout sandbox: $previewUrl"
Write-Host 'Demo data only. This project has no Firebase connection. Press Ctrl+C to stop.'
if ($NoWatch) {
    & dotnet run --project $previewProject --no-launch-profile --urls $previewUrl
} else {
    & dotnet watch --non-interactive --project $previewProject run --no-launch-profile --urls $previewUrl
}
exit $LASTEXITCODE
