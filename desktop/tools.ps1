param([Parameter(Mandatory)][ValidateSet('clean','clean-apply','protect','optimize','optimize-apply','analyze','status','history','about','uninstall','purge','paths','update','remove')][string]$Task, [string]$Folder)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
Add-Type -AssemblyName System.Windows.Forms

function Show-Decision([string]$Message, [string]$Title) {
    [Windows.Forms.MessageBox]::Show($Message, $Title, 'YesNo', 'Question', 'Button2') -eq 'Yes'
}

function Select-Record($Rows, [string]$Title) {
    $form = [Windows.Forms.Form]::new()
    try {
        $form.Text = $Title
        $form.StartPosition = 'CenterScreen'
        $form.Width = 760
        $form.Height = 440
        $list = [Windows.Forms.ListBox]::new()
        $list.Dock = 'Fill'
        $list.HorizontalScrollbar = $true
        foreach ($row in $Rows) { [void]$list.Items.Add($row.Label) }
        $choose = [Windows.Forms.Button]::new()
        $choose.Text = 'Xem trước mục đã chọn'
        $choose.Height = 40
        $choose.Dock = 'Bottom'
        $choose.Enabled = $false
        $choose.DialogResult = 'OK'
        $list.Add_SelectedIndexChanged({ $choose.Enabled = $list.SelectedIndex -ge 0 })
        $form.Controls.Add($list)
        $form.Controls.Add($choose)
        $list.SelectedIndex = -1
        if ($form.ShowDialog() -eq 'OK' -and $list.SelectedIndex -ge 0) { return $Rows[$list.SelectedIndex].Record }
    } finally { $form.Dispose() }
}

function Invoke-Selection {
    $appMode = $Task -eq 'uninstall'
    if ($appMode) {
        . .\bin\uninstall.ps1
        $rows = @(foreach ($app in (Get-InstalledApplications -ForceRescan -Quiet)) {
            [pscustomobject]@{Label = "$($app.Name)  ·  $(Get-AppDisplaySize $app)  ·  $(Get-MoleProperty $app 'Publisher')"; Record = $app}
        })
        $title = 'Chọn ứng dụng để gỡ'
    } else {
        . .\bin\purge.ps1
        $pathsToScan = @(Get-SearchPaths)
        $rows = @(if ($pathsToScan.Count) {
            foreach ($project in (Find-Projects -SearchPaths $pathsToScan)) {
                [pscustomobject]@{Label = "$($project.Path)  ·  $($project.TotalSizeHuman)"; Record = $project}
            }
        })
        $title = 'Chọn dự án để dọn'
    }
    try {
        if (!$rows.Count) { 'Không tìm thấy mục phù hợp.'; return }
        $record = Select-Record $rows $title
        if (!$record) { 'Đã hủy lựa chọn.'; return }
        Set-DryRunMode -Enabled $true
        if ($appMode) {
            Uninstall-SelectedApps -Apps @($record)
            $description = "$($record.Name) — $(Get-UninstallMethodDescription -App $record)"
            $question = 'Gỡ ứng dụng đã chọn và xử lý thư mục còn sót?'
        } else {
            Remove-ProjectArtifacts -Projects @($record)
            Show-PurgeSummary
            $description = ($record.Artifacts | ForEach-Object { "$($_.Path) ($($_.SizeHuman))" }) -join [Environment]::NewLine
            $question = 'Xóa vĩnh viễn các mục đã liệt kê?'
        }
        if ($env:MOLE_DRY_RUN -eq '1') { 'Chế độ chỉ xem trước đang bật.'; return }
        if (!(Show-Decision ($description + [Environment]::NewLine + [Environment]::NewLine + $question) $title)) { 'Đã hủy.'; return }
        Set-DryRunMode -Enabled $false
        Reset-CleanupStats
        if ($appMode) {
            Uninstall-SelectedApps -Apps @($record)
            if ($script:MoleUninstallIncomplete) { throw 'Ứng dụng chưa được gỡ hoàn tất.' }
        } else {
            $script:ItemsCleaned = 0
            Remove-ProjectArtifacts -Projects @($record)
            Show-PurgeSummary
        }
    } finally { Stop-Spinner }
}

function Format-Size([long]$Bytes) {
    if ($Bytes -ge 1GB) { return '{0:N2} GiB' -f ($Bytes / 1GB) }
    if ($Bytes -ge 1MB) { return '{0:N1} MiB' -f ($Bytes / 1MB) }
    return '{0:N0} KiB' -f ($Bytes / 1KB)
}

function Show-Snapshot($Data) {
    '===SNAPSHOT==='
    "$($Data.host)  ·  $($Data.platform)  ·  $((Get-Date).ToLongTimeString())"
    ''
    'CPU  {0:N1}%     RAM  {1:N1}%     Điểm sức khỏe  {2}/100' -f $Data.cpu.usage, $Data.memory.used_percent, $Data.health_score
    "Bộ nhớ đang dùng  $(Format-Size $Data.memory.used) / $(Format-Size $Data.memory.total)"
    foreach ($disk in $Data.disks) { 'Ổ {0}   {1:N1}% đã dùng' -f $disk.mount, $disk.used_percent }
    ''
    foreach ($net in $Data.network) { '{0}   Nhận {1:N2} MB/s   Gửi {2:N2} MB/s' -f $net.name, $net.rx_rate_mbs, $net.tx_rate_mbs }
    ''
    'Tiến trình                    CPU          Bộ nhớ'
    foreach ($proc in ($Data.top_processes | Select-Object -First 8)) { '{0,-25} {1,6:N1}%    {2,12}' -f $proc.name, $proc.cpu, (Format-Size $proc.memory_bytes) }
}

switch ($Task) {
    'uninstall' { Invoke-Selection; return }
    'purge' { Invoke-Selection; return }
    'analyze' {
        if (!(Test-Path -LiteralPath $Folder -PathType Container)) { throw 'Thư mục không còn tồn tại.' }
        $json = & .\bin\analyze.ps1 -Path $Folder -Json
        if ($LASTEXITCODE) { exit $LASTEXITCODE }
        $report = $json | Out-String | ConvertFrom-Json
        "$($report.path)  ·  $(Format-Size $report.total_size)  ·  $($report.scan_status)"
        ''
        foreach ($entry in $report.entries) { '{0,12}    {1}' -f (Format-Size $entry.size), $entry.name }
        if ($report.large_files) {
            ''
            'Tệp lớn'
            foreach ($entry in $report.large_files) { '{0,12}    {1}' -f (Format-Size $entry.size), $entry.path }
        }
        return
    }
    'status' {
        & .\bin\status.ps1 -Watch -Interval '2s' | ForEach-Object { Show-Snapshot ($_ | ConvertFrom-Json) }
        exit $LASTEXITCODE
    }
    'clean' { & .\mole.ps1 clean --dry-run }
    'clean-apply' { & .\mole.ps1 clean }
    'protect' { & .\mole.ps1 clean --whitelist }
    'paths' { & .\mole.ps1 purge --paths }
    'optimize' { & .\mole.ps1 optimize --dry-run }
    'optimize-apply' {
        # The CLI prompts elevated users about the optional System File Checker.
        function Read-Host([string]$Prompt) { if (Show-Decision $Prompt 'Tối ưu Windows') { 'y' } else { 'n' } }
        & .\mole.ps1 optimize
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
