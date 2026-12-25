param()
$ErrorActionPreference = 'Continue'
$Root = Split-Path -Parent $PSScriptRoot
$LogFile = Join-Path $Root 'logs\uninstall-ui.log'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $LogFile) | Out-Null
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

Write-Log '开始卸载 US Guard Desktop 自启（保留程序文件、扩展与日志）'
Get-Process 'USGuard' -ErrorAction SilentlyContinue | ForEach-Object { try { Stop-Process -Id $_.Id -Force } catch { } }
Start-Sleep -Milliseconds 800
try { Unregister-ScheduledTask -TaskName 'USGuard' -Confirm:$false -ErrorAction Stop; Write-Log '已删除计划任务 USGuard' } catch { Write-Log ('计划任务 USGuard 不存在或删除失败：' + $_.Exception.Message) }
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
foreach ($name in @('USGuard', 'USGuard-TUN', 'USGuard-Xray')) {
    $v = Get-ItemProperty -Path $runKey -Name $name -ErrorAction SilentlyContinue
    if ($v) { Remove-ItemProperty -Path $runKey -Name $name -ErrorAction SilentlyContinue; Write-Log ('已移除 Run 项：' + $name) }
}
try {
    Remove-Item -Path 'HKCU:\Software\Google\Chrome\NativeMessagingHosts\com.usguard.bridge' -Recurse -Force -ErrorAction Stop
    Write-Log '已删除 Chrome Native Messaging Host 注册'
} catch { }
$desktopShortcut = Join-Path ([Environment]::GetFolderPath('Desktop')) 'US Guard.lnk'
if (Test-Path -LiteralPath $desktopShortcut) {
    Remove-Item -LiteralPath $desktopShortcut -Force -ErrorAction SilentlyContinue
    Write-Log ('已移除桌面快捷方式：' + $desktopShortcut)
}
Get-Process 'USGuard.NativeHost' -ErrorAction SilentlyContinue | ForEach-Object { try { Stop-Process -Id $_.Id -Force } catch { } }
Write-Log '卸载完成；旧版 USGuard-Xray / USGuard-TUN 不再被自动拉起。'
exit 0
