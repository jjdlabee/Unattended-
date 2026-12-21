# Starts the PC Guard window without an .exe: PowerShell compiles PCGuard.cs in memory.
# Used on PCs where Smart App Control blocks unsigned programs.
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
Add-Type -TypeDefinition (Get-Content (Join-Path $here 'PCGuard.cs') -Raw -Encoding UTF8) -IgnoreWarnings `
    -ReferencedAssemblies System.Windows.Forms, System.Drawing, System.Core
[PCGuard.Program]::Run($true)
