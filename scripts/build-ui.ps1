param()
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Ui = Join-Path $Root 'ui'
$Src = Join-Path $Ui 'src'
$Lib = Join-Path $Ui 'lib\Newtonsoft.Json.dll'
$Csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path -LiteralPath $Csc)) { throw "C# compiler not found: $Csc" }
if (-not (Test-Path -LiteralPath $Lib)) { throw "Newtonsoft.Json.dll not found: $Lib" }
# Chrome relaunches the tiny native host while the desktop app is down. Stop any
# in-flight host so its executable is not locked when the compiler writes it.
Get-Process 'USGuard.NativeHost' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 150
Copy-Item -LiteralPath $Lib -Destination (Join-Path $Ui 'Newtonsoft.Json.dll') -Force

$appSources = Get-ChildItem -LiteralPath $Src -Filter '*.cs' | Where-Object { $_.Name -ne 'NativeHostProgram.cs' } | ForEach-Object { $_.FullName }
$appArgs = @(
    '/nologo', '/codepage:65001', '/target:winexe', '/platform:x64', '/optimize+', '/debug-',
    "/win32icon:$Ui\usguard.ico",
    "/win32manifest:$Ui\app.manifest",
    "/out:$Ui\USGuard.exe",
    "/r:$Lib",
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll',
    '/r:System.Management.dll', '/r:System.Security.dll'
) + $appSources

& $Csc @appArgs
if ($LASTEXITCODE -ne 0) { throw "USGuard.exe compile failed ($LASTEXITCODE)" }

$hostSources = @(
    (Join-Path $Src 'NativeFraming.cs'),
    (Join-Path $Src 'NativeHostProgram.cs')
)
# Console subsystem is required for Chrome native messaging stdin/stdout.
# Chrome starts it without a visible console; do not switch this to winexe.
& $Csc /nologo /codepage:65001 /target:exe /platform:x64 /optimize+ /debug- "/out:$Ui\USGuard.NativeHost.exe" /r:System.dll /r:System.Core.dll @hostSources
if ($LASTEXITCODE -ne 0) { throw "USGuard.NativeHost.exe compile failed ($LASTEXITCODE)" }

# Resolve the native messaging manifest for this exact installation path.
$manifestTemplate = Get-Content -Raw -LiteralPath (Join-Path $Ui 'native-host\com.usguard.bridge.template.json') | ConvertFrom-Json
$manifestTemplate.path = (Join-Path $Ui 'USGuard.NativeHost.exe')
$manifestJson = $manifestTemplate | ConvertTo-Json -Depth 5
[System.IO.File]::WriteAllText((Join-Path $Ui 'native-host\com.usguard.bridge.json'), $manifestJson, (New-Object System.Text.UTF8Encoding($false)))

if (-not (Test-Path -LiteralPath (Join-Path $Ui 'USGuard.exe.config'))) {
    throw "USGuard.exe.config missing"
}

$items = 'USGuard.exe', 'USGuard.NativeHost.exe', 'Newtonsoft.Json.dll', 'usguard.ico', 'native-host\com.usguard.bridge.json'
foreach ($item in $items) {
    $f = Join-Path $Ui $item
    $fi = Get-Item -LiteralPath $f
    Write-Output ("BUILT {0}  {1} bytes" -f $fi.FullName, $fi.Length)
}
Write-Output 'BUILD OK'
