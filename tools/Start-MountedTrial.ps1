#requires -Version 5.1
using namespace System.Windows.Forms
using namespace System.Drawing
using namespace System.IO

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
[Application]::EnableVisualStyles()
$launcher = [Path]::Combine($PSScriptRoot, 'run_mounted_trial.py')
$runtimeRoot = [Path]::GetDirectoryName($PSScriptRoot)
$script:approvedPython = $null

function Get-LocalPath([string]$value) {
    $value = $value.Trim()
    if ($value -notmatch '^[A-Za-z]:[\\/]' -or $value.Substring(2) -match '[:"*?<>|\x00-\x1f]') {
        throw '请填写本机绝对目录，例如 D:\试玩 存档，不要加引号。'
    }
    $path = [Path]::GetFullPath($value)
    $root = [Path]::GetPathRoot($path)
    if ([DriveInfo]::new($root).DriveType -notin 'Fixed', 'Removable') {
        throw '请使用本机磁盘，不支持网络盘。'
    }
    if ($path -eq $root) { return $root }
    return $path.TrimEnd('\')
}

function Get-TrialPython($install, $media, $player) {
    $embedded = [Path]::Combine($runtimeRoot, 'python', 'python.exe')
    if ([File]::Exists($embedded)) { return $embedded }
    if ([Path]::GetFileName($runtimeRoot) -eq 'runtime') { throw '安装缺少配套的 python\python.exe，请重新解压试玩包。' }

    # 源码模式只查本机 PATH，不接受面板提供的程序路径，也不试运行候选解释器。
    foreach ($entry in ($env:Path -split ';')) {
        try { $dir = Get-LocalPath $entry.Trim('"') } catch { continue }
        $exe = [Path]::Combine($dir, 'python.exe')
        if ($dir -match '\\WindowsApps(\\|$)') { continue }
        if (@($install, $media, $player).Where({ $_ -and $exe.StartsWith($_.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) })) { continue }
        if (-not [File]::Exists($exe)) { continue }
        $version = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
        if ($version.FileMajorPart -ne 3 -or $version.FileMinorPart -lt 11) { continue }
        if ($script:approvedPython -ne $exe) {
            $prompt = "源码模式将使用以下本机 Python。仅在信任此程序时继续。`r`n`r`n$exe"
            if ([MessageBox]::Show($form, $prompt, '确认解释器', 'YesNo', 'Question', 'Button2') -ne 'Yes') { throw '未授权使用此解释器。' }
            $script:approvedPython = $exe
        }
        return $exe
    }
    throw '未找到可信的本机 Python 3.11+。请检查系统 PATH，或使用自带运行时的试玩包。'
}

$form = [Form]::new()
$form.Text = 'EraTW-Next  ·  本机试玩与存档恢复'
$form.StartPosition = 'CenterScreen'
$form.FormBorderStyle = 'FixedDialog'
$form.MaximizeBox = $false
$form.Font = [Font]::new('Microsoft YaHei UI', 9.5)
$form.ClientSize = [Size]::new(800, 566)
$panel = [Panel]::new()
$panel.Size = [Size]::new(800, 412)
$form.Controls.Add($panel)

function Add-Control($control, $caption, $x, $y, $width, $height) {
    $control.SetBounds($x, $y, $width, $height)
    $control.Text = $caption
    $panel.Controls.Add($control)
    return $control
}

function Add-PathRow($caption, $y, $buttonText = '浏览…') {
    [void](Add-Control ([Label]::new()) $caption 16 ($y + 4) 132 25)
    $box = Add-Control ([TextBox]::new()) '' 152 $y 526 28
    $browse = Add-Control ([Button]::new()) $buttonText 688 ($y - 2) 96 30
    $browse.Tag = $box
    $browse.Add_Click({
        $picker = [FolderBrowserDialog]::new()
        $picker.ShowNewFolderButton = $false
        $picker.Description = '选择可信的本机目录'
        if ($this.Tag -eq $destination) { $picker.Description = '选择现有父目录，面板会填写一个可编辑的新目录名' }
        try {
            if ($picker.ShowDialog($form) -eq 'OK') {
                $path = Get-LocalPath $picker.SelectedPath
                if ($this.Tag -eq $destination) {
                    $path = [Path]::Combine($path, ('试玩恢复-' + [DateTime]::Now.ToString('yyyyMMdd-HHmmss')))
                }
                $this.Tag.Text = $path
            }
        } catch { $log.Text = $_.Exception.Message } finally { $picker.Dispose() }
    })
    return $box
}

[void](Add-Control ([Label]::new()) '仅选择可信的本机试玩安装根（含 candidate.json）。内容包留空使用原包，玩家数据留空使用默认位置。' 16 12 768 24)
$bundle = Add-PathRow '试玩安装根（必选）' 44
$content = Add-PathRow '内容包（可选）' 82
$data = Add-PathRow '玩家数据（可选）' 120
$check = Add-Control ([Button]::new()) '校验（不启动）' 152 158 150 34
$play = Add-Control ([Button]::new()) '启动试玩' 312 158 150 34
$list = Add-Control ([Button]::new()) '列出可恢复快照' 472 158 206 34
[void](Add-Control ([Label]::new()) '手选快照 ID 与对应存档。恢复只复制到新目录，不覆盖原件，不保证中断的存档可读。' 16 207 768 24)
$snapshots = Add-Control ([ListBox]::new()) '' 16 233 768 96
$snapshots.HorizontalScrollbar = $true
$destination = Add-PathRow '恢复到（新目录）' 337 '选父目录…'
$recover = Add-Control ([Button]::new()) '复制所选快照…' 152 374 150 32
$recover.Enabled = $false
[void](Add-Control ([Label]::new()) '请选择当前玩家数据和安装包以外的位置，目标目录必须尚不存在。' 312 380 472 25)
$log = [TextBox]::new()
$log.Multiline = $true
$log.ReadOnly = $true
$log.ScrollBars = 'Vertical'
$log.SetBounds(16, 418, 768, 132)
$form.Controls.Add($log)

$keepHistory = Add-Control ([CheckBox]::new()) '保留历史' 686 158 107 34
$keepHistory.AccessibleDescription = '在玩家目录按内容版本保留本机明文日志，可能含个人输入。默认关闭。'
$keepHistory.Add_Click({
    if ($keepHistory.Checked -and [MessageBox]::Show($form, $keepHistory.AccessibleDescription,
            '确认保留本机历史', 'YesNo', 'Question', 'Button2') -ne 'Yes') { $keepHistory.Checked = $false }
})

function Clear-Snapshots {
    $snapshots.Items.Clear()
    $snapshots.Tag = $null
    $recover.Enabled = $false
}
foreach ($box in $bundle, $content, $data) {
    $box.Add_TextChanged({ Clear-Snapshots; $log.Clear() })
}
$snapshots.Add_SelectedIndexChanged({ $recover.Enabled = $snapshots.SelectedIndex -ge 0 })

function Show-Snapshots([string]$text) {
    $result = ConvertFrom-Json -InputObject $text
    if (-not $result.store -or $result.sources -isnot [array]) { throw '无法识别快照列表，请核对启动脚本版本。' }
    foreach ($source in $result.sources) {
        $state = if ($source.kind -eq 'session') { '中断' } elseif ($source.current -eq $true) { '当前' } else { '历史' }
        $meta = @()
        if ($source.modified_utc) {
            try {
                $local = [DateTimeOffset]::Parse([string]$source.modified_utc, [Globalization.CultureInfo]::InvariantCulture).ToLocalTime()
                $meta += $local.ToString('yyyy-MM-dd HH:mm:ss')
            } catch { }
        }
        if ($null -ne $source.size_bytes) { $meta += ('{0:0} KiB' -f ([double]$source.size_bytes / 1KB)) }
        $head = "[$state]"
        if ($meta.Count -gt 0) { $head += ' ' + ($meta -join ' · ') }
        [void]$snapshots.Items.Add(($head + ' | ' + ($source.slots -join '、') + ' | ' + $source.id))
    }
    $snapshots.Tag = $result
    $snapshots.SelectedIndex = -1
    $log.Text = "存档库：$($result.store)`r`n可恢复快照：$($result.sources.Count) 个。"
    if ($result.checkpoints) { $log.Text += "`r`n绘卷等待点（单独保存）：$($result.checkpoints)" }
}

$timer = [Windows.Forms.Timer]::new()
$timer.Interval = 250
function Start-TrialAction($mode) {
    $worker = $null
    try {
        if (-not [File]::Exists($launcher)) { throw '面板同目录缺少 run_mounted_trial.py。' }
        if (-not $bundle.Text.Trim()) { throw '请先选择可信的本机试玩安装根。' }
        $install = Get-LocalPath $bundle.Text
        $media = $null
        $player = $null
        $options = @('--bundle', $install)
        if ($content.Text.Trim()) { $media = Get-LocalPath $content.Text; $options += @('--content-bundle', $media) }
        if ($data.Text.Trim()) { $player = Get-LocalPath $data.Text; $options += @('--data-root', $player) }
        $target = $null
        switch ($mode) {
            '校验' { $options += '--check'; if ($keepHistory.Checked) { $options += '--keep-history' } }
            '列出快照' { $options += '--list-recovery' }
            '恢复' {
                $index = $snapshots.SelectedIndex
                if ($index -lt 0 -or -not $snapshots.Tag) { throw '请先列出快照并手选一个 ID。' }
                $id = $snapshots.Tag.sources[$index].id
                if ($id -isnot [string] -or $id -notmatch '^[a-z0-9][a-z0-9_-]*$') { throw '无法识别该快照 ID，请重新列出快照。' }
                $target = Get-LocalPath $destination.Text
                if ([Directory]::Exists($target) -or [File]::Exists($target) -or -not [Directory]::Exists([Path]::GetDirectoryName($target))) {
                    throw '请选择现有父目录，并填写一个尚不存在的新目录名。'
                }
                $message = "存档库：$($snapshots.Tag.store)`r`n快照：$id`r`n新目录：$target`r`n`r`n只复制所选快照，保留原件。确认继续？"
                if ([MessageBox]::Show($form, $message, '确认恢复副本', 'YesNo', 'Question', 'Button2') -ne 'Yes') { return }
                $options += @('--recover', $id, '--recover-to', $target)
            }
            '试玩' { if ($keepHistory.Checked) { $options += '--keep-history' } }
            default { throw '未知操作。' }
        }
        $python = Get-TrialPython $install $media $player
        Clear-Snapshots
        # 原生命令逐项传参；在独立运行空间等待，游戏运行时不阻塞窗口。
        $worker = [PowerShell]::Create()
        [void]$worker.AddCommand($python)
        foreach ($arg in (@('-I', '-B', '-X', 'utf8', $launcher) + $options)) {
            [void]$worker.AddArgument($arg)
        }
        $panel.Enabled = $false
        $log.Text = "正在$mode… 请等待操作完成或在游戏中正常退出。"
        $form.Tag = @{ Worker = $worker; Pending = $worker.BeginInvoke(); Mode = $mode; Target = $target }
        $timer.Start()
    } catch {
        if ($worker) { $worker.Dispose() }
        $panel.Enabled = $true
        $log.Text = $_.Exception.Message
    }
}

$timer.Add_Tick({
    $state = $form.Tag
    if (-not $state.Pending.IsCompleted) { return }
    $timer.Stop()
    $worker = $state.Worker
    try {
        $text = $worker.EndInvoke($state.Pending) -join "`r`n"
        $code = $worker.Runspace.SessionStateProxy.GetVariable('LASTEXITCODE')
        $errors = $worker.Streams.Error -join "`r`n"
        if ($code -ne 0) {
            $log.Text = "$($state.Mode)失败（退出码 $code）。`r`n$errors`r`n$text"
            return
        }
        switch ($state.Mode) {
            '列出快照' { Show-Snapshots $text }
            '恢复' {
                $message = "已复制到：$($state.Target)`r`n副本尚未经试玩验证。要把它选为玩家数据目录吗？`r`n选择后请手动点击「启动试玩」。「否」保留原选择。"
                if ([MessageBox]::Show($form, $message, '副本已创建', 'YesNo', 'Information', 'Button2') -eq 'Yes') {
                    $data.Text = $state.Target
                }
                $log.Text = "恢复副本：$($state.Target)`r`n$text"
            }
            '校验' { $log.Text = "校验通过，未启动游戏。`r`n$text" }
            '试玩' { $log.Text = "试玩已退出。`r`n$errors" }
        }
    } catch {
        Clear-Snapshots
        $log.Text = $_.Exception.Message
    } finally {
        $worker.Dispose()
        $form.Tag = $null
        $panel.Enabled = $true
    }
})
$check.Add_Click({ Start-TrialAction '校验' })
$list.Add_Click({ Start-TrialAction '列出快照' })
$recover.Add_Click({ Start-TrialAction '恢复' })
$play.Add_Click({ Start-TrialAction '试玩' })
$form.Add_FormClosing({ if ($form.Tag) { $_.Cancel = $true } })

# Windows PowerShell 按控制台输出编码解码原生进程的管道。
$previousEncoding = [Console]::OutputEncoding
try {
    [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
    [void]$form.ShowDialog()
} finally {
    [Console]::OutputEncoding = $previousEncoding
    $timer.Dispose()
    $form.Dispose()
}
