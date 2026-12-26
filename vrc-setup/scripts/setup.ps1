# 检查和准备改模环境。兼容 Windows 自带的 PowerShell 5.1。
#   setup.ps1 check    [-Project 工程]   检查软件、仓库和工程里的工具包，只读
#   setup.ps1 repos                      添加 repos.txt 里的仓库
#   setup.ps1 packages  -Project 工程    安装 packages.txt 里还没有的工具包
param([ValidateSet('check', 'repos', 'packages')][string]$Action = 'check', [string]$Project)
[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
$here = Split-Path $PSScriptRoot
# 刚安装的软件不在当前会话的 PATH 里，重新从系统读取
$env:Path = $env:Path + ';' + [Environment]::GetEnvironmentVariable('Path', 'User') + ';' + [Environment]::GetEnvironmentVariable('Path', 'Machine')
$script:missing = 0

function Read-List($name) { Get-Content (Join-Path $here $name) -Encoding UTF8 | Where-Object { $_ -and $_ -notmatch '^#' } }
function Read-Json($path) { if (Test-Path -LiteralPath $path) { Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json } }
function Show-Ok($name, $detail) { "[正常] $name  $detail" }
function Show-Missing($name, $fix) { $script:missing++; "[缺少] $name  → $fix" }
function Get-Version($exe, $arg = '--version') {
  $c = Get-Command $exe -CommandType Application -ErrorAction SilentlyContinue | Where-Object { $_.Source -notmatch 'WindowsApps\\python' } | Select-Object -First 1
  if ($c) { try { ("" + (& $c.Source $arg 2>&1 | Select-Object -First 1)) -replace '^[^\d]*', '' } catch { '' } }
}
# Unity 打开工程时会一直占用这个文件；异常退出后文件可能留下，但不再被占用
function Test-Open { $f = Join-Path $Project 'Temp\UnityLockfile'; if (Test-Path -LiteralPath $f) { try { [IO.File]::Open($f, 'Open', 'ReadWrite', 'None').Close(); $false } catch { $true } } else { $false } }
function Get-Settings { Read-Json (Join-Path $env:LOCALAPPDATA 'VRChatCreatorCompanion\settings.json') }
function Get-Locked { (Read-Json (Join-Path $Project 'Packages\vpm-manifest.json')).locked }

if ($Project) {
  if (-not (Test-Path -LiteralPath (Join-Path $Project 'ProjectSettings\ProjectVersion.txt'))) { "这不是 Unity 工程: $Project"; exit 2 }
  $Project = (Resolve-Path -LiteralPath $Project).ProviderPath
}

if ($Action -eq 'repos') {
  if (-not (Get-Version 'vrc-get')) { '还没有安装 vrc-get，先运行 setup.ps1 check'; exit 2 }
  $file = Join-Path $env:LOCALAPPDATA 'VRChatCreatorCompanion\settings.json'
  if (Test-Path $file) { Copy-Item $file "$file.bak" -Force }
  vrc-get repo import -y (Join-Path $here 'repos.txt') 2>&1 | ForEach-Object { "$_" } | Where-Object { $_ -notmatch 'lines are invalid|^- #' }
  exit $LASTEXITCODE
}

if ($Action -eq 'packages') {
  if (-not $Project) { '请用 -Project 指定工程'; exit 2 }
  if (Test-Open) { '工程正在 Unity 里打开。先保存并关闭 Unity，再安装工具包。'; exit 2 }
  $locked = Get-Locked; $failed = 0
  foreach ($line in Read-List 'packages.txt') {
    $id = ($line -split ' ')[0]
    if ($locked.$id) { "[已有] $id $($locked.$id.version)"; continue }
    $out = vrc-get install -y -p $Project $id 2>&1 | ForEach-Object { "$_" }
    $v = (Get-Locked).$id.version
    if ($v) { "[安装] $id $v" } else { $failed++; "[失败] $id"; $out | ForEach-Object { "    $_" } }
  }
  exit $failed
}

'== 软件 =='
$need = @(
  @('Git（包含 Git Bash）', 'git', 'Git.Git'),
  @('Python', 'python', 'Python.Python.3.13'),
  @('vrc-get', 'vrc-get', 'anatawa12.vrc-get'),
  @('isuzu-unity-cli', 'isuzu-unity-cli', 'IsuzuShiranui.IsuzuUnityCli'))
foreach ($n in $need) {
  $v = Get-Version $n[1]
  if ($v) { Show-Ok $n[0] $v } else { Show-Missing $n[0] "winget install --exact --id $($n[2])" }
}
$settings = Get-Settings
$alcom = @("$env:LOCALAPPDATA\ALCOM\ALCOM.exe", "$env:ProgramFiles\ALCOM\ALCOM.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
$vcc = "$env:LOCALAPPDATA\Programs\VRChat Creator Companion\CreatorCompanion.exe"
if ($alcom) { Show-Ok 'ALCOM' $alcom } elseif (Test-Path $vcc) { Show-Ok 'VCC' $vcc } else { Show-Missing 'ALCOM' 'winget install --exact --id anatawa12.ALCOM' }

$want = '2022.3.22f1'
if ($Project) { $want = [regex]::Match((Get-Content -LiteralPath (Join-Path $Project 'ProjectSettings\ProjectVersion.txt') -Raw), 'm_EditorVersion: (\S+)').Groups[1].Value }
$roots = @("$env:ProgramFiles\Unity\Hub\Editor")
$second = Join-Path $env:APPDATA 'UnityHub\secondaryInstallPath.json'
if (Test-Path $second) { $roots += (Get-Content $second -Raw).Trim().Trim('"') -replace '\\\\', '\' }
$editor = @($roots | Where-Object { $_ } | ForEach-Object { Join-Path $_ "$want\Editor\Unity.exe" }) + @($settings.unityEditors | Where-Object { "$_" -match [regex]::Escape($want) }) | Where-Object { Test-Path $_ } | Select-Object -First 1
if ($editor) { Show-Ok "Unity $want" $editor } else { Show-Missing "Unity $want" '用 Unity Hub 安装，见 SKILL.md' }

"`n== 仓库 =="
$have = @($settings.userRepos | ForEach-Object { "$($_.url)".TrimEnd('/') })
$lack = @(Read-List 'repos.txt' | Where-Object { $have -notcontains $_.TrimEnd('/') })
if ($lack) { $lack | ForEach-Object { Show-Missing $_ 'setup.ps1 repos' } } else { Show-Ok '默认仓库' '全部已添加' }

if ($Project) {
  "`n== 工程 $Project =="
  $locked = Get-Locked
  foreach ($line in Read-List 'packages.txt') {
    $id, $about = $line -split ' ', 2
    if ($locked.$id) { Show-Ok ($about -split '：')[0] $locked.$id.version } else { Show-Missing ($about -split '：')[0] "setup.ps1 packages -Project `"$Project`"" }
  }
  $cli = Get-Version 'isuzu-unity-cli'; $pkg = $locked.'jp.shiranui-isuzu.unity-mcp'.version
  if ($cli -and $pkg -and $cli -ne $pkg) { "[更新] Unity MCP 的版本不一致：命令行 $cli，工程里的包 $pkg" }
  if (Get-Version 'vrc-get') {
    $old = @(vrc-get outdated -p $Project 2>$null | Where-Object { $_ -match '\S' })
    if ($old) { '可以更新的工具包：'; $old | ForEach-Object { "  $_" } }
  }
}
if ($script:missing) { "`n缺少 $($script:missing) 项"; exit 1 } else { "`n没有缺少的内容" }
