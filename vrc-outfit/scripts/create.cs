// 从原 prefab 新建自有 variant，不修改原文件。自动创建文件夹，目标已存在时拒绝执行。
// 参数: source = 原 prefab 路径, dest = 新 prefab 路径（文件名会成为服装名）
var source = (string)args["source"]; var dest = (string)args["dest"];
var src = AssetDatabase.LoadAssetAtPath<GameObject>(source);
if (!src) throw new Exception("找不到原 prefab: " + source);
if (System.IO.File.Exists(dest)) throw new Exception("目标已存在，不覆盖: " + dest);
var folder = System.IO.Path.GetDirectoryName(dest).Replace('\\', '/');
if (!folder.StartsWith("Assets/")) throw new Exception("dest 要以 Assets/ 开头: " + dest);
var at = "Assets"; foreach (var name in folder.Split('/').Skip(1)) { if (!AssetDatabase.IsValidFolder(at + "/" + name)) AssetDatabase.CreateFolder(at, name); at += "/" + name; }
var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
try {
    var go = (GameObject)PrefabUtility.InstantiatePrefab(src, scene);
    go.name = System.IO.Path.GetFileNameWithoutExtension(dest);
    var saved = PrefabUtility.SaveAsPrefabAsset(go, dest);
    return new { created = dest, type = PrefabUtility.GetPrefabAssetType(saved).ToString(), parent = AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(saved)) };
} finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
