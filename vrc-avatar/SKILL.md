---
name: vrc-avatar
description: 维护 VRChat 改模工程（Unity 加 Modular Avatar）时的约定：文件放在哪一层、组件挂在哪、怎么命名、哪些事需要先问用户、怎么连接 Unity，并附带离线检查脚本。在这类工程里整理、检查、排查，或修改 prefab、材质、菜单、gimmick、上传清单之前读取。还没有工程或缺少工具时，先读取 vrc-setup；新增服装、发型或组合形象时，再读取 vrc-outfit；上传前检查和上传后记录时，读取 vrc-upload。
---

# VRChat 改模约定

用户随时可能自己在 Unity 里接着改，所以 Agent 的产出要和工程的结构一致，并且容易手工修改。

先读取 `~/.vrc-skills/notes.md`（如果存在），里面是这台电脑上的工程位置、分工、用户偏好和已知的例外，优先于本文。本文与工程现状不一致时，以工程现状为准，并告诉用户哪里不一致。

工程里的旧内容可能只是因为手工做太麻烦才没有完善，例如没有菜单图标、没有检查姿势穿模。新做的内容按 vrc-outfit 的标准完成，旧内容只在用户要求时补做。

## 分工

哪些事由 Agent 做，由用户决定，写在本机说明的「分工」里。没有写到的事按下表处理。用户回答过一次的，记到本机说明里，以后不再重复问。

| 事情 | 没有说明时 | 交给 Agent 时怎么做 |
|---|---|---|
| 新建 variant、适配、菜单、图标、组合形象、检查穿模 | 直接做 | 见 vrc-outfit |
| 明显的错误，例如引用丢失、菜单名写错 | 直接修正，并说明改了什么 | 先备份 |
| 配色、发型搭配 | 给出两三个候选和截图，由用户选 | 把材质复制到服装的 `Materials/` 再调整，用 `preview` 比较 |
| 体型 | 先问用户 | 影响全部形象时改 Base 的形态键，只影响一套服装时用 MA Shape Changer |
| PhysBone 手感 | 先问用户想要的效果 | 在自有 variant 上改，一次只改一两个参数，然后请用户在 Gesture Manager 里拖动试用 |
| 更新工具包 | 由用户决定时间 | 见 vrc-setup 的「更新」 |
| 删除资产 | 列出清单，用户同意后再删 | 用 `audit.py` 确认没有被使用，再用 `AssetDatabase.MoveAssetToTrash` 移到回收站 |
| 上传 | 用户明确要求上传某个形象时才上传 | 见 vrc-upload 的「上传」 |
| 封面 | 用户要求时才做，给出几个姿势由用户选。替换线上的封面需要用户同意 | 见 vrc-upload 的「封面」 |
| 蓝图 ID | 自动检查并写回 prefab，有冲突时问用户 | 见 vrc-upload 的「蓝图 ID」 |
| 上传清单 | 新形象交付时询问 | 见 vrc-upload 的「一次上传多个形象」 |

## 修改规则

- 不修改原文件，也就是 `Assets/<店名>/` 和 `Packages/` 里的文件。更新商品时它们会被覆盖。需要改材质或动画时，复制到自有目录再改。
- 不覆盖用户已经设置的值。认为某个值有问题时，写进交付说明。
- 通过 Unity 修改、移动和改名，不直接编辑 YAML 文本，也不在资源管理器里移动文件。
- 不保存用户打开的场景。
- 修改已有文件之前先备份到工程外面：

```bash
cd "<工程>/Assets/<自有目录>"
B="<工程的上级目录>/_Backup/<工程名>_$(date +%Y%m%d_%H%M)"; mkdir -p "$B"
cp -p --parents "<素体>/Outfits/<服装>/<服装>.prefab" -t "$B"
```

## 分层

```
Assets/<店名>/                     原文件，保持导入时的样子
Assets/<自有目录>/
  <素体>/
    <素体>.unity                   工作场景：放 Base，再放上正在制作的服装和发型
    Base/                          所有形象共用的内容
      <素体>_Base.prefab           素体原 prefab 的 variant
      Materials/                   素体的材质、贴图和 PSD
      Animations/                  FX 等控制器和动画
      Menus/                       菜单
    Outfits/<服装>/                一套服装一个文件夹
      <服装>.prefab                服装原 prefab 的 variant
      Materials/  Textures/  Icons/
      Cover.png                    上传用的封面
    Hair/<发型>/<发型>.prefab      发型原 prefab 的 variant，材质放在同一文件夹
    Avatars/                       用来上传的成品
      <素体>_<形象>.prefab         Base 的 variant，加 1 个发型和 1 套服装
      Uploader_<素体>.asset        Continuous Avatar Uploader 的清单
  Shared/<名称>/                   多个素体共用的 gimmick 和配件
```

只在需要时建立子文件夹。只有一两个材质时，可以直接和 prefab 放在一起。

按影响范围决定改在哪一层：

| 影响范围 | 位置 | 例子 |
|---|---|---|
| 所有形象 | Base | 优化组件、表情、公共菜单和 gimmick、素体材质 |
| 一套服装或一个发型 | 对应的 `Outfits` / `Hair` variant | 适配组件、部件开关、配色 |
| 只在某个组合里出现 | `Avatars` | 服装与公共 gimmick 冲突时，在这一层替换 gimmick；`weights` 添加的 `Shapes_<部件>`，因为它同时引用身体和衣服 |

