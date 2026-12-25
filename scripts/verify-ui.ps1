param()
$ErrorActionPreference = 'Continue'
$Root = Split-Path -Parent $PSScriptRoot
$Ui = Join-Path $Root 'ui'
$script:failed = 0
function Check([string]$Name, [bool]$Ok, [string]$Detail) {
    if ($Ok) { Write-Output ("[PASS] {0}  {1}" -f $Name, $Detail) }
    else { Write-Output ("[FAIL] {0}  {1}" -f $Name, $Detail); $script:failed++ }
}

$app = Get-Process 'USGuard' -ErrorAction SilentlyContinue | Select-Object -First 1
Check 'USGuard 进程' ($null -ne $app) $(if ($app) { 'PID ' + $app.Id } else { '未运行' })
$xray = Get-Process 'xray' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $Root 'runtime\xray.exe') } | Select-Object -First 1
$sing = Get-Process 'sing-box' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $Root 'runtime\sing-box.exe') } | Select-Object -First 1
Check 'Xray 进程' ($null -ne $xray) $(if ($xray) { 'PID ' + $xray.Id } else { '未运行' })
Check 'sing-box 进程' ($null -ne $sing) $(if ($sing) { 'PID ' + $sing.Id } else { '未运行' })
foreach ($port in @(7890, 7891, 7892, 7898)) {
    $c = New-Object System.Net.Sockets.TcpClient
    $ok = $false
    try { $ar = $c.BeginConnect('127.0.0.1', $port, $null, $null); $ok = $ar.AsyncWaitHandle.WaitOne(600); if ($ok) { $c.EndConnect($ar) } } catch { }
    finally { $c.Close() }
    Check ("端口 $port") $ok $(if ($ok) { '监听中' } else { '未连接' })
}
$adapter = Get-NetAdapter -Name 'USG-TUN' -ErrorAction SilentlyContinue
Check 'USG-TUN 适配器' ($null -ne $adapter -and $adapter.Status -eq 'Up') $(if ($adapter) { [string]$adapter.Status } else { '不存在' })

$task = Get-ScheduledTask -TaskName 'USGuard' -ErrorAction SilentlyContinue
Check '计划任务 USGuard' ($null -ne $task) $(if ($task) { [string]$task.State } else { '不存在' })
if ($task) {
    $triggers = @($task.Triggers | ForEach-Object { $_.CimClass.CimClassName })
    Check '登录触发器' ($triggers -contains 'MSFT_TaskLogonTrigger') ($triggers -join ', ')
    $timeTrigger = $task.Triggers | Where-Object { $_.CimClass.CimClassName -eq 'MSFT_TaskTimeTrigger' } | Select-Object -First 1
    $rep = if ($timeTrigger) { [string]$timeTrigger.Repetition.Interval } else { '' }
    Check '每分钟看门狗触发器' ($rep -eq 'PT1M') $rep
    $action = $task.Actions | Select-Object -First 1
    Check '计划任务参数' ($action.Arguments -match '--autostart' -and $action.Execute -match 'USGuard\.exe$') ([string]$action.Execute + ' ' + [string]$action.Arguments)
    Check '应用自提权（Limited 任务）' ([string]$task.Principal.RunLevel -eq 'Limited') ([string]$task.Principal.RunLevel + '，USGuard.exe 启动时通过 runas 获取管理员令牌')
    Check '单实例策略' ([string]$task.Settings.MultipleInstances -eq 'IgnoreNew') ([string]$task.Settings.MultipleInstances)
    Check '失败自动重启' ([int]$task.Settings.RestartCount -ge 1 -and [string]$task.Settings.RestartInterval -ne '') ("count=$($task.Settings.RestartCount) interval=$($task.Settings.RestartInterval)")
    Check '无执行时限' ([string]$task.Settings.ExecutionTimeLimit -eq 'PT0S') ([string]$task.Settings.ExecutionTimeLimit)
}

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$run = Get-ItemProperty -Path $runKey -Name 'USGuard' -ErrorAction SilentlyContinue
$vbs = Join-Path $Root 'runtime\start-ui-fallback.vbs'
Check 'HKCU Run 兜底' ($null -ne $run -and $run.USGuard -match 'start-ui-fallback\.vbs' -and (Test-Path -LiteralPath $vbs)) $(if ($run) { [string]$run.USGuard } else { '不存在' })
$legacyTask = Get-ScheduledTask -TaskName 'USGuard-Xray' -ErrorAction SilentlyContinue
Check '旧 Xray 任务已停用' ($null -eq $legacyTask) $(if ($legacyTask) { '仍存在' } else { '不存在' })
$legacyRun = Get-ItemProperty -Path $runKey -Name 'USGuard-TUN' -ErrorAction SilentlyContinue
Check '旧 TUN Run 已移除' ($null -eq $legacyRun) $(if ($legacyRun) { '仍存在' } else { '不存在' })

