---
name: vrc-outfit
description: 在 VRChat 改模工程里新增或适配服装、发型，并组合成可以上传的形象：从原 prefab 新建 variant、用 Modular Avatar 做适配、部件开关和菜单图标、换姿势检查穿模、组合形象、截图预览。用户说「加一套衣服」「换发型」「适配服装」「做个新形象」「搭服装菜单」「看看穿上的效果」「检查穿模」「给菜单加图标」时使用。
---

# 新增服装、发型和形象

先读取 vrc-avatar，了解分层、命名和分工，以及本机说明。素材还没有导入，或者还没有 Base 时，先按 vrc-setup 完成。

以下命令在 Git Bash 里运行，工程需要已经在 Unity 中打开，并且没有在 play。`<skills>` 是这些 skill 所在的文件夹，例如 Claude Code 的 `~/.claude/skills`，或者 Codex、Cursor 等使用的 `~/.agents/skills`。运行命令时换成完整的绝对路径，不要写 `~`。

```bash
R="<skills>/vrc-outfit/scripts/run.sh"
A="Assets/<自有目录>/<素体>"
T=$(cygpath -m "$LOCALAPPDATA/Temp")   # 截图和 spec 放在临时目录
```

`run.sh` 的写法是 `run.sh <脚本名> 参数=值 ...`，只显示返回值，失败时退出码不为 0。同时打开了多个 Unity 时，先运行 `export UNITY_PROJECT=<工程文件夹名>`，再用 `inspect` 返回的 `project` 确认连接的是正确的工程。

| 脚本 | 作用 | 写入工程 |
|---|---|---|
| `create` | 新建 variant，目标已存在时拒绝执行 | 是 |
| `inspect` | 查看部件的样子、形态键、已有组件 | 否 |
| `apply` | 按 spec 添加适配和菜单，默认只添加缺少的内容，可以重复运行 | 是 |
| `fit` | 换几个姿势并让身体晃动，检查穿模和空洞，约 10 秒 | 否 |
| `cut` | 删除衣服里看不到的身体，生成 Mesh Cutter 的遮罩，约 25 秒 | 是 |
| `icons` | 拍摄部件，生成菜单图标 | 是 |
| `compose` | 组合形象，目标已存在时拒绝执行 | 是 |
| `preview` | 截图预览，比较发型，约 5 秒 | 否 |

## 1. 新建 variant

选择原 prefab 时，优先选目标素体专用版，其次是体型通用的其他素体版（见本机说明）；有 MA 版时选 MA 版。有多个配色而用户没有指定时，先问用户。

```bash
bash "$R" create "source=Assets/<店名>/<商品>/Prefab/Outfit_Avatar.prefab" \
               "dest=$A/Outfits/Outfit/Outfit.prefab"
```

用户可能已经做了一部分。variant 已存在时跳过这一步，在它的基础上继续。

## 2. 查看部件

```bash
bash "$R" inspect "path=$A/Outfits/Outfit/Outfit.prefab" "out=$T/parts.png"
```

先看图片，它给每个部件单独拍了一张小图，比名字更容易认出部件，也能看出哪些配件属于外套或裙子。返回值包含每个部件的形态键、`side`（只在身体一侧的部件，例如单边袜）、原本自带的 MA 组件、`hasMenu`（有没有自带菜单）和 `headBones`（头部下面的骨骼）。标有 `[自己加]` 的组件来自用户或 Agent。

## 3. 决定怎么适配

先确认挂载位置：

- 某个部件引起的变化挂在该部件上。部件被脱掉时，素体会自动恢复。
- 整套服装共用的调整挂在服装根物体上，例如胸部体型。连体衣、泳装等始终穿着的服装，内衣也在这里隐藏。

下表的部件名和形态键名是示例，实际名字以 `inspect` 的结果或本机说明里的素体资料为准。

