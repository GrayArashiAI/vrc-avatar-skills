---
name: vrc-upload
description: VRChat 改模工程上传前后的固定步骤：列出哪些形象需要重新上传、模拟构建并截图检查颜色和错误、用 SDK 面板上传、管理蓝图 ID（blueprintId）、制作和替换封面（缩略图）、上传后保存快照并写变更记录。不使用 git。用户说「要上传了」「怎么上传」「帮我上传」「加到上传清单」「蓝图 ID」「做个封面」「换封面」「上传前检查一下」「上传好了」「哪些要重新上传」「上次之后改了什么」「记录一下」「恢复到之前的版本」时使用。
---

# 上传前后的步骤

Agent 在上传前检查和准备，在上传后记录。

```bash
U="<skills>/vrc-upload/scripts/upload.py"
P="<工程>"
```

`upload.py` 不修改工程里的任何文件，也不使用 git。以下命令在 Git Bash 里运行。`<skills>` 是这些 skill 所在的文件夹，例如 Claude Code 的 `~/.claude/skills`，或者 Codex、Cursor 等使用的 `~/.agents/skills`。运行命令时换成完整的绝对路径，不要写 `~`。用户偏好见 `~/.vrc-skills/notes.md`（如果存在），配置方法见 vrc-avatar 的「本机配置」。

## 上传前

### 1. 查看需要重新上传的形象

```bash
python "$U" status "$P"
```

约 2 秒，不需要打开 Unity。Unity 打开时，变化里会显示物体名和形态键名。结果分为：

- **需要重新上传**：形象用到的资产在上次上传之后有变化，并列出改了什么。
- **和线上一致**：不用处理。
- **没有上传记录**：第一次使用时，或者有意不上传的形象。不当作问题汇报。

插件版本号、包围盒这类自动写入的变化已经过滤。工具包更新单独显示，不会要求重新上传。

### 2. 检查

```bash
python "$U" check "$P"                      # 只检查需要重新上传的形象
python "$U" check "$P" <形象> <形象>       # 检查指定的形象
python "$U" check "$P" --all                # 检查 Uploader 清单里的全部形象
python "<skills>/vrc-avatar/scripts/audit.py" "$P"
```

`check` 需要 Unity 已经打开并且没有在 play，每个形象约 7 秒。超过 6 个形象时分成几次运行。有问题时退出码为 1。

打开每个形象的图片查看。上排使用编辑时的材质，下排使用构建后的材质，从左到右是正面、背面、上半身和腿部。两排应该一致。

服装的部件、形态键或开关有变化时，再用 vrc-outfit 的 `fit` 检查穿模。

| 结果 | 处理 |
|---|---|
| 构建后颜色和编辑时不同 | 按 vrc-outfit 的「颜色变化」一节检查材质 |
| 构建错误，会阻止上传 | 根据括号里的物体路径查找原因 |
| 脚本丢失 | 查找缺少的工具包，安装之前先问用户 |
| 同步参数超过上限 | 列出占用最多的 gimmick，由用户决定去掉哪个 |
| 警告 | 只在图片里看到异常时才处理 |

检查不包含 d4rkAvatarOptimizer、贴图压缩、动作、物理和游戏内的光照。

### 3. 告诉用户

先说能不能上传，再列出需要重新上传的形象，以及每个形象改了什么。没有问题的形象不用逐个说明。

## 上传

一个形象使用 SDK 面板上传，这是默认的方式。一次上传多个形象时，可以使用 Continuous Avatar Uploader。

只有用户明确要求上传指定的形象时，Agent 才可以启动上传，并且只上传用户指定的形象；其他情况只做准备，由用户在窗口里自行操作。

### 使用 SDK 面板

```bash
RUN="<skills>/vrc-outfit/scripts/run.sh"
A="Assets/<自有目录>/<素体>/Avatars/<素体>_<形象>.prefab"
bash "$RUN" publish step=open "avatar=$A"     # 把形象放进临时场景，打开面板并选中，不会上传
bash "$RUN" publish step=start "avatar=$A"    # 开始上传
bash "$RUN" publish step=state                # 查看进度和需要用户操作的内容
bash "$RUN" publish step=close                # 确认蓝图 ID 已经写回，关闭临时场景
```

