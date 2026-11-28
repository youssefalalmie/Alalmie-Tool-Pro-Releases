$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
dotnet publish src/Alalmie.Tool/Alalmie.Tool.csproj -c Release -r win-x64 --self-contained true -o artifacts/win-x64
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
dotnet publish src/Alalmie.Update/Alalmie.Update.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:DebugType=None -o artifacts/update-helper
if ($LASTEXITCODE -ne 0) { throw 'Update helper publish failed' }
Copy-Item artifacts/update-helper/Alalmie.Update.exe artifacts/win-x64/Alalmie.Update.exe -Force
Write-Host 'Output: artifacts/win-x64/Alalmie.Tool.exe'