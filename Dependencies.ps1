function Get-PackageFile($Name,$Url,$Digest,$Entry,$Target) {
    $package=Join-Path $output "$Name.zip"
    if (!(Test-Path $package)) { Invoke-WebRequest $Url -OutFile $package }
    if ((Get-FileHash $package).Hash -ne $Digest) { throw "Checksum mismatch: $Name" }
    if ($Entry) {
        $archive=[IO.Compression.ZipFile]::OpenRead($package)
        try { [IO.Compression.ZipFileExtensions]::ExtractToFile($archive.GetEntry($Entry),(Join-Path $output $Target),$true) }
        finally { $archive.Dispose() }
    }
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
Get-PackageFile naudio https://api.nuget.org/v3-flatcontainer/naudio/1.10.0/naudio.1.10.0.nupkg E4A80EED41DAD794695F9C114432DE4667D20BDFA80825AA94D159708CF29217 lib/net35/NAudio.dll NAudio.dll
Get-PackageFile soundflow.extensions.webrtc.apm https://api.nuget.org/v3-flatcontainer/soundflow.extensions.webrtc.apm/1.4.2/soundflow.extensions.webrtc.apm.1.4.2.nupkg 05BD1FADE1FB810947FF8EEEC97AB1514E8011EAAEEFC64321C4050DFA6DD836 runtimes/win-x64/native/webrtc-apm.dll webrtc-apm.dll
Get-PackageFile Cable https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip BC44E8974191A5A2427D6C979E2DAB08DBB09925F3F435DFA2F0BA3E45B6EB90
