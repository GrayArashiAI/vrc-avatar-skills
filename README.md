# VRChat 改模 skill

**中文** | [日本語](README.ja.md) | [English](README.en.md)

让 AI Agent 帮你改 VRChat 模型：适配服装，制作开关和菜单图标，检查穿模，组合形象，最后检查并上传。

skill 是给 AI Agent 阅读的说明和脚本。这些 skill 适用于支持 [Agent Skills](https://agentskills.io) 的 Agent，例如 Claude Code、Codex、Cursor 和 Gemini CLI。没有用过 Unity 也可以开始，Agent 会从安装软件开始，一步一步带你操作。

<img src="images/cover.png" width="480" alt="封面示例">

用 `vrc-upload` 制作的封面。素体是 sep-neko-ya 的「エク」，服装和发型来自 PLUSONE 的「ミルフィ」。

## 安装

把下面这段话发给你的 Agent：

```text
帮我安装这些 VRChat 改模 skill：
https://github.com/GrayArashiAI/vrc-avatar-skills
先阅读仓库里的 INSTALL.md，再按照里面的步骤操作。
```

以后想更新时，把「安装」改成「更新」，再发一次。

<details>
<summary>自己安装</summary>

已经安装 Node.js 时，可以使用 [skills](https://github.com/vercel-labs/skills) 命令：

```bash
npx skills add GrayArashiAI/vrc-avatar-skills -g
```

也可以[下载 ZIP](https://github.com/GrayArashiAI/vrc-avatar-skills/archive/refs/heads/main.zip)，解压后把所有 `vrc-` 开头的文件夹复制到 Agent 的 skill 文件夹。Claude Code 使用 `~/.claude/skills/`，Codex、Cursor、Gemini CLI 等使用 `~/.agents/skills/`。

</details>

## 可以做什么

安装之后，直接说出想做的事：

| 你可以这样说 | Agent 会做什么 |
|---|---|
| 「我想改模，第一次弄，不知道怎么开始」 | 检查电脑上缺少什么，经过你同意后安装，再带你新建工程 |
| 「把这件衣服导入进来」 | 先检查压缩包，找出过时的工具包、脚本和会被覆盖的文件，再导入 |
| 「给这个素体加一套衣服」 | 处理内衣、脚型和体型，给鞋、袜子、包和外套制作开关，并拍摄菜单图标 |
| 「检查一下有没有穿模」 | 换几个姿势截图，标出皮肤穿出衣服的位置，再尝试修正 |
| 「这套衣服配哪个发型好看」 | 把几个发型放在同一张图里，由你选择 |
| 「上传前检查一下」 | 模拟构建，对比构建前后的颜色，列出错误和同步参数的用量 |
| 「帮我上传这个形象」 | 打开 SDK 面板并开始上传 |
| 「给这个形象做一张封面」 | 试拍几个姿势由你选择，加上背景和标题。已经上传的形象可以直接替换封面 |
| 「上次上传之后改了什么」 | 列出改动，以及需要重新上传的形象 |

## 特点

- **随时可以手工接着改**：改动保存为 prefab variant 和 Modular Avatar 组件，在 Unity 里能直接看到和调整。
- **不修改买来的文件**：更新商品时，不会丢失自己的改动。
- **先看效果再决定**：配色、发型和图标都有截图。改变配色和体型，或者删除文件之前，会先问你。
- **记住你的习惯**：你说过的偏好和分工保存在 `~/.vrc-skills/`，更新 skill 不会影响它们。
- **每次上传都有记录**：保存快照和简短的变更记录，需要时可以恢复到之前的版本，不需要懂 Git。

## 包含的 skill

| skill | 用途 |
|---|---|
| [`vrc-setup`](vrc-setup/SKILL.md) | 安装软件，新建工程，安装和更新工具包，导入素材 |
| [`vrc-avatar`](vrc-avatar/SKILL.md) | 工程的文件夹结构、命名和修改规则，检查工程有没有错误 |
| [`vrc-outfit`](vrc-outfit/SKILL.md) | 适配服装和发型，制作开关和菜单图标，检查穿模，组合形象 |
| [`vrc-upload`](vrc-upload/SKILL.md) | 上传前检查，上传，管理蓝图 ID，制作封面，保存快照和变更记录 |

它们会互相调用，需要一起安装。

## 使用前需要了解

- 支持 Windows 10 和 11，Unity 2022.3.22f1，PC 版形象。没有适配 Quest 和 iOS 版形象，也没有适配 macOS 和 Linux。
- 目前只在 Claude Code 里实际使用过。其他 Agent 需要能运行命令，并且能查看图片。
- 服装流程以 Modular Avatar 和 lilToon 为准。使用 VRCFury 或其他着色器的商品可以导入，但检查结果可能不完整。
- 穿模检查只覆盖有限的姿势和角度，不包含动作、物理和游戏内的光照。上传后仍然需要在游戏里确认。
- Agent 通过 [Unity MCP](https://github.com/isuzu-shiranui/UnityMCP) 在你的 Unity 里运行 C# 代码。重要的工程请先自己备份一份。

## 常见问题

**已经改到一半的工程可以用吗？**

可以。Agent 会沿用工程原来的结构，只有你要求时才会移动文件。

**它会自己上传形象吗？**

不会。只有你明确要求上传某个形象时才会开始。首次上传的形象默认只有自己能使用。

**遇到问题怎么办？**

先把错误信息或截图发给 Agent。仍然没有解决时，在 [Issues](https://github.com/GrayArashiAI/vrc-avatar-skills/issues) 里说明做了什么、看到了什么，并去掉截图和日志里的个人信息。

## 使用的工具

这些 skill 使用了下面的工具，感谢它们的作者。默认安装的工具包写在 [packages.txt](vrc-setup/packages.txt)，可以自己增减。

- [ALCOM 和 vrc-get](https://github.com/vrc-get/vrc-get)
- [Modular Avatar 和 NDMF](https://modular-avatar.nadena.dev/)
- [lilToon](https://github.com/lilxyzw/lilToon)
- [AAO: Avatar Optimizer](https://github.com/anatawa12/AvatarOptimizer)、[Continuous Avatar Uploader](https://github.com/anatawa12/ContinuousAvatarUploader)
- [d4rkAvatarOptimizer](https://github.com/d4rkc0d3r/d4rkAvatarOptimizer)
- [Avatar Compressor](https://vpm.limitex.dev/)
- [Gesture Manager](https://github.com/BlackStartx/VRC-Gesture-Manager)
- [Unity MCP](https://github.com/isuzu-shiranui/UnityMCP)
- [Bone Weight Modifier](https://github.com/nekobako/BoneWeightModifier)、[Blend Shape Modifier](https://github.com/nekobako/BlendShapeModifier)、[Mask Texture Editor](https://github.com/nekobako/MaskTextureEditor)（需要时安装）

## 许可证

[MIT](LICENSE)。许可证只适用于这个仓库里的文件，不包含上面的工具，也不包含你购买的素体和服装，以及示例图里的素体和服装。

这是个人项目，和 VRChat Inc. 没有关联。
