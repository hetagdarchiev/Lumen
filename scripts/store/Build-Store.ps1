#Requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateSet('Preview','Submission')][string]$Mode='Preview',
    [string]$IdentityPath,
    [string]$OutputDirectory,
    [string]$PackageVersion,
    [switch]$Offline
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
if(!$IsWindows){throw 'Use PowerShell 7 on Windows with the Windows 10/11 SDK.'}
$repo=(Resolve-Path "$PSScriptRoot/../..").Path
$project="$repo/Lumen.Desktop/Lumen.Desktop.csproj"
if(!$OutputDirectory){ $OutputDirectory="$repo/store-output/$Mode" }
$out=[IO.Path]::GetFullPath($OutputDirectory,$PWD.Path)
$version=([xml](Get-Content -Raw -LiteralPath $project)).Project.PropertyGroup.Version
if(!$PackageVersion){$PackageVersion="$version.0"}
if($PackageVersion -notmatch '^[1-9]\d{0,4}\.(?:0|[1-9]\d{0,4})\.(?:0|[1-9]\d{0,4})\.0$' -or
   @($PackageVersion.Split('.')|Where-Object {[int]$_ -gt 65535}).Count){throw 'Store version must be A.B.C.0 (1-65535 for A, 0-65535 for B and C).'}
