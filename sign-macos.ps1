# Run in PowerShell on .NET 11 after publishing self-contained .NET apphosts.
# Example: ./sign-macos.ps1 -Published ./published
# Both osx-arm64/Lumen.Desktop and osx-x64/Lumen.Desktop must be present.
# Ad-hoc Mach-O signatures only. Developer ID signing and notarization are separate.
param(
    [string]$Published = (Join-Path $PSScriptRoot 'published'),
    [string]$HostModelPath
)
$ErrorActionPreference = 'Stop'
if ([Environment]::Version.Major -lt 11) { throw 'Use PowerShell running on .NET 11 or later.' }
if (!$HostModelPath) {
    $sdk = Join-Path (Split-Path (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source) 'sdk'
    $dll = Get-ChildItem (Join-Path $sdk '11.*/Microsoft.NET.HostModel.dll') |
        Sort-Object FullName -Descending | Select-Object -First 1
    if (!$dll) { throw 'Specify -HostModelPath for the .NET 11 SDK Microsoft.NET.HostModel.dll.' }
    $HostModelPath = $dll.FullName
}
Add-Type -Path $HostModelPath
$assembly = [Microsoft.NET.HostModel.AppHost.HostWriter].Assembly
$mach = $assembly.GetType('Microsoft.NET.HostModel.MachO.MachObjectFile', $true)
$reader = $assembly.GetType('Microsoft.NET.HostModel.MachO.StreamBasedMachOFile', $true)
$read = $mach.GetMethod('Create', [type[]]@([IO.Stream]))
$sign = $mach.GetMethod('AdHocSignFile')
$prepared = @{}
foreach ($rid in 'osx-arm64','osx-x64') {
    $path = (Resolve-Path -LiteralPath (Join-Path $Published "$rid/Lumen.Desktop")).Path
    $data = [IO.File]::ReadAllBytes($path)
    if (![Text.Encoding]::ASCII.GetString($data).Contains('Lumen.Desktop.dll')) {
        throw "Unexpected apphost in $path"
    }
    $stream = [IO.MemoryStream]::new()
    try {
        $stream.Write($data)
        $stream.Position = 0
        $obj = $read.Invoke($null, @($stream))
        if ($obj.HasSignature) { Write-Host "$rid already signed"; continue }
        # The SDK requires room to append the signature, then reports its exact length.
        $stream.SetLength($stream.Length + 65536)
        $access = [Activator]::CreateInstance($reader, @($stream))
        $length = $sign.Invoke($obj, @($access, 'Lumen.Desktop'))
        $stream.SetLength($length)
        $stream.Position = 0
        if (!$read.Invoke($null, @($stream)).HasSignature) { throw "Signature missing on $rid" }
        $prepared[$path] = $stream.ToArray()
    } finally { $stream.Dispose() }
}
foreach ($path in $prepared.Keys) {
    [IO.File]::WriteAllBytes($path, $prepared[$path])
    Write-Host "Ad-hoc signature added to $path"
}
