# 做封面

给形象拍照，加上花纹背景和标题，合成 1200×900 的封面。用户要求做封面或换封面时使用。本机说明里有封面的偏好时，以它为准。

```bash
R="<skills>/vrc-outfit/scripts/run.sh"
C="<skills>/vrc-upload/scripts/cover.py"
A="Assets/<自有目录>/<素体>/Avatars/<素体>_<形象>.prefab"
T=$(cygpath -m "$LOCALAPPDATA/Temp/vrc-cover"); mkdir -p "$T"   # 照片和候选图放在临时目录
```

## 1. 准备姿势

- 姿势使用 Humanoid 动画（`.anim`），先在工程里找已有的。没有时请用户提供，或者列出几个免费的姿势素材，用户同意后再下载，并按 vrc-setup 的「导入素材」检查和导入。
- 用户说了想要的感觉时按用户说的选，例如可爱或帅气。没有说时，根据服装选。

## 2. 拍摄

照片在 play 模式里拍，这样头发和裙摆有物理效果。play 从临时场景开始，不使用用户打开的场景。开始之前告诉用户，拍摄期间不要操作 Unity。

```bash
bash "$R" cover step=open                          # 有未保存的场景时会停下，请用户先保存
isuzu-unity-cli call play_mode_play --project <工程文件夹名>
bash "$R" cover step=place "avatars=$A" copies=5    # 放 5 个副本，试姿势更快。多个形象用 | 分隔

# 试姿势：每个动画拍一张小图，再拼成带编号的图
bash "$R" cover step=try name=<素体>_<形象> "anims=Assets/<店名>/<姿势文件夹>" "out=$T/try1"     # 每次用一个新文件夹
python "$C" sheet "$T/try1.png" "$T/try1"

# 正式拍摄，背景透明
bash "$R" cover step=shoot name=<素体>_<形象> "anim=Assets/<店名>/<姿势>.anim" "face=<形态键>=80" "out=$T/a1.png"

isuzu-unity-cli call play_mode_stop --project <工程文件夹名>
bash "$R" cover step=close                          # 还原 play 设置，删除临时场景
```

中途出错或等用户回答时，也要运行最后两条，需要重拍时再从 `open` 开始。`shoot` 不写 `anim` 时保持现在的姿势，适合调整镜头和表情。常用的参数：

| 参数 | 用途 |
|---|---|
| `size`、`y` | 画面的高度和中心位置，单位是米。结果里有这次使用的 `size`，减小后人物变大 |
| `yaw`、`pitch` | 从侧面拍、从高处拍，单位是度。可爱的姿势用 `pitch=5`，帅气的用 `pitch=-3` |
| `face` | 表情的形态键，写成 `形态键=数值\|形态键=数值`。没有写的会恢复原来的数值 |
| `muscle` | 微调姿势，写成 `Right Arm Twist In-Out=~-0.2`。`~` 表示在原来的基础上增减，名字见 Unity 的 `HumanTrait.MuscleName` |
| `light` | 俯角、方向、强度和环境光，默认 `35,215,0.95,0.6`。浅色衣服看不清褶皱时用 `28,195,1,0.68`，想要更强的明暗时用 `42,232,0.85,0.5` |
| `settle` | 等待头发和裙摆静止的秒数，默认 3.5 |

拍摄时注意：

- 封面在游戏里显示得很小，所以拍上半身，让脸占得大一些。坐姿也只拍到膝盖附近。
- 表情用浅笑或猫嘴，嘴不要张大。姿势动画可能自带表情，`shoot` 会把它去掉。
- 露出较多的服装拍近一些，用手臂或外套遮挡。坐姿注意裙摆有没有掀起来。

## 3. 选姿势

从试拍的图里选出三到五个姿势，正式拍摄并套上同一个背景，拼成带编号的图给用户选。只看单独的照片很难判断手会不会和标题重叠。

```bash
python "$C" make "$T/a1.json" "$T/a2.json" "$T/a3.json"
python "$C" sheet "$T/pick.png" A1="$T/a1_cover.png" A2="$T/a2_cover.png" A3="$T/a3_cover.png" --cols 3 --width 600
```

