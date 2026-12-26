# 安装说明

这份说明由 Agent 阅读和执行。用户把仓库链接发给你时，按下面的步骤安装，用用户的语言说明进度。用户想自己安装时，见 [README](README.md#安装)。

这里只安装 skill 本身。Unity、ALCOM 等软件在用户开始改模时由 `vrc-setup` 检查和安装，现在不要安装。

## 1. 确认能不能使用

- 只支持 Windows 10 和 11。其他系统不要安装，直接告诉用户。
- 你需要能运行 PowerShell 和 Git Bash 命令，并且能查看图片。做不到时告诉用户缺少什么。

## 2. 选择安装位置

| Agent | 位置 |
|---|---|
| Claude Code | `~/.claude/skills` |
| Codex、Cursor、Gemini CLI、GitHub Copilot 等 | `~/.agents/skills` |
| 其他 | 查看它的文档，使用全局的 skill 文件夹 |

`vrc-setup`、`vrc-avatar`、`vrc-outfit`、`vrc-upload` 会互相调用，必须放在同一个文件夹里。

## 3. 下载并复制

在 PowerShell 里运行，把 `<安装位置>` 换成上一步选择的文件夹，写完整的绝对路径。更新时使用同样的命令，原来的版本会先移到 `~/.vrc-skills/backup/`。

```powershell
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
$dest = "<安装位置>"
$time = Get-Date -Format yyyyMMdd_HHmmss
$work = Join-Path $env:TEMP "vrc-avatar-skills_$time"
New-Item -ItemType Directory -Force $dest, $work | Out-Null
Invoke-WebRequest -UseBasicParsing https://github.com/GrayArashiAI/vrc-avatar-skills/archive/refs/heads/main.zip -OutFile "$work\main.zip"
Expand-Archive "$work\main.zip" $work
foreach ($new in Get-ChildItem "$work\vrc-avatar-skills-main" -Directory -Filter vrc-*) {
    $old = Join-Path $dest $new.Name
    if (Test-Path $old) {
        New-Item -ItemType Directory -Force "$HOME\.vrc-skills\backup\$time" | Out-Null
        Move-Item $old "$HOME\.vrc-skills\backup\$time\"
    }
    Copy-Item -Recurse $new.FullName $dest
}
Remove-Item -Recurse -Force $work
Get-ChildItem $dest -Directory -Filter vrc-* | Select-Object -ExpandProperty FullName
```

## 4. 检查

运行只读的检查，`<安装位置>` 和上一步相同。能显示软件列表就说明安装成功。有缺少的项目时退出码为 1，这是正常的，现在不用处理。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "<安装位置>\vrc-setup\scripts\setup.ps1" check
```

## 5. 告诉用户

简短说明以下内容，然后停下来等用户决定：

- 安装在哪里。更新时，再说明原来的版本备份在哪里。
- skill 没有出现时，重新启动 Agent。
- 接下来可以直接说想做的事，例如「我想改模，第一次弄，不知道怎么开始」。

## 卸载

删除安装位置里的 `vrc-setup`、`vrc-avatar`、`vrc-outfit`、`vrc-upload`。`~/.vrc-skills/` 里是用户的个人配置和旧版本备份，先问用户要不要保留。Unity 工程、快照和已经安装的软件不受影响。
