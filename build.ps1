[CmdletBinding()]
param([string]$Version = '1.0.0')
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Use a version such as 1.0.1' }
$root = $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = Join-Path $root 'dist'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$info = Join-Path $output 'AssemblyInfo.cs'
$original = Get-Content -LiteralPath (Join-Path $root 'AssemblyInfo.cs') -Raw
$original.Replace('1.0.0.0', "$Version.0") | Set-Content -LiteralPath $info -Encoding UTF8
$exe = Join-Path $output 'MicndVol.exe'
& $compiler /nologo /target:winexe /optimize+ /platform:anycpu "/win32icon:$root\MicndVol.ico" "/out:$exe" "/win32manifest:$root\MicndVol.manifest" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll "$root\MicndVol.cs" "$root\Audio.cs" "$root\Updates.cs" $info
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed' }
$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  MicndVol.exe" | Set-Content -LiteralPath "$exe.sha256" -Encoding ASCII
Write-Output "Built MicndVol $Version"
