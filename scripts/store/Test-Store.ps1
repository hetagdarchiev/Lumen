#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Bundle,
    [Parameter(Mandatory)][ValidateSet('Preview','Submission')][string]$Mode,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Name,
    [Parameter(Mandatory)][string]$Publisher,
    [Parameter(Mandatory)][string]$PublisherDisplayName,
    [Parameter(Mandatory)][string]$DisplayName
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
function Read-PackageFile($zip,[string]$path){
    $entry=$zip.GetEntry($path)
    if(!$entry -or !$entry.Length -or $entry.Length -gt 220MB){throw "Missing or invalid $path"}
    $inputStream=$entry.Open()
    $copy=[IO.MemoryStream]::new()
    try { $inputStream.CopyTo($copy) } finally { $inputStream.Dispose() }
    $copy.Position=0
    return ,$copy
}
function Read-PackageXml($zip,[string]$path){
    $stream=Read-PackageFile $zip $path
    try {
        $doc=[Xml.XmlDocument]::new()
        $doc.XmlResolver=$null
        $doc.Load($stream)
        return $doc
    } finally { $stream.Dispose() }
}
function Test-IdentityNode($identity){
    if($identity.Name -cne $Name -or $identity.Publisher -cne $Publisher -or $identity.Version -ne $Version){
        throw 'Package identity differs from the requested identity.'
    }
}
if(($Mode -eq 'Preview') -ne ($Name -ceq 'Lumen.LocalValidation')){throw 'Wrong identity for this mode.'}
$outer=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Bundle).Path)
try {
    $meta=Read-PackageXml $outer 'AppxMetadata/AppxBundleManifest.xml'
    Test-IdentityNode $meta.Bundle.Identity
    $apps=@($meta.Bundle.Packages.Package)
    if($apps.Count -ne 2 -or (($apps.Architecture | Sort-Object) -join ',') -ne 'arm64,x64'){throw 'Expected x64 and ARM64'}
    foreach($app in $apps){
        $arch=$app.Architecture
        if($app.Type -ne 'application' -or $app.Version -ne $Version -or $app.FileName -ne "Lumen-$arch.msix"){throw "Unexpected bundle entry $arch"}
        $stream=Read-PackageFile $outer $app.FileName
        $zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Read)
        try {
            $paths=$zip.Entries.FullName
            if(($paths|Sort-Object -Unique).Count -ne $paths.Count -or
                ($paths -match '(?i)\.\./|(^|/)(ledger\.json|vault\.key|language\.txt|finance-consent\.txt|online\.bin|membership\.json|family-lan\.json|lan\.json|store\.identity\.json|\.env)$|\.(pfx|p12|pdb|jks|keystore|key|pem|lumen|p7x|pass)$')){
                throw 'Duplicate or private files present in package'
            }
            $manifest=(Read-PackageXml $zip 'AppxManifest.xml').Package
            Test-IdentityNode $manifest.Identity
            if($manifest.Identity.ProcessorArchitecture -ne $arch -or
               $manifest.Properties.DisplayName -cne $DisplayName -or
               $manifest.Properties.PublisherDisplayName -cne $PublisherDisplayName){throw 'Manifest metadata mismatch'}
            $application=$manifest.Applications.Application
            if($application.Executable -cne 'Lumen.Desktop.exe' -or $application.EntryPoint -cne 'Windows.FullTrustApplication' -or
               $application.VisualElements.DisplayName -cne $DisplayName -or
               $manifest.Dependencies.TargetDeviceFamily.Name -cne 'Windows.Desktop' -or
               $manifest.Capabilities.ChildNodes.Count -ne 1 -or $manifest.Capabilities.FirstChild.GetAttribute('Name') -ne 'runFullTrust'){
                throw 'Invalid desktop entry point or capabilities'
            }
            if(($manifest.Resources.Resource.Language|Sort-Object) -join ',' -cne 'en-US,es-ES,ja-JP,ru-RU,zh-CN'){throw 'Missing language'}
            foreach($file in 'Lumen.Desktop.exe','Lumen.dll','coreclr.dll','AppxBlockMap.xml','LICENSE.txt','THIRD-PARTY-NOTICES.txt'){
                if($paths -cnotcontains $file){throw "Missing $file"}
            }
            $metadata=Read-PackageFile $zip 'Lumen.Desktop.dll'
            try {
                if(![Text.Encoding]::ASCII.GetString($metadata.ToArray()).Contains("LumenDistribution"+[char]14+"MicrosoftStore")){
                    throw 'Missing Store build marker'
                }
            } finally { $metadata.Dispose() }
            $exe=Read-PackageFile $zip 'Lumen.Desktop.exe'
            try {
                $bytes=$exe.ToArray()
                $machine=[BitConverter]::ToUInt16($bytes,[BitConverter]::ToInt32($bytes,60)+4)
                if($machine -ne @{x64=0x8664;arm64=0xaa64}[$arch]){throw 'Wrong PE architecture'}
            } finally { $exe.Dispose() }
            foreach($png in @{Name='StoreLogo';N=50},@{Name='Square44x44Logo';N=44},@{Name='Square150x150Logo';N=150}){
                $image=Read-PackageFile $zip ("Assets/"+$png.Name+".png")
                try {
                    $b=$image.ToArray()
                    if($b[0] -ne 137 -or [BitConverter]::ToUInt32($b,16) -ne ([long]$png.N -shl 24) -or
                        [BitConverter]::ToUInt32($b,20) -ne ([long]$png.N -shl 24)){throw "Invalid logo $($png.Name)"}
                } finally { $image.Dispose() }
            }
            Write-Host "OK $arch $Version, $($paths.Count) files, five languages, Store build, runFullTrust"
        } finally { $zip.Dispose(); $stream.Dispose() }
    }
} finally { $outer.Dispose() }