1. 运行 `open`，确认 `selected` 是要上传的形象，并记下 `online` 里的版本号。
2. 首次上传时，请用户在面板里填写名字，并用「Select Image」或「Capture In Scene」设置缩略图。服装文件夹里有 `Cover.png` 时选择它。新形象默认是 Private，只有自己能使用。更新已有的形象时不用重新填写，名字和缩略图会保留。
3. 运行 `start` 开始上传。
4. 在后台等待，直到 `busy` 变成 `false`：

   ```bash
   until bash "$RUN" publish step=state | grep -q '"busy": false'; do sleep 5; done
   ```

5. `result` 显示上传成功，并且 `online` 的版本号增加了，才算上传成功。失败时根据 `result` 里的原因处理，再查看 Console 和面板里的红色错误。
6. 运行 `close`，关闭并删除临时场景文件 `Assets/vrc-publish-temp.unity`。然后按「上传后」一节记录。

- 构建和上传一共需要一到两分钟。构建期间 Unity 没有响应，`state` 会等到构建结束才返回。
- 不确定状态时先用 `state` 查看，不要重复运行 `start`。
- 用户自己在没有保存过的场景里上传时，SDK 会弹出「Save Scene」窗口。选择取消也会继续构建和上传。
- 上传之后，用户打开的场景可能显示有未保存的改动，这通常是构建过程造成的，场景内容没有变化。不要替用户保存。
- 面板里的「Auto Fix」会修改工程，先告诉用户它要改什么，用户同意后再点击。
- 性能等级 Very Poor 只是提示，不会阻止上传。
- 不能上传时，查看面板里的红色错误。

### 蓝图 ID

蓝图 ID（`blueprintId`，以 `avtr_` 开头）决定上传到 VRChat 上的哪个形象，由 Agent 管理，保存在 `Avatars/` 的 prefab 里。

SDK 首次上传时，只把新的 ID 写在场景里的物体上。没有写回 prefab 时，下次上传会变成另一个新形象。用 `publish.cs` 打开的形象在上传成功后自动写回。用户自己在场景里上传时，运行下面的命令检查并写回：

```bash
bash "$RUN" publish step=ids "folder=Assets/<自有目录>/<素体>/Avatars"                # 加上 online=true 时显示 VRChat 上的名字、版本和更新时间
bash "$RUN" publish step=ids "avatar=$A" id=avtr_xxxx    # 写入指定的 ID
bash "$RUN" publish step=ids "avatar=$A" id=clear        # 清空，原来的 ID 显示在结果里
```

不打开场景时，`audit.py` 也会列出只保存在场景里的 ID，再用第二条命令写入。

| 情况 | 处理 |
|---|---|
| prefab 里没有，场景里有 | 自动写回 |
| 场景和 prefab 里的不同 | 不覆盖，由用户选择 |
| 多个形象使用同一个 ID | 通常是复制 prefab 造成的，继续上传会互相覆盖。用 `online=true` 查看这个 ID 在 VRChat 上的名字，确认它属于哪个形象，再清空另一个 |
| ID 在 Base、服装或发型上 | 清空，否则所有形象都会继承它 |
| ID 丢失，VRChat 上还有这个形象 | 请用户在 SDK 面板的「Content Manager」页找到这个形象，点击「Copy ID」，再写入 |

需要重新上传成一个新形象时才清空 ID，清空之前先问用户。

### 一次上传多个形象

把形象加入清单，并打开 Continuous Avatar Uploader 的窗口。`add` 写这次要上传的形象，窗口里只列出它们，已经在清单里的不会重复添加。不写 `add` 时列出整个清单：

```bash
bash "$RUN" uploader "list=Assets/<自有目录>/<素体>/Avatars/Uploader_<素体>.asset" "add=<形象一的路径>|<形象二的路径>"
bash "$RUN" uploader "list=Assets/<自有目录>/<素体>/Avatars/Uploader_<素体>.asset" "add=<形象一的路径>|<形象二的路径>" start=true
```