| 情况 | 做法 | 挂在 |
|---|---|---|
| 上衣和素体内衣重叠 | 隐藏 `Bra` | 上衣；始终穿着时挂根物体 |
| 服装自带内裤，或下装完全遮住内裤 | 隐藏 `Underwear` | 内裤或下装；始终穿着时挂根物体 |
| 鞋需要踮脚的脚型 | `Foot_heels` 或 `Foot_highheels` 设为 100 | 鞋；袜子按这种脚型制作时，袜子也要挂 |
| 贴身上衣有突起 | `Nipple_ON`、`Nipple_Small` 设为 0 | 最贴身的上衣 |
| 服装有对应的体型形态键 | BlendshapeSync，名字不同时写明对应关系 | 该部件 |
| 服装没有对应的胸部形态键，并且穿模 | 换成合适的胸型，例如 `Breast_big` 设为 0 | 根物体 |
| 腿环、过膝袜勒进大腿 | `Hutomomo_big` 设为 0 或较小的数值 | 腿环或袜子 |
| 同步体型之后仍然穿模 | 按 `fit` 的 `canDelete` 把收缩形态键写成 `delete`；没有合适的形态键时用 `cut`。没有穿模时不删除 | 遮住它的部件 |
| 内层部件为了配合外套而收缩，例如 `shrink_sleeve` | 在内层部件上设为 0，在外套上设为 100，路径写服装自己的部件 | 内层部件和外套 |
| 同一位置有可以互换的部件，例如裙子和短裤 | 选一个，另一个写进 `off` | |
| 新发型 | 隐藏素体的头发，以及不搭配的头饰 | 发型的主要网格 |
| 侧发、双马尾，以及头饰上垂下来的丝带和流苏 | 写进 `visible`，让用户在第一人称也能看到。前发一直挡在眼前，不加；帽子、头顶的头饰和后发在第一人称看不到，也不加 | 从 `headBones` 里选择骨骼 |
| 没有骨骼绑定的配件 | 写进 `attach` | |

- `visible` 使用 MA Visible Head Accessory。骨骼在 PhysBone 链条的中间时它不会生效，要写链条的根骨骼；不能写根骨骼时，改用 VRC Head Chop，并且只用在网格不和头部共用三角形的配件上，否则第一人称会看到被拉长的面片。Modular Avatar 1.20.0 之前的版本在骨骼超过 32 个时也会失效，先更新再判断。
- 脚型不能只看鞋底是否平。凉鞋和厚底鞋也可能需要 `Foot_heels`，以 `fit` 和脚部截图为准。
- 鞋和袜子都有开关时，两者都要能单独保证脚型正确。商品自带的设置经常只挂在其中一个上。
- 服装和现成发型的头饰重合时，在服装的头饰上隐藏发型的头饰，路径写 `<发型名>/<部件>`，并把发型 prefab 写进 spec 的 `with`。不修改发型 prefab，因为其他形象也在使用它。
- 整套换色时，在服装根物体上挂 MA Material Swap，`apply` 不处理这一项。

## 4. 决定开关

默认只给鞋、袜子、包和外套做开关。其他能拿掉的部件（腿环、头饰、武器等）不自动添加，在交付时列出来，由用户点名后再做。用户已经说明要哪些开关时，按用户说的做。

- 拿掉后不完整的部件不做开关，例如仅有的上衣。泳装这类整体穿着的服装可以没有菜单。
- 总是同时出现的部件合并到一个开关里。系在外套上的蝴蝶结、绑带等跟着外套一起脱，否则会悬在空中。做完开关后逐个按下看图，有残留的配件就加进同一个开关。超过 8 个时按部位分成子菜单，因为游戏里每页最多显示 8 项。
- 默认全部穿着，按下开关就脱掉对应部件。开关用部件命名，例如 `Shoes`，不写成 `Shoes OFF`。语言跟随工程里已有的菜单。
- 同步参数的总量由 `vrc-upload` 的 `check` 检查，上限是 256 bit。

服装没有自带菜单时，`"name"` 填服装名，自建菜单。已有自带菜单时，`"into"` 填它的根的路径，只补充缺少的开关，语言和格式与它一致。

## 5. 写 spec 并应用

spec 放在临时目录，不要放进工程。`on`、`off`、`visible`、`attach` 的路径相对于服装根物体；`hide`、`shapes`、`sync` 和开关里的路径相对于 avatar，服装自己的部件写成 `<服装名>/<部件>`，发型的部件写成 `<发型名>/<部件>`，并用 `"with": ["<发型 prefab 的路径>"]` 说明是哪个发型。

