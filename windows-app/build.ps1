# Builds PCGuard-Setup.exe with the C# compiler built into Windows (.NET Framework 4.x).
# Output: windows-app\dist\PCGuard-Setup.exe
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $here
$csc  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }

$dist = Join-Path $here 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$out = Join-Path $dist 'PCGuard-Setup.exe'

$cscArgs = @(
    '/nologo', '/target:winexe', '/optimize+', "/out:$out",
    '/reference:System.dll', '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll', '/reference:System.Core.dll',
    "/resource:$(Join-Path $root 'roblox-guard.ps1'),roblox-guard.ps1",
    "/resource:$(Join-Path $root 'install-guard.ps1'),install-guard.ps1",
    "/resource:$(Join-Path $root 'enable-autolock.ps1'),enable-autolock.ps1",
    "/resource:$(Join-Path $root 'reset-guard.ps1'),reset-guard.ps1",
    (Join-Path $here 'PCGuard.cs')
)
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }
"Built $out"