1. 先不带 `start=true` 运行，确认 `ready` 显示「可以上传」，没有未处理的提示，并且 `window` 里正好是这次要上传的形象。有问题时按提示处理，然后重新运行。
2. 加上 `start=true` 开始上传。
3. 在后台等待结束，结果会列出成功和失败的形象：

   ```bash
   python "$U" wait "$P"
   ```

4. 用 `publish step=ids online=true` 确认每个形象的版本号增加了，再按「上传后」一节记录。

- 每个形象需要一到两分钟，由上传窗口依次处理。期间 Unity 会切换到临时场景，不要让用户或脚本在里面操作，结束后会自动打开原来的场景。
- 开始上传时，打开的场景如果有未保存的改动，会被直接保存。`ready` 会提示这种情况，先让用户决定是否保留。
- 一个形象失败时默认继续上传下一个，原因显示在窗口下方。全部结束后弹出「Finished Uploading Avatars!」时，`wait` 会自动点击「OK」并恢复原来的场景；如果弹窗没有被自动关闭，先用 `isuzu-unity-cli call editor_dialog_list --project <工程文件夹名>` 确认是这个提示，再运行 `isuzu-unity-cli call editor_dialog_press --project <工程文件夹名> --button OK --confirm true`。
- 首次上传的形象也可以用这种方式。蓝图 ID 会自动写回 prefab，名字使用 prefab 的名字，缩略图自动拍摄，上传之后可以在 SDK 面板的「Builder」页修改并保存。

## 封面

用户要求做封面或换封面时，先读取 [cover.md](cover.md)。它包含选姿势、拍摄、合成背景和标题，以及不重新上传形象、只替换线上封面的方法。

## 上传后

上传结束后（或用户说上传好了之后）运行：

```bash
python "$U" save "$P" --dry      # 只显示将要记录哪些形象
python "$U" save "$P" --note "新增 <形象>：搭配 <发型>，发饰改为粉色" "<服装>：添加鞋和外套的开关"
```

- 通过 Continuous Avatar Uploader 上传的形象从 Unity 日志里自动识别，失败的不会记录。
- 用 `publish.cs` 打开并上传的形象也会自动识别。
- 用户自己通过 SDK 面板上传的形象在日志里只有构建记录，脚本会停下来。用 `publish` 的 `step=ids online=true` 查看更新时间，晚于上次记录并且晚于最后一次改动时，加上 `--uploaded <形象>`；没有上传时加上 `--skip`。
- 日志只保留最近两次启动 Unity 的内容。更早的上传需要用 `--uploaded` 指定。
- 出现「上传之后又保存过」时告诉用户，线上可能不包含这些改动。

### 怎么写 --note

写之前先运行 `status`，根据变化来写。记录要简短：

- 每个形象、服装或发型一条，写成「对象：结果」。必要时加上原因，例如「移除翅膀，因为和尾巴穿模」。
- 只写用户能在游戏里或 Unity 里看出来的变化。不写属性名、数值、检查过程和文件路径。
- 影响全部形象的改动只写一条。

## 记录保存在哪里

```
<工程的上级目录>\_Backup\<工程名>\
  变更记录.md      最新的在最上面，用户可以直接修改
  快照\<时间>\     自有目录、用到的原材质、工具包版本，保持原来的目录结构
  state.json       每个形象上次上传时的状态，不要手动修改
```

第一份快照是完整复制，之后只有改过的文件占用空间。没有变化的文件在各份快照之间共用磁盘空间，因此不要直接编辑快照里的文件，先复制出来。

快照和工程在同一块硬盘上，不能防止硬盘损坏。删除旧快照之前先问用户；`state.json` 仍在使用的快照不能删除。

## 恢复到之前的版本

先问用户要恢复哪些文件，并备份现在的版本，方法见 vrc-avatar。然后从快照复制回去，`.meta` 一起复制：

```bash
S="<记录位置>/<工程名>/快照/<时间>"; F="Assets/<自有目录>/<素体>/Outfits/<服装>/<服装>.prefab"
cp -p "$S/$F" "$S/$F.meta" "$(dirname "$P/$F")/"
```

快照之后移动过文件时，复制到现在的位置，`.meta` 里的 GUID 不变，引用仍然有效。用户在 Unity 里正在编辑同一个 prefab 时，先请用户保存或关闭。复制之后 Unity 会自动重新导入。
