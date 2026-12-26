// 为新素体建立文件夹、Base 和工作场景。目标已存在时拒绝执行，不修改原文件。
// 参数: source = 素体原 prefab 的路径, own = 自有目录名, name = 素体名
//       components = 用 | 分隔的组件类名，挂到 Base 的根物体上；默认是三个优化组件，填 none 表示不挂
var source = (string)args["source"]; var name = (string)args["name"]; var root = "Assets/" + (string)args["own"] + "/" + name;
var want = args.ContainsKey("components") ? (string)args["components"] : "TraceAndOptimize|d4rkAvatarOptimizer|TextureCompressor";
var src = AssetDatabase.LoadAssetAtPath<GameObject>(source);
if (!src) throw new Exception("找不到原 prefab: " + source);
var desc = src.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>();
if (!desc) throw new Exception("这个 prefab 的根物体没有 VRC Avatar Descriptor，不是可以上传的素体: " + source);
var dest = root + "/Base/" + name + "_Base.prefab";
if (System.IO.File.Exists(dest)) throw new Exception("目标已存在，不覆盖: " + dest);
foreach (var f in new[] { "Base/Materials", "Base/Animations", "Base/Menus", "Outfits", "Hair", "Avatars" }) { var at = "Assets"; foreach (var n in (root + "/" + f).Split('/').Skip(1)) { if (!AssetDatabase.IsValidFolder(at + "/" + n)) AssetDatabase.CreateFolder(at, n); at += "/" + n; } }
var log = new List<string>();
var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
GameObject saved;
try {
    var go = (GameObject)PrefabUtility.InstantiatePrefab(src, scene); go.name = name + "_Base";
    var types = TypeCache.GetTypesDerivedFrom<Component>();
    foreach (var c in want.Split('|').Select(x => x.Trim()).Where(x => x != "" && x != "none")) {
        var t = types.FirstOrDefault(x => x.Name == c);
        if (t == null) log.Add("没有安装，跳过组件: " + c);
        else if (!go.GetComponent(t)) go.AddComponent(t);
    }
    var pm = go.GetComponent<VRC.Core.PipelineManager>();
    if (pm && !string.IsNullOrEmpty(pm.blueprintId)) { pm.blueprintId = ""; log.Add("原 prefab 带有 blueprintId，已在 Base 上清空"); }
    saved = PrefabUtility.SaveAsPrefabAsset(go, dest);
} finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
var work = root + "/" + name + ".unity"; var open = Enumerable.Range(0, UnityEngine.SceneManagement.SceneManager.sceneCount).Select(i => UnityEngine.SceneManagement.SceneManager.GetSceneAt(i)).Where(s => !s.path.StartsWith("Packages/")).ToArray(); // NDMF 会附加自己的预览场景
var blank = open.Length == 1 && open[0].path == "" && open[0].GetRootGameObjects().All(g => g.name == "Main Camera" || g.name == "Directional Light" || g.name.StartsWith("nadena.dev.ndmf"));
if (System.IO.File.Exists(work)) log.Add("工作场景已存在，没有改动");
else if (!blank) log.Add("用户打开着其他场景，没有新建工作场景 " + work);
else {
    var s = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.DefaultGameObjects, UnityEditor.SceneManagement.NewSceneMode.Single);
    PrefabUtility.InstantiatePrefab(saved, s);
    UnityEditor.SceneManagement.EditorSceneManager.SaveScene(s, work);
}
return new { created = dest, parent = AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(saved)), components = saved.GetComponents<Component>().Select(c => c ? c.GetType().Name : "丢失的脚本").ToArray(), scene = System.IO.File.Exists(work) ? work : null, log };
