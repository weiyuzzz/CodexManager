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

# Include only the unmodified native CLI used for app-server stdio.
$archive = [IO.Path]::GetTempFileName()
try {
    Invoke-WebRequest -UseBasicParsing -Uri 'https://registry.npmjs.org/@openai/codex/-/codex-0.180.0-win32-x64.tgz' -OutFile $archive
    if ((Get-FileHash $archive -Algorithm SHA512).Hash -ne '77696f2fcf4f1b622a50ea05eba11e18e50ff6cc215dc5c3ae370452a7f4a04c1aea35166c61a98baa67656ba0af852caac1cd70f80c940e499c720d447ea0d1') {
        throw 'CLI archive checksum mismatch'
    }
    New-Item -ItemType Directory -Force release/cli | Out-Null
    tar.exe -xzf $archive -C release/cli --strip-components 4 package/vendor/x86_64-pc-windows-msvc/bin/codex.exe
    if ($LASTEXITCODE) {throw 'CLI extraction failed'}
    foreach ($file in 'LICENSE','NOTICE') {
        Invoke-WebRequest -UseBasicParsing -Uri "https://raw.githubusercontent.com/openai/codex/rust-v0.180.0/$file" -OutFile "release/cli/$file"
    }
} finally {
    Remove-Item -LiteralPath $archive
}