```json
{
  "prefab": "Assets/<自有目录>/<素体>/Outfits/Outfit/Outfit.prefab",
  "base": "Assets/<自有目录>/<素体>/Base/<素体>_Base.prefab",
  "fit": [
    { "on": "Shirt", "hide": ["Bra"], "sync": ["Body_base.Breast_big>Big breasts"] },
    { "on": "Panty", "hide": ["Underwear"] },
    { "on": "Socks", "shapes": { "Body_base.Foot_heels": 100 } },
    { "on": "Shoes", "shapes": { "Body_base.Foot_heels": 100 } }
  ],
  "off": ["Pants"],
  "visible": ["Armature/Hips/Spine/Chest/Neck/Head/Ribbon_Root"],
  "attach": { "Bag": "Hips" },
  "menu": {
    "name": "Outfit",
    "toggles": [
      { "name": "Jacket", "hide": ["Outfit/Jacket"] },
      { "name": "Shoes", "hide": ["Outfit/Shoes"] }
    ]
  }
}
```

除了 `prefab` 和 `base`，其他项都可以省略。`shapes` 的值是数字，或者 `"delete"`，后者会删除这个形态键影响的身体网格。已有的形态键设置和 spec 不同时，默认保留原来的值并在日志里说明；确认要改时，在 `fit` 的那一项里加上 `"replace": true`。用户自己设置的值先问用户。`"on": ""` 表示服装根物体；`sync` 两边同名时省略 `>` 和后面的部分；`attach` 的值是 Unity 的人形骨骼名，配件保持现在的位置。

```bash
bash "$R" apply "spec=$T/outfit.json" dry=true   # 只检查
bash "$R" apply "spec=$T/outfit.json"            # 写入
```

有任何名字找不到时，`apply` 会列出来，并且不写入任何内容。修改已有的 prefab 之前先备份，方法见 vrc-avatar。

## 6. 检查并修正

服装还没有组合时，用 `add` 临时加到 Base 上，多个 prefab 用 `|` 分隔：

```bash
bash "$R" fit "path=$A/Base/<素体>_Base.prefab" "add=$A/Outfits/Outfit/Outfit.prefab" "out=$T/fit.png"
bash "$R" fit "path=$A/Base/<素体>_Base.prefab" "add=$A/Outfits/Outfit/Outfit.prefab" "press=Jacket" "out=$T/fit_off.png"
```

图片从左到右是原始姿势、放下手臂、举手、坐下、下蹲、迈步转身，上排是斜前方，下排是斜后方。洋红色是皮肤穿出衣服的位置。手脚和四肢有穿模时，返回值里的 `close` 是局部放大图，上排是实际的样子，下排标出位置。

| 返回值 | 含义 | 处理 |
|---|---|---|
| `holes` | 身体已经删除，外面却没有衣服，或者从领口、裙子下面等开口能看到空洞。面积是单个镜头里看到的最大值 | 「外面没有衣服」和「从上面或侧面能看到」必须处理：把 `delete` 移到真正遮住它的部件上，让内层部件恢复，或者用 `cut` 重新生成遮罩。「从正下方能看到」并且只有 100 平方毫米左右时，写进交付说明，由用户决定 |
| `poke` | 皮肤穿出衣服，数字是每个姿势下看得见的顶点数。「晃动」「拉伸」「压扁」表示胸部等部位随物理运动到接近上限时才穿出，「<形态键> 时」表示用菜单滑杆调整体型以后才穿出，这些都不显示在图里 | 看图确认。先同步体型，仍然穿模再考虑 `delete` 或调整体型。只有 10 个左右的顶点、只在下蹲等大幅度姿势出现，并且图里看不出来时可以忽略 |
| `canDelete` | 可以解决上面的穿模，并且删除后从外面看不到空洞的形态键 | 其他办法不够时，写成该部件的 `delete`。`cutout` 为 true 时材质带镂空，先看图确认不透出皮肤。`alreadyShrunk` 为 true 时，部件已经收缩了这个部位，但剩下的一小块仍然穿出来，加上 `"replace": true` 改成 `delete` 即可 |
| `useMask` | 没有合适的形态键，可以用遮罩删除。`solves` 是估计能解决的顶点数，以 `cut` 的结果为准 | 运行 `cut`，见下文 |

