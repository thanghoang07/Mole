param(
    [Parameter(Mandatory)]
    [ValidateSet(
        'clean','clean-apply','protect',
        'optimize','optimize-apply',
        'analyze','status','history','about',
        'uninstall-list','uninstall-preview','uninstall-apply',
        'purge-list','purge-preview','purge-apply',
        'paths','update','remove'
    )]
    [string]$Task,
    [string]$Target
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
Add-Type -AssemblyName System.Windows.Forms

# JSON-mode commands print each line as it happens, so the GUI log stays live.
$env:MOLE_JSON_STREAM = '1'

function Write-StructuredResult($Output) {
    $result = ($Output | Out-String) | ConvertFrom-Json
    if ($result.schema_version -ne 1) { throw 'Unsupported CLI result version' }
    # Messages were already streamed while the command ran.
    $result.errors | ForEach-Object { Write-Output $_ }
    '===RESULT===' + ($result | ConvertTo-Json -Depth 8 -Compress)
}

function Show-Decision([string]$Message, [string]$Title) {
    [Windows.Forms.MessageBox]::Show($Message, $Title, 'YesNo', 'Question', 'Button2') -eq 'Yes'
}

function Get-AppSelectionId($App) {
    $pkg = [string](Get-MoleProperty $App 'PackageFullName')
    if (![string]::IsNullOrWhiteSpace($pkg)) { return "pkg:$pkg" }
    $reg = [string](Get-MoleProperty $App 'RegistryKey')
    if (![string]::IsNullOrWhiteSpace($reg)) { return "reg:$reg" }
    return ""
}

function Find-AppBySelectionId([string]$Id, [switch]$Fresh) {
    $apps = @(Get-InstalledApplications -ForceRescan:$Fresh -Quiet)
    foreach ($app in $apps) {
        if ((Get-AppSelectionId $app) -eq $Id) { return $app }
    }
    return $null
}

# What the purge paths file holds, read with Get-SearchPaths' own rules, so the GUI can
# warn when it falls back to the default folders. Nothing when the file does not exist.
function Get-PurgePathsReport {
    if (-not (Test-Path -LiteralPath $script:ConfigFile)) { return $null }
    $entries = @(Get-Content -LiteralPath $script:ConfigFile |
                 Where-Object { $_ -and -not $_.StartsWith('#') } |
                 ForEach-Object { $_.Trim() } |
                 Where-Object { $_ })
    [pscustomobject]@{
        config  = [string]$script:ConfigFile
        entries = $entries
        missing = @($entries | Where-Object { -not (Test-Path $_) })
    }
}

function Find-ProjectByPath([string]$ProjectPath) {
    $pathsToScan = @(Get-SearchPaths)
    if (!$pathsToScan.Count) { return $null }
    foreach ($project in (Find-Projects -SearchPaths $pathsToScan)) {
        if ($project.Path -eq $ProjectPath) { return $project }
    }
    return $null
}

switch ($Task) {
    'uninstall-list' {
        . .\bin\uninstall.ps1
        try {
            $items = @(foreach ($app in (Get-InstalledApplications -ForceRescan:($Target -eq 'rescan') -Quiet)) {
                $id = Get-AppSelectionId $app
                if ([string]::IsNullOrWhiteSpace($id)) { continue }
                [pscustomobject]@{
                    id        = $id
                    name      = [string]$app.Name
                    publisher = [string](Get-MoleProperty $app 'Publisher')
                    version   = [string](Get-MoleProperty $app 'Version')
                    source    = [string](Get-MoleProperty $app 'Source')
                    size_kb   = [long](Get-MoleProperty $app 'SizeKB')
                    size_text = [string](Get-AppDisplaySize $app)
                    method    = [string](Get-UninstallMethodDescription -App $app)
                }
            })
            '===JSON===' + (ConvertTo-Json -InputObject $items -Depth 4 -Compress)
        } finally { Stop-Spinner }
        return
    }
    'uninstall-preview' {
        . .\bin\uninstall.ps1
        if ([string]::IsNullOrWhiteSpace($Target)) { throw 'Chưa chọn ứng dụng.' }
        $record = Find-AppBySelectionId $Target
        try {
            if (!$record) { throw 'Không tìm thấy ứng dụng đã chọn (có thể đã thay đổi).' }
            Set-DryRunMode -Enabled $true
            Write-StructuredResult (Invoke-MoleJsonCommand -Command uninstall -DryRun $true -Action {
                Uninstall-SelectedApps -Apps @($record)
            })
        } finally { Stop-Spinner }
        return
    }
    'uninstall-apply' {
        . .\bin\uninstall.ps1
        if ([string]::IsNullOrWhiteSpace($Target)) { throw 'Chưa chọn ứng dụng.' }
        if ($env:MOLE_DRY_RUN -eq '1') { 'Chế độ chỉ xem trước đang bật.'; return }
        $record = Find-AppBySelectionId $Target -Fresh
        try {
            if (!$record) { throw 'Không tìm thấy ứng dụng đã chọn (có thể đã thay đổi).' }
            Set-DryRunMode -Enabled $false
            Reset-CleanupStats
            Write-StructuredResult (Invoke-MoleJsonCommand -Command uninstall -DryRun $false -Action {
                Uninstall-SelectedApps -Apps @($record)
                if ($script:MoleUninstallIncomplete) { throw 'Ứng dụng chưa được gỡ hoàn tất.' }
            })
        } finally { Stop-Spinner }
        return
    }
    'purge-list' {
        . .\bin\purge.ps1
        try {
            $report = Get-PurgePathsReport
            if ($report) { '===PATHS===' + (ConvertTo-Json -InputObject $report -Depth 3 -Compress) }
            $pathsToScan = @(Get-SearchPaths)
            $items = @(if ($pathsToScan.Count) {
                foreach ($project in (Find-Projects -SearchPaths $pathsToScan)) {
                    $sizeKb = 0L
                    $arts = @(foreach ($a in $project.Artifacts) {
                        $sizeKb += [long]($a.SizeKB)
                        [pscustomobject]@{
                            path      = [string]$a.Path
                            size_kb   = [long]$a.SizeKB
                            size_text = [string]$a.SizeHuman
                        }
                    })
                    [pscustomobject]@{
                        path           = [string]$project.Path
                        display_path   = [string]$project.DisplayPath
                        total_size_kb  = $sizeKb
                        total_size     = [string]$project.TotalSizeHuman
                        artifact_count = $arts.Count
                        artifacts      = $arts
                    }
                }
            })
            if ($report -and (Get-Variable PurgeScanIssues -Scope Script -ErrorAction SilentlyContinue)) {
                $report | Add-Member -NotePropertyName scan_issues -NotePropertyValue @($script:PurgeScanIssues) -Force
                '===PATHS===' + (ConvertTo-Json -InputObject $report -Depth 5 -Compress)
            }
            '===JSON===' + (ConvertTo-Json -InputObject $items -Depth 5 -Compress)
        } finally { Stop-Spinner }
        return
    }
    'purge-preview' {
        . .\bin\purge.ps1
        if ([string]::IsNullOrWhiteSpace($Target)) { throw 'Chưa chọn dự án.' }
        $record = Find-ProjectByPath $Target
        try {
            if (!$record) { throw 'Không tìm thấy dự án đã chọn.' }
            Set-DryRunMode -Enabled $true
            Write-StructuredResult (Invoke-MoleJsonCommand -Command purge -DryRun $true -Action {
                Remove-ProjectArtifacts -Projects @($record)
                Show-PurgeSummary
            })
        } finally { Stop-Spinner }
        return
    }
    'purge-apply' {
        . .\bin\purge.ps1
        if ([string]::IsNullOrWhiteSpace($Target)) { throw 'Chưa chọn dự án.' }
        if ($env:MOLE_DRY_RUN -eq '1') { 'Chế độ chỉ xem trước đang bật.'; return }
        $record = Find-ProjectByPath $Target
        try {
            if (!$record) { throw 'Không tìm thấy dự án đã chọn.' }
            Set-DryRunMode -Enabled $false
            Reset-CleanupStats
            $script:ItemsCleaned = 0
            Write-StructuredResult (Invoke-MoleJsonCommand -Command purge -DryRun $false -Action {
                Remove-ProjectArtifacts -Projects @($record)
                Show-PurgeSummary
            })
        } finally { Stop-Spinner }
        return
    }
    'analyze' {
        if ([string]::IsNullOrWhiteSpace($Target) -or !(Test-Path -LiteralPath $Target -PathType Container)) {
            throw 'Thư mục không còn tồn tại.'
        }
        $json = & .\bin\analyze.ps1 -Path $Target -Json
        if ($LASTEXITCODE) { exit $LASTEXITCODE }
        $raw = ($json | Out-String).Trim()
        # Compact to single line so C# can parse cleanly on ===JSON=== prefix
        $parsed = $raw | ConvertFrom-Json
        '===JSON===' + (ConvertTo-Json -InputObject $parsed -Depth 6 -Compress)
        return
    }
    'status' {
        & .\bin\status.ps1 -Watch -Interval '2s' | ForEach-Object {
            if (![string]::IsNullOrWhiteSpace($_)) {
                '===STATUS===' + $_.Trim()
            }
        }
        exit $LASTEXITCODE
    }
    'clean' { Write-StructuredResult (& .\mole.ps1 clean --dry-run --json) }
    'clean-apply' {
        # Step 2 always carries the checked preview groups; without them nothing runs.
        if ([string]::IsNullOrWhiteSpace($Target) -or !(Test-Path -LiteralPath $Target -PathType Leaf)) { throw 'Chưa chọn nhóm cần dọn.' }
        Write-StructuredResult (& .\mole.ps1 clean --json --selection $Target)
    }
    'protect' { & .\mole.ps1 clean --whitelist }
    'paths' { & .\mole.ps1 purge --paths }
    'optimize' { Write-StructuredResult (& .\mole.ps1 optimize --dry-run --json) }
    'optimize-apply' {
        $options = @('--json')
        $principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
        if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) -and
            (Show-Decision 'Chạy thêm kiểm tra tệp hệ thống SFC? Bước này có thể mất vài phút.' 'Tối ưu Windows')) {
            $options += '--IncludeSfc'
        }
        Write-StructuredResult (& .\mole.ps1 optimize @options)
    }
    'history' { & .\mole.ps1 history }
    'about' { & .\mole.ps1 --version; & .\mole.ps1 --help }
    { $_ -in 'update','remove' } {
        $installed = Join-Path $env:LOCALAPPDATA 'Programs\mole-cli\mole.ps1'
        if (!(Test-Path -LiteralPath $installed -PathType Leaf)) { "Không tìm thấy bản cài riêng tại $installed."; return }
        if ((Resolve-Path -LiteralPath $installed).Path -eq (Resolve-Path '.\mole.ps1').Path -or
            (Test-Path -LiteralPath (Join-Path (Split-Path $installed) 'desktop\DonDia.csproj'))) {
            throw 'Thư mục này chứa bản GUI. Hãy dùng Git để quản lý bản fork.'
        }
        function Read-Host([string]$Prompt) { if (Show-Decision $Prompt 'Quản lý CLI') { 'y' } else { 'n' } }
        Push-Location -LiteralPath (Split-Path -Parent $installed)
        try { & $installed $Task } finally { Pop-Location }
    }
}
exit $LASTEXITCODE
