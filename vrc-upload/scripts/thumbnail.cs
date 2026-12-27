// 只替换 VRChat 上的封面，不重新上传形象。SDK 面板会把图片缩小到 800×600，这里保留原来的尺寸。
// 参数: avatar = 形象 prefab 的路径，backup = 保存旧封面的文件夹，放在工程外面
//       image = 新封面，4:3 的 PNG。不写时只保存线上现在的封面
string Arg(string k) => args[k] == null ? "" : args[k].ToString();
var path = Arg("avatar"); var image = Arg("image"); var backup = Arg("backup"); if (backup == "") throw new Exception("需要写 backup，旧封面保存在这里");
if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) throw new Exception("Unity 正在 play 或编译，请稍后再运行");
var pm = AssetDatabase.LoadAssetAtPath<GameObject>(path)?.GetComponent<VRC.Core.PipelineManager>(); if (!pm) throw new Exception("找不到，或者不是形象: " + path);
var id = pm.blueprintId; if (string.IsNullOrEmpty(id)) throw new Exception("prefab 里没有蓝图 ID，先用 publish step=ids 写回");
if (VRC.Core.APIUser.CurrentUser == null) throw new Exception("还没有登录，请用户打开 SDK 面板登录");
Texture2D fresh = null, old = null, live = null;
try {
    if (image != "") {
        fresh = new Texture2D(2, 2); if (!image.ToLower().EndsWith(".png") || !fresh.LoadImage(System.IO.File.ReadAllBytes(image))) throw new Exception("需要 PNG 图片: " + image);
        if (fresh.width * 3 != fresh.height * 4 || fresh.width < 800 || fresh.width > 2048) throw new Exception($"需要 4:3、宽 800 到 2048 的图片，现在是 {fresh.width}×{fresh.height}");
    }
    var before = await VRC.SDKBase.Editor.Api.VRCApi.GetAvatar(id, true); if (before.AuthorId != VRC.Core.APIUser.CurrentUser.id) throw new Exception("不是当前账号的形象: " + before.Name);
    old = await VRC.SDKBase.Editor.Api.VRCApi.GetImage(before.ImageUrl, true); System.IO.Directory.CreateDirectory(backup);
    var saved = System.IO.Path.Combine(backup, $"{System.IO.Path.GetFileNameWithoutExtension(path)}_v{before.Version}.png").Replace('\\', '/'); System.IO.File.WriteAllBytes(saved, old.EncodeToPNG());
    if (image == "") return new { before.Name, before.Version, size = $"{old.width}×{old.height}", saved };
    await VRC.SDKBase.Editor.Api.VRCApi.UpdateAvatarImage(id, before, image, (s, p) => { });
    var after = await VRC.SDKBase.Editor.Api.VRCApi.GetAvatar(id, true); live = await VRC.SDKBase.Editor.Api.VRCApi.GetImage(after.ImageUrl, true);
    // 读回线上的图片，确认尺寸和内容一致
    var wrong = live.width != fresh.width || live.height != fresh.height ? -1 : 0; int total = 0;
    if (wrong == 0) for (var x = 7; x < fresh.width; x += 23) for (var y = 5; y < fresh.height; y += 19) { Color32 a = fresh.GetPixel(x, y), b = live.GetPixel(x, y); total++; if (Math.Abs(a.r - b.r) > 2 || Math.Abs(a.g - b.g) > 2 || Math.Abs(a.b - b.b) > 2) wrong++; }
    var kept = before.Name == after.Name && before.Description == after.Description && before.ReleaseStatus == after.ReleaseStatus;
    return new { after.Name, result = after.ImageUrl != before.ImageUrl && wrong == 0 && kept ? "已换好，读回一致" : "需要检查", size = $"{live.width}×{live.height}", version = $"{before.Version} → {after.Version}", pixels = wrong < 0 ? "尺寸不同" : $"抽查 {total} 个，不同 {wrong} 个", infoKept = kept, saved };
} finally { foreach (var t in new[] { fresh, old, live }) if (t) UnityEngine.Object.DestroyImmediate(t); }
