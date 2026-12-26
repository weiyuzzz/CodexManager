$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
dotnet build CodexManager.sln -c Release -warnaserror
if ($LASTEXITCODE) {throw 'Build failed'}
dotnet run --project tests -c Release --no-build
if ($LASTEXITCODE) {throw 'Tests failed'}
dotnet publish src/Desktop -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o release
if ($LASTEXITCODE) {throw 'Publish failed'}
$test = Start-Process -FilePath (Resolve-Path 'release/CodexManager.exe') -ArgumentList '--smoke-test' -PassThru -Wait
if ($test.ExitCode -ne 0) {throw 'Windows smoke test failed'}
Write-Host 'Windows smoke test passed.'