- `Avatars` 除了组合、`blueprintId` 和上表里的内容，不放其他修改。改在这一层的内容无法被其他形象使用。
- 只有一套服装使用的 gimmick 放在这套服装的文件夹里。有第二个素体使用时，再移到 `Shared/`。
- 同一套服装的不同配色，以 `<服装>.prefab` 为父级新建 variant，放在同一个文件夹。适配只需要做一次。
- 旧工程可能使用 `Prefab`、`Costume`、`HairStyle`、`Upload` 这些文件夹名，脚本同样支持。工程没有使用这种分层时，沿用它自己的结构。用户要求迁移时才移动文件。

## 命名

让用户只看名字就能找到内容，并且名字之间能对应起来。

| 对象 | 写法 | 例子 |
|---|---|---|
| 服装、发型 | 商品名，去掉素体后缀。文件夹、文件和根物体同名 | `Outfit_Avatar` → `Outfit` |
| 不同配色 | `<服装>_<配色>` | `Outfit_Black` |
| 形象 | `<素体>_<服装>`，同一套服装有多个形象时再加区别 | `<素体>_Outfit_ShortHair` |
| 材质、贴图 | 复制来的保留原名；新做的写成 `<部位>_<配色或用途>` | `Skirt_Black` |
| 菜单根 | 与服装同名 | |
| 菜单项 | 用部件命名，语言跟随工程里已有的菜单 | `Shoes`，不写 `Shoes OFF` |

- 形象在游戏里显示的名字在上传时设置，和文件名没有关系，可以随时改。
- 文件名不使用 `| = ,`，脚本用它们分隔参数。
- 不修改用户已经起好的名字。复制其他服装的菜单之后，记得修改菜单根的名字。
- 往原有菜单里添加内容时，跟随它的语言和格式。

## 检查

离线运行，不需要打开 Unity，约 3 秒。`<skills>` 是这些 skill 所在的文件夹，例如 Claude Code 的 `~/.claude/skills`，或者 Codex、Cursor 等使用的 `~/.agents/skills`。运行命令时换成完整的绝对路径，不要写 `~`。

```bash
python "<skills>/vrc-avatar/scripts/audit.py" "<工程>"
python "<skills>/vrc-avatar/scripts/audit.py" "<工程>" --tree   # 附带每个 prefab 的来源、组件和菜单
```

- 「错误」可以直接修正，先备份。
- 「确认」需要问用户，本机说明里已经写明的例外除外。
- 「信息」只在用户问到时说明，不当作问题汇报。材质引用的贴图不在工程里，多数是原材质自带的缺失，不影响显示。

脚本只检查结构。穿模用 vrc-outfit 的 `fit` 检查，配色等效果用 `preview` 截图查看。

## 连接 Unity

使用 `isuzu-unity-cli`，具体命令见同名 skill，没有这个 skill 时见 `isuzu-unity-cli --help`。没有安装，或者工程里没有 Unity MCP 时，按 vrc-setup 安装。工程没有打开时，先征得用户同意，再通过资源管理器启动：

```bash
P="<工程>"; UNITY='C:\Program Files\Unity\Hub\Editor\<版本>\Editor\Unity.exe'
L="$P/Temp/UnityLockfile"; C="$TEMP/open_unity.cmd"
if [ -e "$L" ] && ! { : >> "$L"; } 2>/dev/null; then echo "工程已经打开，不要重复启动"; else
  printf '@chcp 65001 >nul\r\n@start "" "%s" -projectPath "%s"\r\n' "$UNITY" "$(cygpath -w "$P")" > "$C"
  explorer.exe "$(cygpath -w "$C")"   # 退出码始终为 1，可以忽略
fi
```

- 版本见 `ProjectSettings/ProjectVersion.txt`。
- 不要直接运行 `Unity.exe`，也不要用后台任务启动。这样启动的 Unity 会随会话一起被关闭，用户没有保存的场景会丢失。
- Unity 上次异常退出时，启动之前先把 `<工程>/Temp/__Backupscenes/` 复制到工程外面。里面是场景的自动备份，启动时会被清空。

然后等待编辑器就绪，通常不到 1 分钟：

```bash
isuzu-unity-cli wait --project <工程文件夹名> --timeout 540
```

用 `execute_code` 执行自己写的 C# 时，它会占用 Unity 的主线程，写错的循环会让用户的 Unity 一直没有响应：

- 每个循环都要有次数上限。耗时的脚本要限制总时间，vrc-outfit 的脚本可以在循环里调用 `stage.cs` 的 `guard()`，超过 3 分钟会报错退出。
- 反复更新小数直到不再变化的循环要留出误差，例如变化小于 `1e-6f` 时停止，否则可能因为舍入误差而一直循环。
- Unity 没有响应时先等待几分钟，不要附加调试器。确认无法恢复后，备份场景文件和 `<工程>/Temp/__Backupscenes/`，告诉用户没有保存的修改会丢失，同意后再强制关闭并重新打开。

命令行和工程里的 Unity MCP 版本需要一致。命令提示有新版本，或者 `isuzu-unity-cli doctor` 显示版本不一致时，告诉用户，同意后按 vrc-setup 的「更新」一起更新。

## 本机配置

个人内容放在 `~/.vrc-skills/`，不写进 skill。用户说出新的偏好或例外时，写到这里：

- `notes.md`：工程位置、分工、用户偏好、有意为之不用汇报的地方。
- `bases/<素体>.md`：素体的部件名、形态键默认值和 Base 上的组件。适配服装或排查问题时读取，没有时用 vrc-outfit 的 `inspect` 查看。
- `config.json`：脚本读取的设置，都可以省略。

```json
{
  "own": ["<自有目录名>"],
  "records": "<上传记录的保存位置>",
  "base_components": ["<Base 上必须有的组件>"]
}
```
