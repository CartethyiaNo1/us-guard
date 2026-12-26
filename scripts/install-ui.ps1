param()
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Ui = Join-Path $Root 'ui'
$Exe = Join-Path $Ui 'USGuard.exe'
$HostExe = Join-Path $Ui 'USGuard.NativeHost.exe'
$LogDir = Join-Path $Root 'logs'
$LogFile = Join-Path $LogDir 'install-ui.log'
New-Item -ItemType Directory -Force -Path $LogDir | Out-Null

function Write-Log([string]$Message) {
    $line = '{0}  {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message
    Add-Content -LiteralPath $LogFile -Value $line -Encoding UTF8
    Write-Output $line
}

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    $p = Start-Process -FilePath 'powershell.exe' -Verb RunAs -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + $PSCommandPath + '"')) -Wait -PassThru
    exit $p.ExitCode
}

try {
    # Generate the concrete Native Messaging manifest from the shipped template.
    # Source/release archives intentionally contain only the template (no machine path).
    $manifestTemplatePath = Join-Path $Ui 'native-host\com.usguard.bridge.template.json'
    $manifestPath = Join-Path $Ui 'native-host\com.usguard.bridge.json'
    if (Test-Path -LiteralPath $manifestTemplatePath) {
        $tpl = [System.IO.File]::ReadAllText($manifestTemplatePath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
        $tpl.path = $HostExe
        [System.IO.File]::WriteAllText($manifestPath, ($tpl | ConvertTo-Json -Depth 5), (New-Object System.Text.UTF8Encoding($false)))
    }
    foreach ($required in @($Exe, $HostExe, (Join-Path $Ui 'Newtonsoft.Json.dll'), (Join-Path $Ui 'USGuard.exe.config'), (Join-Path $Ui 'native-host\com.usguard.bridge.json'))) {
        if (-not (Test-Path -LiteralPath $required)) { throw "缺少文件：$required（请先运行 scripts\build-ui.ps1）" }
    }
    $xrayCfg = Join-Path $Root 'xray\config.json'
    $xrayExample = Join-Path $Root 'xray\config.example.json'
    if (-not (Test-Path -LiteralPath $xrayCfg) -and (Test-Path -LiteralPath $xrayExample)) {
        Copy-Item -LiteralPath $xrayExample -Destination $xrayCfg -Force
        Write-Log '已创建 xray\config.json（来自占位模板，请填入自己的代理信息，或之后在界面里添加自定义代理）'
    }
    Write-Log '开始安装 US Guard Desktop 1.1.0'
    $autostartFlag = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'USGuard\autostart.disabled'
    if (Test-Path -LiteralPath $autostartFlag) {
        Remove-Item -LiteralPath $autostartFlag -Force -ErrorAction SilentlyContinue
        Write-Log '已清除用户退出标记，恢复开机自启与看门狗'
    }

    # 1. Stop the old tray instance. Its Xray/sing-box children are cleaned up by the new instance.
    Get-Process 'USGuard' -ErrorAction SilentlyContinue | ForEach-Object {
        Write-Log ('停止旧的 USGuard 进程 PID ' + $_.Id)
        try { Stop-Process -Id $_.Id -Force -ErrorAction Stop } catch { }
    }
    Start-Sleep -Milliseconds 900

    # 2. Backup old autostart registrations that this installer replaces.
    $backup = Join-Path $LogDir 'backup-autostart'
    New-Item -ItemType Directory -Force -Path $backup | Out-Null
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    try {
        $oldTask = Get-ScheduledTask -TaskName 'USGuard-Xray' -ErrorAction Stop
        Export-ScheduledTask -TaskName 'USGuard-Xray' | Set-Content -LiteralPath (Join-Path $backup ("USGuard-Xray-$stamp.xml")) -Encoding UTF8
        Write-Log '已备份旧计划任务 USGuard-Xray'
    } catch { }
    $oldRun = Get-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -ErrorAction SilentlyContinue
    if ($oldRun) {
        $runDump = [ordered]@{}
        foreach ($name in @('USGuard-TUN', 'USGuard-Xray', 'USGuard', 'USGuard-StartUI')) {
            $v = $oldRun.$name
            if ($v) { $runDump[$name] = $v }
        }
        if ($runDump.Count -gt 0) {
            $runDump | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $backup ("run-values-$stamp.json")) -Encoding UTF8
            Write-Log '已备份旧 HKCU Run 项'
        }
    }

    # 3. Chrome native messaging host (current user, 64-bit Chrome reads this view).
    $nativeKey = 'HKCU:\Software\Google\Chrome\NativeMessagingHosts\com.usguard.bridge'
    New-Item -Path $nativeKey -Force | Out-Null
    Set-Item -Path $nativeKey -Value $manifestPath
    Write-Log ('已注册 Chrome Native Messaging Host：' + $manifestPath)

    # 4. Run-key fallback: a tiny VBScript that only elevates when USGuard.exe is absent.
    $vbsPath = Join-Path $Root 'runtime\start-ui-fallback.vbs'
    $vbs = @"
Option Explicit
Dim svc, procs, sh
Set svc = GetObject("winmgmts:\\.\root\cimv2")
Set procs = svc.ExecQuery("SELECT ProcessId FROM Win32_Process WHERE Name = 'USGuard.exe'")
If procs.Count = 0 Then
    Set sh = CreateObject("Shell.Application")
    sh.ShellExecute "$Exe", "--autostart", "$Root", "runas", 0
End If
"@
    # UTF-16 LE with BOM keeps non-ASCII install paths intact in wscript.
    [System.IO.File]::WriteAllText($vbsPath, $vbs, [System.Text.Encoding]::Unicode)
    Set-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'USGuard' -Value ('wscript.exe //B "' + $vbsPath + '"')
    Write-Log '已写入 HKCU Run 兜底启动项（仅在进程不存在时提权拉起）'

    # 4b. Desktop shortcut so the user can find and launch the app directly.
    $desktop = [Environment]::GetFolderPath('Desktop')
    $shortcutPath = Join-Path $desktop 'US Guard.lnk'
    $ws = New-Object -ComObject WScript.Shell
    $sc = $ws.CreateShortcut($shortcutPath)
    $sc.TargetPath = $Exe
    $sc.Arguments = ''
    $sc.WorkingDirectory = $Root
    $sc.IconLocation = (Join-Path $Ui 'usguard.ico') + ',0'
    $sc.Description = 'US Guard 美国出口统一控制台'
    $sc.Save()
    Write-Log ('已创建桌面快捷方式：' + $shortcutPath)

    # 5. Primary autostart: logon + 1-minute watchdog trigger, single instance,
    #    restart on failure, no execution time limit. The task intentionally runs
    #    with a limited token; USGuard.exe self-elevates through UAC (the machine
    #    is configured for silent admin approval), which avoids Task Scheduler's
    #    elevated-token CreateProcess failure and still gives Wintun its admin
    #    token in the interactive session.
    $user = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
    $esc = { param($s) [System.Security.SecurityElement]::Escape([string]$s) }
    $start = (Get-Date).AddMinutes(1).ToString('yyyy-MM-ddTHH:mm:ss')
    $xml = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Author>US Guard</Author>
    <Description>US Guard Desktop 守护启动：登录即启，每分钟看门狗检查，单实例，失败自动重启；应用自行提权获取管理员令牌。</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>$(& $esc $user)</UserId>
      <Delay>PT3S</Delay>
    </LogonTrigger>
    <TimeTrigger>
      <Repetition>
        <Interval>PT1M</Interval>
        <StopAtDurationEnd>false</StopAtDurationEnd>
      </Repetition>
      <StartBoundary>$start</StartBoundary>
      <Enabled>true</Enabled>
    </TimeTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>$(& $esc $user)</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>LeastPrivilege</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>true</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings>
      <StopOnIdleEnd>false</StopOnIdleEnd>
      <RestartOnIdle>false</RestartOnIdle>
    </IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>4</Priority>
    <RestartOnFailure>
      <Interval>PT1M</Interval>
      <Count>999</Count>
    </RestartOnFailure>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>$(& $esc $Exe)</Command>
      <Arguments>--autostart</Arguments>
      <WorkingDirectory>$(& $esc $Root)</WorkingDirectory>
    </Exec>
  </Actions>
</Task>
"@
    Register-ScheduledTask -TaskName 'USGuard' -Xml $xml -Force | Out-Null
    Write-Log '已注册计划任务 USGuard：登录触发 + 每分钟重复看门狗 + 单实例 + 失败重启；应用自提权获取管理员令牌'

    # 6. Retire the old two-task/Run arrangement. The desktop app now owns both
    #    Xray and sing-box, so old launchers would only race with it.
    try {
        Get-ScheduledTask -TaskName 'USGuard-Xray' -ErrorAction SilentlyContinue | Unregister-ScheduledTask -Confirm:$false
        Write-Log '已停用旧计划任务 USGuard-Xray'
    } catch { }
    $runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    foreach ($legacy in @('USGuard-TUN', 'USGuard-StartUI')) {
        $existing = Get-ItemProperty -Path $runKey -Name $legacy -ErrorAction SilentlyContinue
        if ($existing) {
            Remove-ItemProperty -Path $runKey -Name $legacy -ErrorAction SilentlyContinue
            Write-Log ('已移除旧 Run 项：' + $legacy)
        }
    }

    # 7. Start the primary task and wait for the tray process.
    Start-ScheduledTask -TaskName 'USGuard'
    $started = $false
    for ($i = 0; $i -lt 20; $i++) {
        Start-Sleep -Milliseconds 500
        if (Get-Process 'USGuard' -ErrorAction SilentlyContinue) { $started = $true; break }
    }
    if (-not $started) {
        Write-Log '计划任务未在 10 秒内拉起进程，使用直接启动兜底'
        Start-Process -FilePath $Exe -ArgumentList '--autostart' -WorkingDirectory $Root
    }
    Start-Sleep -Seconds 7
    $p = Get-Process 'USGuard' -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $p) { throw 'USGuard.exe 未能启动' }
    $adapter = Get-NetAdapter -Name 'USG-TUN' -ErrorAction SilentlyContinue
    $taskInfo = Get-ScheduledTaskInfo -TaskName 'USGuard' -ErrorAction SilentlyContinue
    Write-Log ('安装完成：USGuard PID=' + $p.Id + '，USG-TUN=' + $(if ($adapter) { $adapter.Status } else { '未就绪' }) + '，任务上次结果=' + $(if ($taskInfo) { $taskInfo.LastTaskResult } else { '未知' }))
    Write-Log '提示：退出请使用托盘右键“退出 US Guard”；直接结束进程时 Windows 任务计划会在下一次看门狗触发时自动拉起。'
    exit 0
}
catch {
    Write-Log ('安装失败：' + $_.Exception.Message)
    exit 1
}
