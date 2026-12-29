#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Directory,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][ValidateSet('Unsigned','Signed')][string]$Stage,
    [string]$SignerSha256
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Authenticode checks require Windows.' }
if ($Stage -eq 'Signed' -and $SignerSha256 -notmatch '^[a-fA-F0-9]{64}$') {
    throw 'Set the expected SHA-256 fingerprint of the Foundation signing certificate.'
}
$files = @(Get-ChildItem -LiteralPath $Directory -Force)
if ($files.Count -ne 2) { throw 'Expected exactly two portable executables.' }
$hashes = foreach ($arch in 'x64','arm64') {
    $expected = "Lumen-$Version-Windows-$arch.exe"
    $file = $files | Where-Object Name -CEQ $expected
    if (!$file -or $file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected a regular file named $expected."
    }
    $versionInfo = $file.VersionInfo
    if ($versionInfo.ProductName -cne 'Люмен' -or $versionInfo.ProductVersion -cne $Version -or
        $versionInfo.FileVersion -cne "$Version.0" -or $versionInfo.OriginalFilename -cne 'Lumen.Desktop.dll') {
        throw "Unexpected Windows version resource in $expected."
    }
    $machine = if ($arch -eq 'x64') { 'Amd64' } else { 'Arm64' }
    $stream = $file.OpenRead()
    try {
        $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
        try {
            if ($pe.PEHeaders.CoffHeader.Machine.ToString() -ne $machine) { throw "Wrong architecture in $expected." }
        } finally { $pe.Dispose() }
    } finally { $stream.Dispose() }

    $signature = Get-AuthenticodeSignature -LiteralPath $file.FullName
    if ($Stage -eq 'Unsigned') {
        if ($signature.Status -ne 'NotSigned') { throw "Unexpected signature status on build output $expected." }
    } else {
        if ($signature.Status -ne 'Valid' -or $signature.SignatureType -ne 'Authenticode' -or
            !$signature.SignerCertificate -or !$signature.TimeStamperCertificate) {
            throw "A trusted, timestamped Authenticode signature is required on $expected."
        }
        $actual = $signature.SignerCertificate.GetCertHashString([Security.Cryptography.HashAlgorithmName]::SHA256)
        if ($actual -ne $SignerSha256) { throw "Unexpected signing certificate on $expected." }
        Write-Host "Verified $expected signer $($signature.SignerCertificate.Subject)"
    }
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $expected"
}
$hashes
