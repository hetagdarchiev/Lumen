#Requires -Version 7.2
$ErrorActionPreference='Stop'
$build=Join-Path $PSScriptRoot 'Build-Store.ps1'
$template="$PSScriptRoot/identity.example.json"
$tests=@(
    @{ Params=@{Mode='Submission'}; Expect='Submission requires' },
    @{ Params=@{Mode='Submission';IdentityPath=$template}; Expect='Check identity field' },
    @{ Params=@{Mode='Preview';IdentityPath=$template}; Expect='Preview never uses' },
    @{ Params=@{PackageVersion='2.1.0.2'}; Expect='Store version must be' },
    @{ Params=@{PackageVersion='65536.0.0.0'}; Expect='Store version must be' },
    @{ Params=@{OutputDirectory=$PSScriptRoot}; Expect='Output directory must be' }
)
foreach($case in $tests){
    $opts=$case.Params
    try { & $build @opts; throw 'Unexpected successful build' }
    catch {
        if(!$_.Exception.Message.Contains($case.Expect)){throw}
        Write-Host "OK rejected invalid input ($($case.Expect))"
    }
}
