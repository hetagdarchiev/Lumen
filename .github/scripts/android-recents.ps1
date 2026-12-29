# Run on a disposable Android 15 emulator with Lumen already in the foreground.
# The check never reads the journal, types a PIN or saves a screenshot.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^emulator-[0-9]+$')][string]$Serial,
    [string]$Adb = 'adb'
)

$ErrorActionPreference = 'Stop'
$package = 'app.lumen.personal'

function Invoke-EmulatorShell([string[]]$Arguments) {
    $out = & $Adb -s $Serial shell @Arguments
    if ($LASTEXITCODE -ne 0) { throw "ADB command failed on the test emulator" }
    ($out -join [char]10).Trim()
}

if ((Invoke-EmulatorShell @('getprop','ro.kernel.qemu')) -ne '1' -or
    (Invoke-EmulatorShell @('getprop','ro.build.version.sdk')) -ne '35') {
    throw 'This view hierarchy check requires an Android 15 emulator.'
}
$resolution = Invoke-EmulatorShell @('cmd','package','resolve-activity','--brief',$package)
$component = ($resolution -split '\n')[-1].Trim()
if ($component -notmatch '^app\.lumen\.personal/[a-zA-Z0-9_.]+\.MainActivity$') {
    throw 'Install Lumen on the emulator before starting this check.'
}

function Wait-LumenPreview([bool]$Hidden) {
    # While the live Recents tile is visible the activity is still resumed.
    # A cached tile or stopped activity would not exercise the same code.
    $deadline = [DateTime]::UtcNow.AddSeconds(12)
    do {
        $tree = Invoke-EmulatorShell @('dumpsys','activity',$package)
        $windows = Invoke-EmulatorShell @('dumpsys','window','windows')
        $block = @($windows -split '(?m)^\s*Window #\d+ ' |
            Where-Object { $_.StartsWith('Window{') -and ($_.Split([char]10)[0]).Contains($component) })
        $overlay = [regex]::Match($tree,
            'AvaloniaView\{\w+ V\S* \S+ (?<bounds>0,0-\d+,\d+)[^}\n]*\}\s+(?:\w+\.TopLevelImpl_ViewImpl\{[^\n]*\}\s+)?android\.widget\.FrameLayout\{\w+ (?<visibility>V|G)\S* \S+ (?<panel>0,0-\d+,\d+)[^}\n]*\}\s+android\.widget\.ImageView\{')
        $focused = $tree.Contains('mHasWindowFocus=true')
        $resumed = $tree.Contains('mResumed=true mStopped=false')
        $secure = $block.Count -eq 1 -and $block[0] -match '(?m)^\s*fl=.*\bSECURE\b'
        $visible = $overlay.Groups['visibility'].Value -eq 'V'
        # A GONE cover might have no measured area until its first appearance.
        $coversApp = $overlay.Groups['panel'].Value -eq $overlay.Groups['bounds'].Value
        if ($overlay.Success -and $resumed -and $block.Count -eq 1 -and
            $focused -ne $Hidden -and $visible -eq $Hidden -and $secure -eq $Hidden -and
            (!$Hidden -or $coversApp)) {
            if ($Hidden) { Write-Output 'OK live Recents has a full-size cover and a secure window' }
            else { Write-Output 'OK Lumen has focus and its cover is gone' }
            return
        }
        Start-Sleep -Milliseconds 300
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Preview state mismatch. Expected hidden=$Hidden, resumed=$resumed, focus=$focused, panel=$visible, full=$coversApp, secure=$secure"
}

Wait-LumenPreview $false
try {
    $null = Invoke-EmulatorShell @('input','keyevent','KEYCODE_APP_SWITCH')
    Wait-LumenPreview $true
}
finally {
    $null = Invoke-EmulatorShell @('am','start','--activity-single-top','-n',$component)
}
Wait-LumenPreview $false
