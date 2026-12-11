# Mole - Clean Command
# Deep cleanup for Windows with dry-run support and whitelist

#Requires -Version 5.1
[CmdletBinding()]
param(
    [Alias('dry-run')]
    [switch]$DryRun,
    [switch]$Json,
    [string]$Selection,
    
    [Alias('s')]
    [switch]$System,
    
    [Alias('game-media')]
    [switch]$GameMedia,

    [Alias('gpu-shaders')]
    [switch]$GpuShaders,
    
    [Alias('d')]
    [switch]$DebugMode,
    
    [Alias('w')]
    [switch]$Whitelist,
    
    [Alias('h')]
    [switch]$ShowHelp
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

# Script location
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$libDir = Join-Path (Split-Path -Parent $scriptDir) "lib"

# Import core modules
. "$libDir\core\base.ps1"
. "$libDir\core\log.ps1"
. "$libDir\core\ui.ps1"
. "$libDir\core\file_ops.ps1"

# Import cleanup modules
. "$libDir\clean\user.ps1"
. "$libDir\clean\caches.ps1"
. "$libDir\clean\dev.ps1"
. "$libDir\clean\apps.ps1"
. "$libDir\clean\system.ps1"

# Clean refuses key, browser profile and transcript stores (lib/core/base.ps1).
$script:MoleCleanPathGuard = $true

# ============================================================================
# Configuration
# ============================================================================

$script:ExportListFile = "$env:USERPROFILE\.config\mole\clean-list.txt"
$script:ExportListWritten = $false

# ============================================================================
# Help
# ============================================================================

function Show-CleanHelp {
    $esc = [char]27
    Write-Host ""
    Write-Host "$esc[1;35mmo clean$esc[0m - Deep cleanup for Windows"
    Write-Host ""
    Write-Host "$esc[33mUsage:$esc[0m mo clean [options]"
    Write-Host ""
    Write-Host "$esc[33mOptions:$esc[0m"
    Write-Host "  --dry-run      Preview changes without deleting (recommended first run)"
    Write-Host "  --json         Return a versioned JSON result"
    Write-Host "  --selection F  Remove only the preview groups listed in JSON file F"
    Write-Host "  --system       Include system-level cleanup (requires admin)"
    Write-Host "  --game-media   Clean old game replays, screenshots, recordings (>90d)"
    Write-Host "  --gpu-shaders  Clean GPU shader caches (games recompile them on next launch)"
    Write-Host "  --whitelist    Manage protected paths"
    Write-Host "  --debug        Enable debug logging"
    Write-Host "  --help         Show this help message"
    Write-Host ""
    Write-Host "$esc[33mExamples:$esc[0m"
    Write-Host "  mo clean --dry-run     # Preview what would be cleaned"
    Write-Host "  mo clean               # Run standard cleanup"
    Write-Host "  mo clean --game-media  # Include old game media cleanup"
    Write-Host "  mo clean --system      # Include system cleanup (as admin)"
    Write-Host ""
}

# ============================================================================
# Whitelist Management
# ============================================================================

function Edit-Whitelist {
    $whitelistPath = $script:Config.WhitelistFile
    $whitelistDir = Split-Path -Parent $whitelistPath

    # Ensure directory exists
    if (-not (Test-Path $whitelistDir)) {
        New-Item -ItemType Directory -Path $whitelistDir -Force | Out-Null
    }

    # Create default whitelist if doesn't exist
    if (-not (Test-Path $whitelistPath)) {
        $defaultContent = @"
# Mole Whitelist - Paths listed here will never be cleaned
# Use full paths or patterns with wildcards (*)
#
# Examples:
# C:\Users\YourName\Documents\ImportantProject
# C:\Users\*\AppData\Local\MyApp
# $env:LOCALAPPDATA\CriticalApp
#
# Add your protected paths below:

"@
        Set-Content -Path $whitelistPath -Value $defaultContent
    }

    # Open in default editor
    Write-Info "Opening whitelist file: $whitelistPath"
    Start-Process notepad.exe -ArgumentList $whitelistPath -Wait

    Write-Success "Whitelist saved"
}

# ============================================================================
# Cleanup Summary
# ============================================================================

# A selection file is a JSON array of group ids from a preview's summary.groups.
# Anything else fails closed: nothing runs rather than everything.
function Read-CleanSelection {
    param([string]$Path)
    try { $parsed = ConvertFrom-Json -InputObject (Get-Content -LiteralPath $Path -Raw -Encoding UTF8 -ErrorAction Stop) -ErrorAction Stop }
    catch { throw "Cannot read the selection file: $Path" }
    if ($null -ne $parsed -and $parsed -isnot [array]) { throw 'The selection file must be a JSON array of group ids.' }
    $set = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach ($id in @($parsed)) {
        if ($id -isnot [string]) { throw 'The selection file must be a JSON array of group ids.' }
        [void]$set.Add($id)
    }
    $script:MoleCleanSelection = $set
}

function Show-CleanupSummary {
    param(
        [hashtable]$Stats,
        [bool]$IsDryRun
    )

    $green = Get-MoleColor -Name Green
    $nc = Get-MoleColor -Name NC
    $heading = if ($IsDryRun) { 'Dry run complete - no changes made' } else { 'Cleanup complete' }
    $details = @()
    if ($Stats.ContainsKey('FailedStage')) {
        $heading = if ($IsDryRun) { 'Dry run incomplete - no changes made' } else { 'Cleanup incomplete' }
        $details += "Failed stage: $($Stats.FailedStage). Later stages were not run."
    }
    $script:MoleCommandSummary = @{
        size_bytes = [long]$Stats.TotalSizeKB * 1024
        items = $Stats.FilesCleaned
        failed_stage = $(if ($Stats.ContainsKey('FailedStage')) { $Stats.FailedStage } else { $null })
        retained = $(if ($Stats.ContainsKey('Retained')) { $Stats.Retained } else { @{} })
        groups = @(if (Test-Path variable:script:MoleCleanGroups) { $script:MoleCleanGroups.Values })
        selection_applied = (Test-Path variable:script:MoleCleanSelection) -and $null -ne $script:MoleCleanSelection
    }
    if ($Stats.TotalSizeKB -gt 0) {
        $size = Format-ByteSize -Bytes ($Stats.TotalSizeKB * 1024)
        if ($IsDryRun) {
            $details += "Potential space: ${green}${size}${nc} | Items: $($Stats.FilesCleaned)"
        }
        else {
            $details += "Removed: ${green}${size}${nc} | Items: $($Stats.FilesCleaned)"
        }
    }
    elseif ($Stats.ContainsKey('OwnerCleanups') -and $Stats.OwnerCleanups -gt 0) {
        $details += $(if ($IsDryRun) { 'Tool caches are listed for review.' } else { 'Tool cache cleanup completed.' })
    }
    elseif ($Stats.ContainsKey('FailedStage')) {
        $details += 'Cleanup stopped before all checks completed.'
    }
    elseif ($Stats.ContainsKey('Retained') -and $Stats.Retained.Count -gt 0) {
        $details += 'Candidates were retained; no additional space freed.'
    }
    else {
        $details += $(if ($IsDryRun) { 'No significant reclaimable space detected.' } else { 'System was already clean; no additional space freed.' })
    }
    if ($Stats.ContainsKey('Retained')) {
        foreach ($reason in $Stats.Retained.Keys | Sort-Object) {
            $details += "Retained candidates ($reason): $($Stats.Retained[$reason])"
        }
    }
    $details += "Free space: $(Get-FreeSpace)"
    if ($IsDryRun -and $script:ExportListWritten -and ($Stats.TotalSizeKB -gt 0 -or ($Stats.ContainsKey('OwnerCleanups') -and $Stats.OwnerCleanups -gt 0))) {
        $details += "Detailed file list: $($script:ExportListFile)"
    }
    Show-SummaryBlock -Heading $heading -Details $details
}

# ============================================================================
# Main Cleanup Flow
# ============================================================================

# Prints the refusal behind a failed folder write, or nothing for any other
# failure. A full disk is what people run this for, so only an explicit refusal
# counts.
function Get-CleanWriteRefusal {
    param([System.Exception]$Exception)
    while ($Exception) {
        if ($Exception -is [System.UnauthorizedAccessException]) { return 'Access is denied' }
        # ERROR_WRITE_PROTECT
        if ($Exception.HResult -eq -2147024877) { return 'The media is write protected' }
        $Exception = $Exception.InnerException
    }
    return ''
}

# Creates and removes one empty folder. Prints the reason only when the system
# refused the write.
function Test-CleanWriteRefused {
    param([string]$Folder)
    try {
        $probe = [System.IO.Path]::Combine($Folder, '.mole-write-check.' + [guid]::NewGuid().ToString('N'))
        [System.IO.Directory]::CreateDirectory($probe) | Out-Null
        [System.IO.Directory]::Delete($probe)
        return ''
    }
    catch {
        return Get-CleanWriteRefusal -Exception $_.Exception
    }
}

# A shell that may not write here, such as an agent's sandbox, has every delete
# denied, and a denied delete only reaches the debug log: the run used to end on
# "System was already clean" and exit 0 with nothing removed. A run stops only
# when every folder it checks refuses, so one odd folder never costs the rest.
# %TEMP% is not asked: a sandbox commonly leaves it open and denies the rest.
function Test-CleanCanWrite {
    param([string[]]$Folders)
    $refusedFolder = ''
    $refusedReason = ''
    foreach ($folder in $Folders) {
        if (-not $folder -or -not [System.IO.Directory]::Exists($folder)) { continue }
        $reason = Test-CleanWriteRefused -Folder $folder
        if (-not $reason) { return $true }
        if (-not $refusedFolder) {
            $refusedFolder = $folder
            $refusedReason = $reason
        }
    }
    if (-not $refusedFolder) { return $true }
    [Console]::Error.WriteLine("mo clean cannot remove files from this shell: writing to $refusedFolder was refused ($refusedReason).")
    $advice = if ($refusedReason -eq 'Access is denied') { ' If this shell runs in a sandbox, run mo clean in your own terminal.' } else { '' }
    [Console]::Error.WriteLine("Nothing was removed.$advice")
    return $false
}

function Start-Cleanup {
    param(
        [bool]$IsDryRun,
        [bool]$IncludeSystem,
        [bool]$IncludeGameMedia,
        [bool]$IncludeGpuShaders
    )

    $esc = [char]27

    # Clear screen
    Clear-MoleScreen
    Write-Host ""
    Write-Host "$esc[1;35mClean Your Windows$esc[0m"
    Write-Host ""

    # Show mode
    if ($IsDryRun) {
        Write-Host "$esc[33mDry Run Mode$esc[0m - Preview only, no deletions"
        Write-Host ""

        # Prepare export file
        $header = @"
# Mole Cleanup Preview - $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
#
# How to protect files:
# 1. Copy any path below to $($script:Config.WhitelistFile)
# 2. Run: mo clean --whitelist
#

"@
        # The list is a convenience: a preview still runs where it cannot be saved.
        try {
            $exportDir = Split-Path -Parent $script:ExportListFile
            if (-not (Test-Path $exportDir)) {
                New-Item -ItemType Directory -Path $exportDir -Force | Out-Null
            }
            Set-Content -Path $script:ExportListFile -Value $header
            $script:ExportListWritten = $true
        }
        catch {
            Write-Debug "Preview list not written: $($_.Exception.Message)"
        }
    }
    else {
        Write-Host "$esc[90m$($script:Icons.Solid) Use --dry-run to preview, --whitelist to manage protected paths$esc[0m"
        Write-Host ""
    }

    # System cleanup confirmation
    if ($IncludeSystem -and -not $IsDryRun) {
        if (-not (Test-IsAdmin)) {
            Write-MoleWarning "System cleanup requires administrator privileges"
            Write-Host "  Run PowerShell as Administrator for full cleanup"
            Write-Host ""
            $IncludeSystem = $false
        }
        else {
            Write-Host "$esc[32m$($script:Icons.Success)$esc[0m Running with Administrator privileges"
            Write-Host ""
        }
    }

    # Show system info
    $winVer = Get-WindowsVersion
    Write-Host "$esc[34m$($script:Icons.Admin)$esc[0m $($winVer.Name) | Free space: $(Get-FreeSpace)"

    # Reset stats
    Reset-CleanupStats
    Set-DryRunMode -Enabled $IsDryRun

    # Run cleanup modules
    $failedStage = $null
    $stage = 'User files'
    try {
        # User essentials (temp, logs, etc.)
        Invoke-UserCleanup -TempDaysOld 7 -LogDaysOld 7

        # Browser caches
        $stage = 'Browser caches'
        Clear-BrowserCaches

        # GPU shader caches (NVIDIA, AMD, Intel, DirectX) only on request: every game
        # compiles its shaders again on its next launch, which can take minutes
        if ($IncludeGpuShaders) {
            $stage = 'GPU caches'
            Clear-GPUShaderCaches
        }

        # Application caches
        $stage = 'Application caches'
        Clear-AppCaches

        # Developer tools
        $stage = 'Developer tools'
        Invoke-DevToolsCleanup

        # Applications cleanup (with optional game media)
        $stage = 'Applications'
        if ($IncludeGameMedia) {
            Invoke-AppCleanup -IncludeGameMedia -GameMediaDaysOld 90
        }
        else {
            Invoke-AppCleanup
        }

        # System cleanup (if requested and admin)
        if ($IncludeSystem -and (Test-IsAdmin)) {
            $stage = 'System'
            Invoke-SystemCleanup
        }
    }
    catch {
        $failedStage = $stage
        Write-MoleError "Cleanup error: $_"
    }
    finally {
        $script:CurrentSection.Active = $false
        Stop-Spinner
    }

    # Get final stats
    $stats = Get-CleanupStats
    if ($failedStage) { $stats.FailedStage = $failedStage }

    # Show summary
    Show-CleanupSummary -Stats $stats -IsDryRun $IsDryRun
}

# ============================================================================
# Main Entry Point
# ============================================================================

function Main {
    # Enable debug if requested
    if ($DebugMode) {
        Enable-DebugMode
        $DebugPreference = "Continue"
    }

    # Show help
    if ($ShowHelp) {
        Show-CleanHelp
        return
    }

    # Manage whitelist
    if ($Whitelist) {
        Edit-Whitelist
        return
    }

    # Set dry-run mode
    $effectiveDryRun = $DryRun -or ($env:MOLE_DRY_RUN -eq '1')
    if ($effectiveDryRun) {
        $env:MOLE_DRY_RUN = "1"
    }
    else {
        $env:MOLE_DRY_RUN = "0"
    }

    if ($Selection) {
        try { Read-CleanSelection -Path $Selection }
        catch {
            if ($Json) { throw }
            Write-MoleError $_.Exception.Message
            exit 1
        }
    }

    # Run cleanup
    if (-not $effectiveDryRun -and -not (Test-CleanCanWrite -Folders @($env:LOCALAPPDATA, $env:APPDATA))) {
        if ($Json) { throw 'Cleanup write preflight failed' }
        exit 1
    }

    Start-Cleanup -IsDryRun $effectiveDryRun -IncludeSystem $System -IncludeGameMedia $GameMedia -IncludeGpuShaders $GpuShaders
}

# Run main
if ($Json -and -not $ShowHelp) {
    if ($Whitelist) { throw '--json cannot open the whitelist editor' }
    Invoke-MoleJsonCommand -Command clean -DryRun ($DryRun -or $env:MOLE_DRY_RUN -eq '1') -Action { Main }
}
else { Main }
# A tool's own exit status stays its own; the router returns this one.
exit 0
