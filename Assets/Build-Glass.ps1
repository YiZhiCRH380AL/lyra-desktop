$ErrorActionPreference = 'Stop'
$compiler = Get-ChildItem -LiteralPath "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Filter fxc.exe -Recurse |
    Where-Object { $_.Directory.Name -eq 'x64' } |
    Sort-Object FullName -Descending | Select-Object -First 1
if (-not $compiler) { throw 'Install the Windows SDK with the x64 HLSL compiler.' }
& $compiler.FullName /nologo /O3 /T ps_3_0 /E main /Fo "$PSScriptRoot\Liquid.ps" "$PSScriptRoot\Liquid.hlsl"
if ($LASTEXITCODE -ne 0) { throw 'Shader compilation failed.' }