[xml]$template=Get-Content -Raw -LiteralPath "$PSScriptRoot/AppxManifest.xml"
if($Mode -eq 'Submission'){
    if(!$IdentityPath){throw 'Submission requires the reserved identity from Partner Center.'}
    $id=Get-Content -LiteralPath $IdentityPath -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable
    $required=@('Name','Publisher','PublisherDisplayName','DisplayName')
    if(($id -isnot [System.Collections.IDictionary]) -or $id.Count -ne 4){throw 'Use exactly the four public identity fields from identity.example.json.'}
    foreach($key in $required){
        $value=$id[$key]
        if($value -isnot [string] -or !$value.Trim() -or $value -cne $value.Trim() -or
           $value -match '[\x00-\x1f]|LocalValidation|Local Validation|local preview|YOUR[ _-]|REPLACE[ _-]|PLACEHOLDER|[<>]'){
            throw "Check identity field $key. No defaults or placeholders allowed."
        }
    }
    if($id.Name -cnotmatch '^[A-Za-z0-9.-]{3,50}$' -or $id.Publisher -cnotmatch '^CN=.{1,8189}$'){
        throw 'Use the exact Package/Identity/Name and Package/Identity/Publisher values, not the family name or Store ID.'
    }
    $null=[Security.Cryptography.X509Certificates.X500DistinguishedName]::new($id.Publisher)
    $template.Package.Identity.SetAttribute('Name',$id.Name)
    $template.Package.Identity.SetAttribute('Publisher',$id.Publisher)
    $template.Package.Properties.PublisherDisplayName=$id.PublisherDisplayName
    $template.Package.Properties.DisplayName=$id.DisplayName
    $visual=$template.Package.Applications.Application.VisualElements
    $visual.SetAttribute('DisplayName',$id.DisplayName)
    $visual.SetAttribute('Description',$id.DisplayName)
} elseif($IdentityPath){throw 'Use -Mode Submission only after you reserve the name. Preview never uses a real identity.'}
$template.Package.Identity.SetAttribute('Version',$PackageVersion)
$name="Lumen-$PackageVersion-$Mode"
if((Test-Path -LiteralPath $out) -and (Get-ChildItem -LiteralPath $out -Force | Select-Object -First 1)){
    throw 'Output directory must be new or empty. Use -OutputDirectory to keep earlier builds.'
}
$sdkRoot=Join-Path ${env:ProgramFiles(x86)} 'Windows Kits/10/bin'
$make=Get-ChildItem "$sdkRoot/10.0.*/x64/MakeAppx.exe" -File | Sort-Object {[version]$_.Directory.Parent.Name} -Descending | Select-Object -First 1
if(!$make){throw 'Install the Windows SDK with MakeAppx.exe.'}
$makeappx=$make.FullName
$stage=Join-Path $repo ('store-output/work-'+[guid]::NewGuid().ToString('N').Substring(0,10))
$packages=Join-Path $stage 'architectures'
$null=[IO.Directory]::CreateDirectory($packages)
Push-Location $repo
try {
    & "$PSScriptRoot/New-Assets.ps1" -Destination "$stage/assets"
    $restore=@()
    if($Offline){
        if(!$env:NUGET_PACKAGES){throw 'Set NUGET_PACKAGES to a local, populated package cache for offline builds.'}
        $restore=@('--source',$env:NUGET_PACKAGES,'-p:NuGetAudit=false')
    }
    dotnet restore $project -p:LumenWindows=true -p:LumenStore=true @restore
    if($LASTEXITCODE){throw 'Restore failed'}
    foreach($arch in 'x64','arm64'){
        $dest=Join-Path $stage $arch
        dotnet publish $project --no-restore -c Release -r "win-$arch" --self-contained true -o $dest `
          -p:LumenWindows=true -p:LumenStore=true -p:PublishSingleFile=false -p:IncludeSourceRevisionInInformationalVersion=false
        if($LASTEXITCODE){throw "Publish failed for $arch"}
        $null=[IO.Directory]::CreateDirectory("$dest/Assets")
        foreach($icon in 'Square44x44Logo','Square150x150Logo','StoreLogo'){
            Copy-Item -LiteralPath "$stage/assets/$icon.png" -Destination "$dest/Assets"
        }
        $template.Package.Identity.SetAttribute('ProcessorArchitecture',$arch)
        $template.Save("$dest/AppxManifest.xml")
        & $makeappx pack /o /h SHA256 /d $dest /p "$packages/Lumen-$arch.msix" | Select-Object -Last 4
        if($LASTEXITCODE){throw "MakeAppx pack failed for $arch"}
    }
    $bundle="$stage/$name.msixbundle"
    & $makeappx bundle /o /d $packages /p $bundle /bv $PackageVersion | Select-Object -Last 6
    if($LASTEXITCODE){throw 'MakeAppx bundle failed'}
    & "$PSScriptRoot/Test-Store.ps1" -Bundle $bundle -Mode $Mode -Version $PackageVersion `
      -Name $template.Package.Identity.Name -Publisher $template.Package.Identity.Publisher `
      -PublisherDisplayName $template.Package.Properties.PublisherDisplayName -DisplayName $template.Package.Properties.DisplayName
    $null=[IO.Directory]::CreateDirectory($out)
    Copy-Item -LiteralPath $bundle -Destination $out
    Copy-Item -LiteralPath "$stage/assets/StoreTile.png" -Destination $out
    $digest=(Get-FileHash -LiteralPath $bundle).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText("$out/SHA256SUMS.txt","$digest  $name.msixbundle`n")
    Write-Host "Verified unsigned $Mode bundle in $out"
    if($Mode -eq 'Preview'){Write-Warning 'Local validation identity. Never submit or distribute this preview.'}
    else {Write-Host 'Check your reserved identity in Partner Center before uploading the .msixbundle. Microsoft signs approved Store packages.'}
} finally {
    Pop-Location
    # Delete only the newly created build directory. Never clean the caller's output directory.
    $actual=Get-Item -LiteralPath $stage -Force
    if($actual.FullName -eq $stage -and $actual.Parent.FullName -eq (Join-Path $repo 'store-output') -and
       $actual.Name -match '^work-[0-9a-f]{10}$' -and !$actual.LinkType -and !$actual.Parent.LinkType -and
       !(Get-ChildItem -LiteralPath $stage -Force -Recurse | Where-Object LinkType | Select-Object -First 1)){
        Remove-Item -LiteralPath $actual.FullName -Recurse -Force
    }
}
