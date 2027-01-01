---
name: vrc-setup
description: 从零开始准备 VRChat 改模环境：安装 Unity、ALCOM、命令行工具和 isuzu Unity MCP，添加 VPM 仓库，新建工程，安装和更新工具包，检查并导入买来的素体和服装，建立 Base。用户说「我想改模」「第一次弄，不知道怎么开始」「装一下环境」「新建工程」「加仓库」「装 MA」「更新工具包」「导入衣服」「导入 unitypackage」，或者连不上 Unity、缺少 isuzu-unity-cli 时使用。
---

# 准备改模环境

这里负责开始改模之前的准备。工程的约定见 vrc-avatar，添加服装见 vrc-outfit，上传见 vrc-upload。只支持 Windows 和 PC 版形象。

## 引导没有经验的用户

先弄清楚用户有什么：想用的素体和服装是否已经准备好、以前有没有用过 Unity。然后告诉用户一共有哪些阶段，再从缺少的地方开始：

> 准备软件 → 新建工程 → 导入素体 → 穿上服装 → 检查并上传

- 能用命令完成的由 Agent 来做。需要用户操作时，每次只说一个步骤，写明点哪个按钮、完成后会看到什么，等用户确认后再继续。
- 第一次提到专用名词时，用一句话解释。例如：prefab 是保存在工程里的模型，variant 是它的一份改动记录，原模型不会被修改。
- 安装之前列出要装的软件、用途和大致占用的空间，用户同意后再安装。Unity 和工程至少需要 20 GB。
- 提醒用户确认服装支持自己的素体。

## 1. 检查现状

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "<skills>/vrc-setup/scripts/setup.ps1" check
powershell -NoProfile -ExecutionPolicy Bypass -File "<skills>/vrc-setup/scripts/setup.ps1" check -Project "<工程>"
```

只读，约 1 秒。`<skills>` 是这些 skill 所在的文件夹，例如 Claude Code 的 `~/.claude/skills`，或者 Codex、Cursor 等使用的 `~/.agents/skills`。运行命令时换成完整的绝对路径，不要写 `~`。列出缺少的软件、仓库和工具包，以及对应的安装命令。已经齐全的部分直接跳过。

## 2. 安装软件

| 软件 | 用途 | 安装 |
|---|---|---|
| Git | 提供 Git Bash，运行这些 skill 的脚本 | `winget install --exact --id Git.Git` |
| Python | 运行检查脚本 | `winget install --exact --id Python.Python.3.13` |
| Unity Hub | 安装和管理 Unity | `winget install --exact --id Unity.UnityHub` |
| ALCOM | 新建工程，管理工具包 | `winget install --exact --id anatawa12.ALCOM` |
| vrc-get | ALCOM 的命令行版本，由 Agent 使用 | `winget install --exact --id anatawa12.vrc-get` |
| isuzu-unity-cli | 由 Agent 操作 Unity | `winget install --exact --id IsuzuShiranui.IsuzuUnityCli` |

- 用户已经在用 VCC 时不需要换成 ALCOM，两者共用工程列表和仓库设置。
- 安装后找不到命令时，重新启动 Agent。
- 安装 isuzu-unity-cli 之后运行 `isuzu-unity-cli setup --agent <名称>`，它会安装 Agent 使用的说明。名称见 `isuzu-unity-cli setup --help`，例如 `claude-code`、`codex`。没有列出的 Agent 直接使用命令行，用法见 `isuzu-unity-cli --help`。

### 安装 Unity

VRChat 只接受指定的版本，目前是 `2022.3.22f1`。安装之前先在[官方页面](https://creators.vrchat.com/sdk/upgrade/current-unity-version/)确认，不要安装更新的版本。

1. 打开下面的链接，Unity Hub 会显示这个版本的安装界面。只做 PC 版时不需要勾选其他模块。

```powershell
Start-Process "unityhub://2022.3.22f1/887be4894c44"
```

2. Unity Hub 可能提示这个版本有安全问题或版本过旧，VRChat 官方说明可以忽略。

## 3. 添加仓库

仓库提供工具包的下载和更新。默认的仓库写在 [repos.txt](repos.txt)，已经添加的会自动跳过：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "<skills>/vrc-setup/scripts/setup.ps1" repos
```

运行之前先关闭 ALCOM 或 VCC，否则设置可能被它们覆盖。用户想自己操作时，在 ALCOM 的「软件包」→「存储库」→「导入存储库列表」里选择 `repos.txt`。

## 4. 新建工程

请用户在 ALCOM 里操作：「项目」→「新建项目」→ 模板选择「VRChat 虚拟形象」→ 填写名称和位置 →「创建」。

- 名称和路径只用英文、数字和下划线，不要放在 OneDrive 同步的文件夹里。
- 每个素体使用一个工程，文件不会混在一起，打开也更快。

