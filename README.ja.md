# VRChat アバター改変 skill

[中文](README.md) | **日本語** | [English](README.en.md)

AI エージェントが VRChat アバターの改変を手伝います。衣装の適用、オンオフの切り替えとメニューアイコンの作成、貫通の確認、衣装と髪型の組み合わせ、アップロード前の確認とアップロードに対応しています。

skill は、AI エージェントが読む手順書とスクリプトです。Claude Code、Codex、Cursor、Gemini CLI など、[Agent Skills](https://agentskills.io) に対応したエージェントで使えます。Unity を使ったことがなくても始められます。必要なソフトのインストールから、エージェントが順番に案内します。

<img src="images/cover.png" width="480" alt="サムネイルの例">

`vrc-upload` で作ったサムネイルです。素体は sep-neko-ya の「エク」、衣装と髪型は PLUSONE の「ミルフィ」のものです。

## インストール

次の文章をエージェントに送ってください。

```text
この VRChat アバター改変 skill をインストールしてください。
https://github.com/GrayArashiAI/vrc-avatar-skills
先にリポジトリの INSTALL.md を読み、その手順に従ってください。
```

更新するときは、「インストール」を「更新」に変えて、もう一度送ってください。

<details>
<summary>自分でインストールする</summary>

Node.js がインストールされている場合は、[skills](https://github.com/vercel-labs/skills) コマンドを使えます。

```bash
npx skills add GrayArashiAI/vrc-avatar-skills -g
```

または、[ZIP をダウンロード](https://github.com/GrayArashiAI/vrc-avatar-skills/archive/refs/heads/main.zip)して展開し、名前が `vrc-` で始まるフォルダーをすべて、エージェントの skill フォルダーにコピーしてください。Claude Code は `~/.claude/skills/`、Codex、Cursor、Gemini CLI などは `~/.agents/skills/` を使います。

</details>

## できること

インストールしたら、やりたいことをそのまま伝えてください。

| 伝え方の例 | エージェントがすること |
|---|---|
| 「アバター改変をしたいけど、初めてで何から始めればいいか分からない」 | 足りないソフトを調べ、同意を得てからインストールし、プロジェクトの作成まで案内します |
| 「この衣装をインポートして」 | 先に中身を調べ、古いパッケージ、スクリプト、上書きされるファイルがないか確認してからインポートします |
| 「この素体に衣装を着せて」 | 下着、足の形、体型を調整し、靴、靴下、バッグ、上着の切り替えを作り、メニューアイコンを撮影します |
| 「貫通がないか確認して」 | いくつかのポーズで撮影し、肌が衣装からはみ出した場所に印を付けて、修正を試みます |
| 「この衣装に合う髪型はどれ？」 | 複数の髪型を 1 枚の画像に並べます。どれにするかは自分で選べます |
| 「アップロード前に確認して」 | ビルドを試し、ビルド前後の色を比べ、エラーと同期パラメーターの使用量を表示します |
| 「このアバターをアップロードして」 | SDK のパネルを開いてアップロードを始めます |
| 「このアバターのサムネイルを作って」 | いくつかのポーズを試し撮りし、選んだものに背景とタイトルを付けます。アップロード済みのアバターは、サムネイルだけを差し替えられます |
| 「前回のアップロードから何が変わった？」 | 変更点と、アップロードし直す必要があるアバターを表示します |

## 特長

- **いつでも手作業で続けられます**：変更は Prefab Variant と Modular Avatar のコンポーネントとして保存されるので、Unity でそのまま確認、調整できます。
- **購入したファイルは変更しません**：商品を更新しても、自分の変更は失われません。
- **見てから決められます**：配色、髪型、アイコンは画像で確認できます。配色や体型を変える前と、ファイルを削除する前には、必ず確認します。
- **好みを覚えます**：伝えた好みや作業の分担は `~/.vrc-skills/` に保存され、skill を更新しても変わりません。
- **アップロードごとに記録を残します**：スナップショットと短い変更履歴を保存し、必要なときに以前の状態へ戻せます。Git の知識は必要ありません。

## 含まれる skill

| skill | 用途 |
|---|---|
| [`vrc-setup`](vrc-setup/SKILL.md) | ソフトのインストール、プロジェクトの作成、パッケージの導入と更新、素材のインポート |
| [`vrc-avatar`](vrc-avatar/SKILL.md) | フォルダー構成、名前の付け方、変更のルール、プロジェクトのエラー確認 |
| [`vrc-outfit`](vrc-outfit/SKILL.md) | 衣装と髪型の適用、切り替えとメニューアイコンの作成、貫通の確認、衣装と髪型を組み合わせたアバターの作成 |
| [`vrc-upload`](vrc-upload/SKILL.md) | アップロード前の確認、アップロード、Blueprint ID の管理、サムネイルの作成、スナップショットと変更履歴の保存 |

互いに呼び出し合うので、すべてまとめてインストールしてください。

## 使う前に知っておいてほしいこと

- skill の内容とスクリプトの出力は中国語です。エージェントには日本語で話しかけてください。中国語の結果は、エージェントに日本語で説明してもらえます。
- 対応しているのは、Windows 10 と 11、Unity 2022.3.22f1、PC 版のアバターです。Quest 版と iOS 版のアバター、macOS と Linux には対応していません。
- 実際に使って確認したのは Claude Code だけです。ほかのエージェントで使うには、コマンドの実行と画像の確認ができる必要があります。
- 衣装の作業は、Modular Avatar と lilToon を前提にしています。VRCFury やほかのシェーダーを使う商品もインポートできますが、確認の結果が不完全になることがあります。
- 貫通の確認で調べるのは、限られたポーズと角度だけです。アニメーション、揺れもの、ゲーム内の照明は含まれません。アップロードしたあと、ゲーム内でも確認してください。
- エージェントは [Unity MCP](https://github.com/isuzu-shiranui/UnityMCP) を通して、Unity 上で C# コードを実行します。大切なプロジェクトは、先に自分でバックアップしてください。

## よくある質問

**改変の途中のプロジェクトでも使えますか？**

使えます。エージェントは今のフォルダー構成に合わせて作業し、頼まれたときだけファイルを移動します。

**勝手にアップロードされることはありますか？**

ありません。アップロードするアバターをはっきり指定したときだけ始まります。初めてアップロードしたアバターは、初期設定では自分だけが使えます。

**うまくいかないときは？**

まず、エラーメッセージかスクリーンショットをエージェントに送ってください。解決しない場合は、[Issues](https://github.com/GrayArashiAI/vrc-avatar-skills/issues) に、行った操作と表示された内容を書いてください。日本語でかまいません。スクリーンショットとログに含まれる個人情報は、事前に消してください。

## 使用しているツール

これらの skill は、次のツールを使っています。作者の皆さんに感謝します。初期設定で導入するパッケージは [packages.txt](vrc-setup/packages.txt) に書かれていて、自由に変更できます。

- [ALCOM と vrc-get](https://github.com/vrc-get/vrc-get)
- [Modular Avatar と NDMF](https://modular-avatar.nadena.dev/)
- [lilToon](https://github.com/lilxyzw/lilToon)
- [AAO: Avatar Optimizer](https://github.com/anatawa12/AvatarOptimizer)、[Continuous Avatar Uploader](https://github.com/anatawa12/ContinuousAvatarUploader)
- [d4rkAvatarOptimizer](https://github.com/d4rkc0d3r/d4rkAvatarOptimizer)
- [Avatar Compressor](https://vpm.limitex.dev/)
- [Gesture Manager](https://github.com/BlackStartx/VRC-Gesture-Manager)
- [Unity MCP](https://github.com/isuzu-shiranui/UnityMCP)
- [Bone Weight Modifier](https://github.com/nekobako/BoneWeightModifier)、[Blend Shape Modifier](https://github.com/nekobako/BlendShapeModifier)、[Mask Texture Editor](https://github.com/nekobako/MaskTextureEditor)（必要なときだけ導入）

## ライセンス

[MIT](LICENSE)。このリポジトリのファイルだけに適用されます。上記のツール、購入した素体や衣装、例の画像に写っている素体と衣装は対象外です。

個人のプロジェクトであり、VRChat Inc. とは関係ありません。