## 4. 合成

每张封面写一个主题文件。`image` 和 `out` 的路径相对于主题文件：

```json
{
  "image": "a1.png",
  "out": "a1_cover.png",
  "title": ["Cafe &", "Bakery"],
  "tag": "<素体>",
  "colors": { "bg": "#EBD8BC", "disc": "#FAF1E1", "ring": "#B98A55", "ink": "#5B3E2C", "accent": "#D28E4C" },
  "pattern": [["toast", "#F5E7D0", "#E0C6A0"], ["cup", "#F5E8D3", "#E0C6A0"], ["heart", "#E3C8A2"]],
  "icons": [
    ["toast", "#FBE6BF", "#C98A4B", "#6B432A"], ["egg", "#FFFFFF", "#F3B33F"], ["cup", "#8A5F45", "#F3E2C8"],
    ["cup", "#FFFFFF", "#A8714A"], ["toast", "#E88F7C", "#C98A4B"], ["egg", "#FFFFFF", "#F3B33F"], ["heart", "#D9775F"]
  ]
}
```

- `colors`：从服装的颜色里选。依次是背景、人物后面的圆盘、圆盘的虚线、标题文字和副标签。人物有白色的翅膀或衣服时，圆盘用深一点的颜色，不用给人物描边。
- `pattern`：背景的花纹，三个左右，颜色比背景稍浅或稍深。
- `icons`：前面的装饰，默认位置依次是左上三个、右侧三个和左下的小图标。要改位置时写成 `{"icon": ["heart", "#45B8AB"], "x": 1140, "y": 470, "rotate": 0, "scale": 0.8}`，不需要的位置写 `null`。
- `person`：调整人物，例如 `{"x": -20, "y": 0, "scale": 1.05, "rotate": 2}`，全部可以省略。
- `title`：一到三行，字号自动计算。需要更大时写 `"titleWidth": 520`（标题的宽度，默认 480），需要其他字体时写 `font`。默认的圆润字体来自 Office，电脑上没有时使用系统的粗体。单独的 `&` 会自动缩小。
- `tag`：标题下面的小标签，可以省略。

图标从 `python "$C" icons "$T/icons.png"` 里选，图标后面依次写它的颜色。选和服装有关的，例如咖啡店制服用吐司和杯子。没有合适的图标时，可以在同样的位置写 SVG 代码，中心在 (0,0)，大小约 70×70。

## 5. 检查

放大手、袖口、脖子和腰部，再给用户看：

```bash
python "$C" sheet "$T/zoom.png" "手=$T/a1_cover.png@700,400,400,300" "腰=$T/a1_cover.png@500,600,400,300" --cols 2 --width 800
```

- 脖子和手都在，身体没有缺失。`shoot` 返回 `problem` 时，有网格可能没有拍到。
- 手没有穿进衣服，袖子没有穿进胸口。有穿模时用 `muscle` 拍几个不同的幅度，选最自然的。
- 手、标题和图标没有重叠，标题看得清楚。

用户确认之后，把封面保存到 `Outfits/<服装>/Cover.png`，已有封面时先备份。用户自己上传时，在 SDK 面板用「Select Image」选择它。

## 6. 替换线上的封面

已经上传过的形象可以只换封面，不用重新上传。只在用户明确要求时运行，并且先登录 SDK 面板：

```bash
bash "$R" thumbnail "avatar=$A" "backup=<工程的上级目录>/_Backup/<工程名>/封面"                      # 只保存线上现在的封面
bash "$R" thumbnail "avatar=$A" "backup=<工程的上级目录>/_Backup/<工程名>/封面" "image=<封面的绝对路径>"   # 保存旧封面，再替换
```

- `result` 显示「已换好，读回一致」才算成功。它会比较线上的图片，并确认名字、说明和公开状态没有变化。
- SDK 面板会把图片缩小到 800×600，这个脚本保留 1200×900。
- 换封面也会让版本号和更新时间变化，但形象没有重新上传。按「上传后」一节记录时，不要当作已经上传。