然后安装默认的工具包，约 5 秒。清单写在 [packages.txt](packages.txt)，工程里已有的不会改动：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "<skills>/vrc-setup/scripts/setup.ps1" packages -Project "<工程>"
```

其他工具只在用到时安装。先告诉用户用途，同意后关闭 Unity，再运行 `vrc-get install -y -p "<工程>" <包名>`。下面这些工具的仓库已经包含在 `repos.txt` 里：

| 工具 | 什么时候用 | 包名 |
|---|---|---|
| Bone Weight Modifier | 用 vrc-outfit 的 `weights` 解决晃动时的穿模，或者用户想自己调整衣服跟随哪些骨骼 | `net.nekobako.bone-weight-modifier` |
| Blend Shape Modifier（fork） | 和上一个一起用于 `weights`，或者衣服已有的形态键不能直接使用，需要合并、反向，只保留一部分 | `io.github.grayarashiai.blend-shape-modifier` |

`weights` 需要 Blend Shape Modifier 的 `Transfer`。官方版还没有这个选项（[BlendShapeModifier#2](https://github.com/nekobako/BlendShapeModifier/pull/2)），所以安装 [GrayArashiAI/vpm](https://github.com/GrayArashiAI/vpm) 里的 fork。fork 和官方版 `net.nekobako.blend-shape-modifier` 不能同时安装，安装 fork 时会自动移除官方版，已经做好的组件可以继续使用。工程里有官方版时，先告诉用户会被替换。找不到这个包时，先按第 3 节添加仓库。

需要其他仓库时，先向用户说明来源，再执行 `vrc-get repo add <地址>`。

## 5. 打开 Unity

启动方法见 vrc-avatar 的「连接 Unity」。新工程第一次打开需要几分钟，等待期间不要重复启动。连接之后确认没有错误：

```bash
isuzu-unity-cli call console_read_logs --project <工程文件夹名> --type error --limit 10
```

连不上时按顺序检查：工程是否已经打开，`check -Project` 里 Unity MCP 是否已安装、版本是否一致，Unity 里是否有等待回答的对话框。

## 6. 导入素材

先检查，再导入。可以直接检查 zip，不需要解压：

```bash
S="<skills>/vrc-setup/scripts"; R="<skills>/vrc-outfit/scripts/run.sh"
X=$(cygpath -m "$LOCALAPPDATA/Temp/vrc-import")
python -I "$S/package.py" "<zip、unitypackage 或文件夹>" "<工程>" --extract "$X"
bash "$R" import "files=$X/<名称>.unitypackage"
```

`--extract` 只取出没有问题的 unitypackage，多个文件用 `|` 分隔。文件已经解压时，`files` 直接写原来的绝对路径。

| 检查结果 | 处理 |
|---|---|
| 和已经安装的工具包重复 | 不导入。商品经常附带旧版 lilToon，会和工具包里的版本冲突 |
| 会覆盖工程里其他位置的文件 | 不导入，先告诉用户哪些文件会被覆盖 |
| 工程里已有其中的文件 | 更新商品时属于正常情况。用户直接改过这些文件时，先备份 |
| 包含脚本 | 告诉用户，来源可信再导入 |
| 缺少脚本或着色器 | 确认缺少的工具包，先安装再导入 |

- 压缩包里有多个素体的版本时，只导入用户素体的版本。
- 文件较多时一次导入一件商品，出现问题时容易找到原因。

## 7. 建立 Base

素体导入之后，从原 prefab 新建 Base，以后的形象都以它为父级：

```bash
bash "$R" base "source=Assets/<店名>/<素体>/<素体>.prefab" "own=<自有目录名>" name=<素体>
```

- 会建立 vrc-avatar 里的文件夹和工作场景，并在 Base 上添加优化组件。`components=none` 表示不挂。
- `<自有目录名>` 用来存放用户自己的文件，名字由用户决定。
- 商品里有多个 prefab 时，选择带 VRC Avatar Descriptor 的版本；有 lilToon 版时选 lilToon 版。
- 构建后外观异常时，先在 Base 上停用 d4rkAvatarOptimizer 再比较，它对材质的改动最大。

完成后读取 vrc-outfit，继续添加服装。

## 更新

工具包更新后可能改变构建结果，所以由用户决定什么时候更新。更新之前关闭 Unity，并按 vrc-avatar 备份。

```bash
vrc-get outdated -p "<工程>"                        # 查看可以更新的工具包
vrc-get upgrade -y -p "<工程>" <包名>               # 更新一个，不写包名时更新全部
```

Unity MCP 的命令行和工程里的包需要保持同一个版本，两边一起更新：

```bash
winget upgrade --exact --id IsuzuShiranui.IsuzuUnityCli      # 不是用 winget 安装的，改用 isuzu-unity-cli upgrade
vrc-get upgrade -y -p "<工程>" jp.shiranui-isuzu.unity-mcp
isuzu-unity-cli doctor --fix                                 # 更新 Agent 使用的说明
```

更新之后打开 Unity，确认没有错误，再用 vrc-upload 的 `check` 检查一个形象。VRChat 更换 Unity 版本时，按官方的迁移说明操作，不要自己换版本打开工程。
