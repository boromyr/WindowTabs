<#
  Builds the public release: installer (needs the .NET 10 Desktop Runtime, installed by Setup if missing)
  and a portable zip (self-contained, no runtime needed). Output goes to build\dist.
  Usage: .\installer\release.ps1 -Version 1.0.0
#>
param([string]$Version = "1.0.0")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root "build\dist"
$bin = Join-Path $root "build\bin\WtProgram\release_win-x64"
Remove-Item $dist -Recurse -Force -ErrorAction SilentlyContinue
New-Item $dist -ItemType Directory | Out-Null

# 0. Tests
dotnet run --project "$root\Tests\Tests.fsproj" -c Release
if ($LASTEXITCODE) { throw "tests failed" }

# 1. Framework-dependent build: the folder the installer packages
dotnet build "$root\WindowTabs.sln" -c Release -p:Version=$Version -nologo -v q
if ($LASTEXITCODE) { throw "build failed" }
# The self-contained publish below reuses the build output folder, so keep a copy of the framework-dependent output now
$fdd = Join-Path $root ("build" + [IO.Path]::DirectorySeparatorChar + "fdd")
Remove-Item $fdd -Recurse -Force -ErrorAction SilentlyContinue
Copy-Item $bin $fdd -Recurse

# 2. Portable: self-contained publish + portable.txt (settings stay next to the exe) + notices
$portable = Join-Path $dist "WindowTabs-$Version-portable"
dotnet publish "$root\WtProgram\WtProgram.fsproj" -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=false -p:DebugType=None -p:Version=$Version -o $portable -nologo -v q
if ($LASTEXITCODE) { throw "publish failed" }
"" | Set-Content (Join-Path $portable "portable.txt")
Copy-Item "$root\LICENSE" $portable
Compress-Archive "$portable\*" "$portable.zip"
Remove-Item $portable -Recurse -Force

# 3. Installer (Inno Setup 6: winget install JRSoftware.InnoSetup)
$iscc = @("$env:ProgramFiles\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
          "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 not found: winget install JRSoftware.InnoSetup" }
& $iscc "/DAppVersion=$Version" "/DSourceDir=$fdd" "$PSScriptRoot\WindowTabs.iss"
if ($LASTEXITCODE) { throw "Inno Setup failed" }

# 4. Checksums
Remove-Item $fdd -Recurse -Force
Get-ChildItem $dist -File | Get-FileHash -Algorithm SHA256 |
  ForEach-Object { "$($_.Hash.ToLower())  $(Split-Path -Leaf $_.Path)" } | Set-Content (Join-Path $dist "SHA256SUMS.txt")
Get-ChildItem $dist -File | Select-Object Name, @{n="MB";e={[math]::Round($_.Length/1MB,1)}}