$nativeKey = 'HKCU:\Software\Google\Chrome\NativeMessagingHosts\com.usguard.bridge'
$native = (Get-ItemProperty -Path $nativeKey -ErrorAction SilentlyContinue).'(default)'
$nativeOk = $false
$nativeDetail = '注册表缺失'
$extTemplate = Get-Content -Raw -LiteralPath (Join-Path $Root 'ui\native-host\com.usguard.bridge.template.json') | ConvertFrom-Json
$expectedOrigin = [string]$extTemplate.allowed_origins[0]
if ($native -and (Test-Path -LiteralPath $native)) {
    try {
        $nm = [System.IO.File]::ReadAllText($native, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
        $nativeOk = ($nm.name -eq 'com.usguard.bridge') -and ($nm.type -eq 'stdio') -and (Test-Path -LiteralPath $nm.path) -and ($nm.allowed_origins -contains $expectedOrigin)
        $nativeDetail = $nm.path
    } catch { $nativeDetail = $_.Exception.Message }
} elseif ($native) { $nativeDetail = $native + ' 不存在' }
Check 'Native Messaging Host' $nativeOk $nativeDetail

$ext = Get-Content -Raw -LiteralPath (Join-Path $Root 'extension\manifest.json') | ConvertFrom-Json
Check '扩展版本 0.3.0' ($ext.version -eq '0.3.0') ([string]$ext.version)
Check '扩展 nativeMessaging 权限' (@($ext.permissions) -contains 'nativeMessaging') ([string]::Join(',', @($ext.permissions)))

$settingsPath = Join-Path $env:LOCALAPPDATA 'USGuard\settings.json'
$settingsOk = Test-Path -LiteralPath $settingsPath
Check '设置持久化' $settingsOk $settingsPath
if ($settingsOk) {
    try {
        $st = [System.IO.File]::ReadAllText($settingsPath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
        Write-Output ("       当前开关：TUN={0} 系统代理={1} Chrome={2} 扩展={3}" -f $st.MasterOn, $st.SystemProxyOn, $st.ChromeProxyOn, $st.ExtensionArmed)
    } catch { Write-Output ('       读取设置失败：' + $_.Exception.Message) }
}
try {
    $geo = & curl.exe -sS --max-time 12 -x http://127.0.0.1:7898 https://api.ip.sb/geoip | ConvertFrom-Json
    $expectedIp = ''
    if ($settingsOk) { try { $expectedIp = [string]$st.ExpectedIp } catch { } }
    $exitOk = if ($expectedIp) { $geo.ip -eq $expectedIp } else { $geo.country_code -eq 'US' }
    $label = if ($expectedIp) { "IP=$($geo.ip) expected=$expectedIp country=$($geo.country_code) city=$($geo.city)" } else { "IP=$($geo.ip) country=$($geo.country_code) city=$($geo.city) (ExpectedIp 留空：仅要求 US)" }
    Check 'US-only 入口出口' $exitOk $label
} catch { Check 'US-only 入口出口' $false $_.Exception.Message }
$logPath = Join-Path $env:LOCALAPPDATA 'USGuard\logs\usguard.log'
$logTail = if (Test-Path -LiteralPath $logPath) { Get-Content -LiteralPath $logPath -Tail 120 -Encoding UTF8 } else { @() }
Check '出口检测通过日志' (@($logTail | Where-Object { $_ -match '出口检测通过' }).Count -gt 0) '最近日志中找到出口检测通过'
Check '扩展桥接已连接' (@($logTail | Where-Object { $_ -match '扩展已连接' }).Count -gt 0) '最近日志中找到扩展已连接'

if ($script:failed -gt 0) { Write-Output ("VERIFY FAILED: {0} 项失败" -f $script:failed); exit 1 }
Write-Output 'VERIFY OK'
exit 0
