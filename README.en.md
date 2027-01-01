# VRChat avatar skills

[中文](README.md) | [日本語](README.ja.md) | **English**

These skills let an AI agent help you customize VRChat avatars. The agent can fit outfits, build toggles and menu icons, check for clipping, combine outfits and hairstyles into finished avatars, and check and upload the result.

A skill is a set of instructions and scripts that an AI agent reads. These skills work with agents that support [Agent Skills](https://agentskills.io), such as Claude Code, Codex, Cursor, and Gemini CLI. You can start without any Unity experience. The agent guides you step by step, beginning with the software you need to install.

<img src="images/cover.png" width="480" alt="Example thumbnail">

A thumbnail made with `vrc-upload`. The avatar is "エク" (Eku) by sep-neko-ya. The outfit and hairstyle are from "ミルフィ" (Milfy) by PLUSONE.

## Installation

Send this message to your agent:

```text
Install these VRChat avatar skills for me:
https://github.com/GrayArashiAI/vrc-avatar-skills
Read INSTALL.md in the repository first, then follow its steps.
```

To update later, change "Install" to "Update" and send the message again.

<details>
<summary>Install them yourself</summary>

If you have Node.js, you can use the [skills](https://github.com/vercel-labs/skills) command:

```bash
npx skills add GrayArashiAI/vrc-avatar-skills -g
```

You can also [download the ZIP](https://github.com/GrayArashiAI/vrc-avatar-skills/archive/refs/heads/main.zip), extract it, and copy every folder whose name starts with `vrc-` into your agent's skill folder. Claude Code uses `~/.claude/skills/`. Codex, Cursor, Gemini CLI, and others use `~/.agents/skills/`.

</details>

## What you can ask for

After installation, tell the agent what you want to do:

| You say | What the agent does |
|---|---|
| "I want to customize an avatar, but I've never done it and don't know where to start" | Checks what software is missing, installs it after you agree, and guides you through creating a project |
| "Import this outfit" | Checks the package for outdated tools, scripts, and files that would be overwritten, then imports it |
| "Put this outfit on my avatar" | Adjusts underwear, foot shape, and body shape, adds toggles for shoes, socks, bags, and jackets, and takes pictures for the menu icons |
| "Check for clipping" | Takes pictures in several poses, marks where skin shows through the clothes, and tries to fix it |
| "Which hairstyle goes with this outfit?" | Shows several hairstyles in one picture so you can choose |
| "Check it before I upload" | Runs a test build, compares colors before and after the build, and lists errors and synced parameter usage |
| "Upload this avatar" | Opens the SDK panel and starts the upload |
| "Make a thumbnail for this avatar" | Tries several poses for you to choose from, then adds a background and a title. For an avatar you have already uploaded, it can replace just the thumbnail |
| "What changed since the last upload?" | Lists the changes and the avatars that need to be uploaded again |

## Features

- **You can always continue by hand.** Changes are saved as prefab variants and Modular Avatar components, so you can see and adjust them in Unity.
- **Files you bought are never modified.** You keep your changes when you update a product.
- **You see the result before you decide.** The agent shows pictures of colors, hairstyles, and icons. It asks before it changes colors or body shape, and before it deletes files.
- **Your preferences are remembered.** They are stored in `~/.vrc-skills/`, and updating the skills does not affect them.
- **Every upload is recorded.** The agent saves a snapshot and a short change log, so you can go back to an earlier version. You don't need to know Git.

## Included skills

| Skill | Purpose |
|---|---|
| [`vrc-setup`](vrc-setup/SKILL.md) | Install software, create projects, install and update packages, import assets |
| [`vrc-avatar`](vrc-avatar/SKILL.md) | Folder structure, naming, and editing rules, and a check for project errors |
| [`vrc-outfit`](vrc-outfit/SKILL.md) | Fit outfits and hairstyles, build toggles and menu icons, check for clipping, combine them into finished avatars |
| [`vrc-upload`](vrc-upload/SKILL.md) | Check before uploading, upload, manage blueprint IDs, make thumbnails, save snapshots and change logs |

The skills call each other, so install all of them together.

## Before you start

- The skills and the script output are written in Chinese. You can talk to your agent in English and ask it to explain the results in English.
- Supported: Windows 10 and 11, Unity 2022.3.22f1, and PC avatars. Quest avatars, iOS avatars, macOS, and Linux are not supported.
- So far, the skills have only been used in practice with Claude Code. Other agents must be able to run commands and view images.
- The outfit workflow is built around Modular Avatar and lilToon. You can import products that use VRCFury or other shaders, but the check results may be incomplete.
- The clipping check covers a limited number of poses and angles. It does not include animations, physics, or in-game lighting. Check the avatar in VRChat after uploading.
- The agent runs C# code in your Unity Editor through [Unity MCP](https://github.com/isuzu-shiranui/UnityMCP). Back up important projects yourself first.

## FAQ

**Can I use this with a project I've already started?**

Yes. The agent follows your existing folder structure and moves files only when you ask.

**Will it upload avatars on its own?**

No. An upload starts only when you ask for a specific avatar. By default, only you can use a newly uploaded avatar.

**What if something goes wrong?**

Send the error message or a screenshot to your agent first. If that doesn't solve it, open an [issue](https://github.com/GrayArashiAI/vrc-avatar-skills/issues) and describe what you did and what you saw. Remove personal information from screenshots and logs before posting.

## Tools used

These skills rely on the following tools. Thank you to their authors. The packages installed by default are listed in [packages.txt](vrc-setup/packages.txt), and you can change the list.

- [ALCOM and vrc-get](https://github.com/vrc-get/vrc-get)
- [Modular Avatar and NDMF](https://modular-avatar.nadena.dev/)
- [lilToon](https://github.com/lilxyzw/lilToon)
- [AAO: Avatar Optimizer](https://github.com/anatawa12/AvatarOptimizer), [Continuous Avatar Uploader](https://github.com/anatawa12/ContinuousAvatarUploader)
- [d4rkAvatarOptimizer](https://github.com/d4rkc0d3r/d4rkAvatarOptimizer)
- [Avatar Compressor](https://vpm.limitex.dev/)
- [Gesture Manager](https://github.com/BlackStartx/VRC-Gesture-Manager)
- [Unity MCP](https://github.com/isuzu-shiranui/UnityMCP)
- [Bone Weight Modifier](https://github.com/nekobako/BoneWeightModifier), [Blend Shape Modifier](https://github.com/nekobako/BlendShapeModifier) (installed only when needed; the latter uses a [fork](https://github.com/GrayArashiAI/vpm) with an added feature)

## License

[MIT](LICENSE). The license covers only the files in this repository. It does not cover the tools above or the avatars and outfits you buy, including those shown in the example image.

This is a personal project and is not affiliated with VRChat Inc.
