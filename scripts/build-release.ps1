param(
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root "dist"
$project = Join-Path $root "src\HavitOpen\HavitOpen.csproj"
$tests = Join-Path $root "tests\HavitMs967.SelfTest\HavitMs967.SelfTest.csproj"
$solution = Join-Path $root "HavitOpen.slnx"

Write-Host "== 1/3 Running self-tests =="
dotnet run --project $tests -c Release
if ($LASTEXITCODE -ne 0) {
    throw "Self-tests failed; release packaging aborted."
}

Write-Host "== 2/3 Building solution =="
dotnet build $solution -c Release
if ($LASTEXITCODE -ne 0) {
    throw "Build failed; release packaging aborted."
}

Write-Host "== 3/3 Publishing self-contained single-file app =="
if (Test-Path $dist) {
    Remove-Item -Recurse -Force $dist
}
New-Item -ItemType Directory -Path $dist | Out-Null

dotnet publish $project -c Release -r $Runtime --self-contained true -o $dist `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) {
    throw "Publish failed."
}

$exe = Join-Path $dist "HavitOpen.exe"
if (-not (Test-Path $exe)) {
    throw "Expected output not found: $exe"
}

# Keep only the single-file EXE in dist (no PDB/XML/localization leftovers).
Get-ChildItem $dist -Force | Where-Object { $_.Name -ne "HavitOpen.exe" } | Remove-Item -Recurse -Force

$hash = (Get-FileHash $exe -Algorithm SHA256).Hash
"$hash  HavitOpen.exe" | Set-Content -Encoding ASCII (Join-Path $dist "SHA256SUMS.txt")

$sizeMb = [math]::Round((Get-Item $exe).Length / 1MB, 1)
Write-Host ""
Write-Host "Release ready: $exe ($sizeMb MB)"
Write-Host "SHA-256: $hash"
