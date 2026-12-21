[CmdletBinding()]
param([string]$Version = '1.1.0')
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Use a version such as 1.0.1' }
$root = $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = Join-Path $root 'dist'
New-Item -ItemType Directory -Path $output -Force | Out-Null
. "$root\Dependencies.ps1"
$info = Join-Path $output 'AssemblyInfo.cs'
$original = Get-Content -LiteralPath (Join-Path $root 'AssemblyInfo.cs') -Raw
$original.Replace('1.0.0.0', "$Version.0") | Set-Content -LiteralPath $info -Encoding UTF8
$appFolder = Join-Path $output 'app'
New-Item -ItemType Directory -Path $appFolder -Force | Out-Null
$exe = Join-Path $appFolder 'MicndVol.exe'
& $compiler /nologo /target:winexe /optimize+ /platform:x64 /unsafe /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "/r:$output\NAudio.dll" "/resource:$output\Cable.zip,Cable.zip" "/win32icon:$root\MicndVol.ico" "/out:$exe" "/win32manifest:$root\MicndVol.manifest" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll "$root\Voice.cs" "$root\VoicePanel.cs" "$root\Cable.cs" "$root\MicndVol.cs" "$root\Audio.cs" "$root\Updates.cs" $info
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed' }
$installer = Join-Path $output 'MicndVol.exe'
& $compiler /nologo /target:winexe /platform:x64 "/win32icon:$root\MicndVol.ico" "/out:$installer" "/resource:$root\ThirdPartyNotices.txt,ThirdPartyNotices.txt" "/resource:$exe,MicndVol.exe" "/resource:$output\NAudio.dll,NAudio.dll" "/resource:$output\webrtc-apm.dll,webrtc-apm.dll" "$root\Setup.cs" $info
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed' }

$hash = (Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  MicndVol.exe" | Set-Content -LiteralPath "$installer.sha256" -Encoding ASCII
Write-Output "Built MicndVol $Version"
