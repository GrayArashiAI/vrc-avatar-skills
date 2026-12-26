// 把 unitypackage 导入工程。先用 package.py 检查，再导入没有问题的包。
// 参数: files = 用 | 分隔的 unitypackage 绝对路径
var files = ((string)args["files"]).Split('|').Select(f => f.Trim()).Where(f => f != "").ToArray();
var lost = files.Where(f => !System.IO.File.Exists(f)).ToArray();
if (lost.Length > 0) throw new Exception("找不到: " + string.Join(", ", lost));
if (EditorApplication.isPlaying) throw new Exception("Unity 正在 play，先停止");
var before = new HashSet<string>(AssetDatabase.GetAllAssetPaths());
var log = new List<string>();
foreach (var f in files) {
    string state = null;
    AssetDatabase.ImportPackageCallback ok = n => state = "已导入"; AssetDatabase.ImportPackageFailedCallback bad = (n, e) => state = "失败: " + e; AssetDatabase.ImportPackageCallback stop = n => state = "已取消";
    AssetDatabase.importPackageCompleted += ok; AssetDatabase.importPackageFailed += bad; AssetDatabase.importPackageCancelled += stop;
    try { AssetDatabase.ImportPackage(f, false); await McpSnippet.Until(() => state != null, 100); }
    finally { AssetDatabase.importPackageCompleted -= ok; AssetDatabase.importPackageFailed -= bad; AssetDatabase.importPackageCancelled -= stop; }
    log.Add(System.IO.Path.GetFileName(f) + ": " + (state ?? "没有收到完成通知，稍后用 inspect 确认"));
}
var added = AssetDatabase.GetAllAssetPaths().Where(p => !before.Contains(p) && p.StartsWith("Assets/")).ToArray();
return new { log, added = added.Length, prefabs = added.Where(p => p.EndsWith(".prefab")).Take(40).ToArray() };