- `delete` 只用来解决穿模，不用来减少面数。检查的姿势和角度有限，领口、袖口、裙底这些位置从特殊角度可能看到空洞，所以删除的部位要写进交付说明。
- 胸部最需要留意。使用 marshmallow PB 这类晃动幅度较大的物理时，静止时正常，晃动后也可能穿模。
- `poke` 明显而 `canDelete` 和 `useMask` 都为空时，说明穿模的位置本来就从开口看得见，例如低领上衣的领口边缘，删除会露出空洞。改用脚型、体型形态键或同步体型来解决，仍然不行就写进交付说明。
- 默认状态检查一次，再对每个开关各检查一次。鞋最需要检查，很多服装只考虑了穿鞋时的样子。修正后重新运行，直到没有 `holes`，并且剩下的 `poke` 都可以解释。
- 由 PhysBone 控制的裙摆、头发和袖子在这里不会动，坐下时大腿穿过裙子是正常的。
- 晃动是按 PhysBone 的角度、拉伸和压扁上限模拟的，与游戏里的实际效果有差别，最后请用户在 Gesture Manager 或游戏里确认。
- 不检查衣服和衣服之间的穿模，需要看图判断。

### 用遮罩删除

形态键容易手工维护，所以优先使用。它的范围包含看得见的皮肤时，例如腋下、乳沟，再用 `cut` 生成遮罩，只删除看不到的部分：

```bash
bash "$R" cut "path=$A/Base/<素体>_Base.prefab" "add=$A/Outfits/Outfit/Outfit.prefab" "press=Jacket" \
            "prefab=$A/Outfits/Outfit/Outfit.prefab" on=Shirt region=Chest "out=$T/cut.png" dry=true
```

- `on` 和 `region` 来自 `useMask`。`press` 写能脱掉的外层，按露出最多的状态计算。
- 脚本先假设整个部位都删除，再从各个角度检查，把看得见的地方补回来，最后让边界平滑并且左右对称。范围只包括会晃动的部位和穿模处附近。
- 图片从左到右是删除前、删除后、删除的形状（红色）和遮罩。前两张是固定姿势下差别最大的角度，不包括裙底，裙底只看数值。

| 返回值 | 含义 | 写入之前的要求 |
|---|---|---|
| `visible` | 固定姿势下，从正常视角看删除前后的差别 | 1 平方厘米以内，并且图里看不出空洞 |
| `holes` | 单个镜头里能看到的身体空洞 | 静止时接近 0。晃动到极限时，从上面和侧面看在 50 平方毫米左右以内；从裙子下面看可以到几百平方毫米，因为只会短暂出现 |
| `inside` | 皮肤换成衣服内衬的面积 | 静止时，从上面和侧面看接近 0。从裙子下面看到内衬没有关系 |
| `left` | 每种状态下穿出的总面积，删除前 → 删除后，已经合计所有镜头 | 默认体型明显减少。剩下的多数在本来就看得见的皮肤上，例如胸口中间和肚子上缘。它们静止时从裙子下面能看到，删除会露出空洞 |

- 形状应该是边界平滑的整块，左右对称，并且不包括肚子。形状破碎或者 `holes` 偏大时，把 `margin`（看得见的皮肤周围保留的宽度，默认 4 毫米）调大；删除得太少时，把 `ignore`（静止时同一处允许露出的面积，默认 6 平方毫米）调大一些。满意后去掉 `dry=true` 写入。
- 遮罩保存为服装文件夹的 `Textures/Mask_<部件>.png`，黑色的部分会被删除，用户可以手工修改；安装 Mask Texture Editor 后，可以从 Mesh Cutter 的遮罩设置里直接打开编辑。已有遮罩时不会覆盖，确认要重新生成再加 `replace=true`。
- 内层被能脱掉的外层盖住时，可以给两层各做一张遮罩：内层加上 `press=<外层的开关>`，只删除脱掉外层以后也看不到的部分；外层写 `on=<外层的部件>`，不写 `press`，可以多删一些，脱掉外层时自动恢复。
- 写入后对每个开关重新运行 `fit`。

## 7. 菜单图标

拍摄每个菜单项控制的部件，生成透明背景、带描边的图标，保存到服装文件夹的 `Icons/`，以菜单项命名。

```bash
bash "$R" icons "path=$A/Outfits/Outfit/Outfit.prefab" "out=$T/icons.png" dry=true   # 只看效果
bash "$R" icons "path=$A/Outfits/Outfit/Outfit.prefab" "out=$T/icons.png"            # 写入
```

先看预览图，满意后再写入。每个图标旁边是缩小后的样子，重点看缩小后能不能认出部件，以及相邻的图标是否容易混淆。

