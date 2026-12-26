// 组合形象：以 Base 为父新建 variant，再放入发型和服装。目标已存在时拒绝执行，不处理 blueprintId。
// 参数: base = Base prefab 路径, dest = 新 prefab 路径, parts = 用 | 分隔的发型和服装 prefab 路径
var basePath = (string)args["base"]; var dest = (string)args["dest"];
var baseRoot = AssetDatabase.LoadAssetAtPath<GameObject>(basePath);
if (!baseRoot) throw new Exception("找不到 base: " + basePath);
if (System.IO.File.Exists(dest)) throw new Exception("目标已存在，不覆盖: " + dest);
var parts = ((string)args["parts"]).Split('|').Select(p => p.Trim()).ToArray();
var missing = parts.Where(p => !AssetDatabase.LoadAssetAtPath<GameObject>(p)).ToArray();
if (missing.Length > 0) throw new Exception("找不到: " + string.Join(", ", missing));
var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
try {
    var go = (GameObject)PrefabUtility.InstantiatePrefab(baseRoot, scene);
    go.name = System.IO.Path.GetFileNameWithoutExtension(dest);
    foreach (var p in parts) PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(p), go.transform);
    var at = "Assets"; foreach (var part in System.IO.Path.GetDirectoryName(dest).Replace('\\', '/').Split('/').Skip(1)) { if (!AssetDatabase.IsValidFolder(at + "/" + part)) AssetDatabase.CreateFolder(at, part); at += "/" + part; }
    var saved = PrefabUtility.SaveAsPrefabAsset(go, dest);
    var id = new SerializedObject(saved.GetComponent<VRC.Core.PipelineManager>()).FindProperty("blueprintId").stringValue;
    return new { created = dest, parent = AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(saved)), parts, blueprintId = id == "" ? "空（首次上传后写回 prefab）" : "警告：继承到了 " + id };
} finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
