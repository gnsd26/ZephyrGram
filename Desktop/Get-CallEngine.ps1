[CmdletBinding()]
param([string]$Archive)
$ErrorActionPreference = 'Stop'
$target = Join-Path $PSScriptRoot 'native'
New-Item -ItemType Directory -Force -Path $target | Out-Null
if (!$Archive) {
    $Archive = Join-Path $target 'ntgcalls.windows-x86_64-shared_libs.zip'
    Invoke-WebRequest -UseBasicParsing -Uri 'https://github.com/pytgcalls/ntgcalls/releases/download/v3.0.2/ntgcalls.windows-x86_64-shared_libs.zip' -OutFile $Archive
}
if ((Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash -ne '7ef18426d27af3f865fbe79e51ea808f9f5ef2c349c0f372796d0561f26f7a75') {
    throw 'NTgCalls archive digest mismatch'
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
try {
    $entries = @($zip.Entries | Where-Object Name -eq 'ntgcalls.dll')
    if ($entries.Count -ne 1) { throw 'Expected a single NTgCalls DLL' }
    $dll = Join-Path $target 'ntgcalls.dll'
    [IO.Compression.ZipFileExtensions]::ExtractToFile($entries[0], $dll, $true)
    if ((Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash -ne 'd1e12da967fe1b8575abc2402f605954e66cf937e57e516ac78156dbef63a1e0') {
        throw 'NTgCalls DLL digest mismatch'
    }
} finally {
    $zip.Dispose()
}