- 角度和部件会自动选择。整套服装只拍躯干上较大的部件；带袖子的上衣从正面拍，并放下手臂；振袖这类很长的垂袖改为手臂平举，避免两只袖子在身前交叉；鞋和袜子从斜上方拍。
- 不合适时用 `view` 指定角度，依次是水平角度、俯视角度和手臂放下的角度，例如 `"view=Shoes=40,35|Jacket=180,0,50"`。水平角度为 180 时从背面拍。
- 用 `parts` 指定拍哪些部件，也可以写父物体的名字，例如 `"parts=Outfit=Shirt,Skirt"`。一个开关同时脱掉多个部件时，只拍最有代表性的那个。
- 用 MA Material Swap 切换材质的菜单项会拍切换后的材质。同一组选项用 `parts` 和 `view` 指定相同的部件和角度，方便比较。
- 描边默认是白色加灰色。素体的菜单有自己的配色时，用 `edge` 从外到内指定，例如 `"edge=#606060|#FFFFFF"`，本机说明里可能写有素体的配色。同一个菜单的其他项已有自带的图标时，跟随它们的样式，例如没有描边时用 `edge=none`。
- 已有的图标会保留。用 `"only=Jacket" replace=true` 可以重拍指定的菜单项。`Icons/` 里已有同名图片时直接使用，用户可以放入自己的图片。

## 8. 组合形象

```bash
bash "$R" compose "base=$A/Base/<素体>_Base.prefab" \
                "dest=$A/Avatars/<素体>_Outfit.prefab" \
                "parts=$A/Hair/<发型>/<发型>.prefab|$A/Outfits/Outfit/Outfit.prefab"
```

用户没有指定发型时，用 `each` 把几个候选放在一张图里比较，每一列对应一个候选，然后选一个颜色协调的，并在交付时说明可以替换。

```bash
bash "$R" preview "path=$A/Base/<素体>_Base.prefab" "add=$A/Outfits/Outfit/Outfit.prefab" "out=$T/hair.png" \
                "each=$A/Hair/<发型一>/<发型一>.prefab|$A/Hair/<发型二>/<发型二>.prefab"
```

`blueprintId` 保持为空，首次上传时由 SDK 生成，再写回 prefab，见 vrc-upload 的「蓝图 ID」。

## 9. 预览

```bash
bash "$R" preview "path=$A/Avatars/<素体>_Outfit.prefab" raw=true "out=$T/outfit.png"
```

图片从左到右是正面、背面、上半身、脚部斜前方和脚部侧面。`raw=true` 在第二排加上编辑时的衣服，这一排没有身体和脸是正常的。两排衣服的颜色应该一致，不一致时按下面的「颜色变化」检查。`press` 和 `add` 的用法与 `fit` 相同。

打开图片，检查以下内容：

- 内衣是否露出，脚和鞋是否吻合，素体头发是否残留。
- 衣服和皮肤、头发的明暗与阴影是否协调。衣服明显偏暗或阴影明显更硬时，先截图给用户看，征得同意后再把材质复制到服装文件夹里调整。

预览不包含物理和游戏内的光照，也不经过优化器。

### 颜色变化

Light Limit Changer 开启颜色控制时，会把 `_Color` 和 `_MainTexHSVG` 烘焙进主贴图，再替换材质里引用同一张贴图的所有位置。lilToon 材质同时满足以下条件时，构建后第二、三层会一起变成主贴图的颜色，例如浅色服装整件变黑：

- `_Color` 或 `_MainTexHSVG` 不是默认值。
- 启用的 `_Main2ndTex` 或 `_Main3rdTex` 与 `_MainTex` 是同一张贴图。

处理方法是把材质复制到 `Outfits/<服装>/Materials/`，用 lilToon 把图层合并成一张主贴图，贴图放在 `Textures/`，并把 `_Color` 和 `_MainTexHSVG` 恢复为默认值。修改材质之前先征得用户同意。

## 10. 交付

运行 `python "<skills>/vrc-avatar/scripts/audit.py" "<工程>"`，确认没有新的错误，然后把预览图和图标给用户看，并简短说明：

- 新建和修改了哪些 prefab，备份在哪里。
- 有哪些开关，还有哪些部件可以做开关，哪些地方是特殊处理，删除了哪些身体部位。
- 检查之后仍然存在的问题。没有问题时不用列出检查过程。
- 需要用户决定的事，按 vrc-avatar 的「分工」，例如配色、发型、名字、是否加入上传清单。物理效果需要用户在 Gesture Manager 或游戏里确认。

上传前后的步骤见 vrc-upload。
