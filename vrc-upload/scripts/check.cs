// 上传前检查：模拟构建一个形象，比较编辑时和构建后的颜色，并收集构建错误和上限。
// 不改动打开的场景，不向工程写入文件。模拟到优化阶段（含 AAO），不包含 d4rkAvatarOptimizer 和贴图压缩。
// 参数: path = prefab 路径, out = PNG 的绝对路径
if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Unity 正在 play，请先停止");
var path = (string)args["path"]; var output = (string)args["out"];
var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
if (!asset) throw new Exception("找不到 prefab: " + path);
var watch = System.Diagnostics.Stopwatch.StartNew();
var problems = new List<string>(); var notes = new List<string>();
// 部分插件构建时会把用户的场景误标记为未保存；只还原运行前没有改动的场景
var clean = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Where(s => !s.isDirty).ToArray();
var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
const int w = 420, h = 700; var rt = new RenderTexture(w, h, 24); var sheet = new Texture2D(w * 4, h * 2, TextureFormat.RGB24, false); var shot = new Texture2D(w, h, TextureFormat.RGB24, false);
var bg = new Color(.45f, .45f, .48f); var trash = new List<UnityEngine.Object>();
try {
    var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
    PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
    var desc = go.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>();
    if (!desc) throw new Exception("不是 avatar，没有 VRCAvatarDescriptor: " + path);
    var missing = go.GetComponentsInChildren<Transform>(true).Where(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) > 0).Select(t => t.name).ToArray();
    if (missing.Length > 0) problems.Add("脚本丢失: " + string.Join("、", missing.Take(6)));
    var light = EditorUtility.CreateGameObjectWithHideFlags("light", HideFlags.HideAndDontSave, typeof(Light)).GetComponent<Light>(); SceneManager.MoveGameObjectToScene(light.gameObject, scene);
    light.type = LightType.Directional; light.transform.rotation = Quaternion.Euler(30, 200, 0);
    var cam = EditorUtility.CreateGameObjectWithHideFlags("cam", HideFlags.HideAndDontSave, typeof(Camera)).GetComponent<Camera>(); SceneManager.MoveGameObjectToScene(cam.gameObject, scene);
    cam.scene = scene; cam.enabled = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = bg; cam.fieldOfView = 20; cam.nearClipPlane = .05f; cam.farClipPlane = 50; cam.targetTexture = rt;
    var eye = desc.ViewPosition.y;
    var views = new[] { (y: eye * .56f, size: eye * 1.35f, yaw: 0f), (y: eye * .56f, size: eye * 1.35f, yaw: 180f), (y: eye * .82f, size: eye * .62f, yaw: 25f), (y: eye * .3f, size: eye * .7f, yaw: 30f) };
    Func<int, Color32[][]> render = row => views.Select((v, i) => {
        var look = new Vector3(0, v.y, 0); cam.transform.position = look + Quaternion.Euler(0, v.yaw, 0) * Vector3.forward * (v.size / 2 / Mathf.Tan(10 * Mathf.Deg2Rad)); cam.transform.LookAt(look);
        cam.Render(); RenderTexture.active = rt; shot.ReadPixels(new Rect(0, 0, w, h), 0, 0); RenderTexture.active = null;
        var px = shot.GetPixels32(); sheet.SetPixels32(i * w, (1 - row) * h, w, h, px); return px;
    }).ToArray();
    // 模拟时去掉两类组件：lilycalInventory 的材质统一步骤必须写入资产文件，且只影响光照参数；贴图压缩占一半以上的时间，不影响颜色
    foreach (var c in go.GetComponentsInChildren<Component>(true).Where(c => c && (c.GetType().Name == "TextureCompressor" || (c.GetType().Namespace ?? "").StartsWith("jp.lilxyzw.lilycalinventory"))).ToArray()) UnityEngine.Object.DestroyImmediate(c);
    var run = typeof(nadena.dev.ndmf.AvatarProcessor).GetMethod("ProcessAvatar", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, null, new[] { typeof(nadena.dev.ndmf.BuildContext), typeof(nadena.dev.ndmf.BuildPhase), typeof(nadena.dev.ndmf.BuildPhase) }, null);
    // assetRootPath 传 null 时 NDMF 不写入临时资产
    var mats = AssetDatabase.GetDependencies(path, true).Where(p => p.EndsWith(".mat")).Select(AssetDatabase.LoadAssetAtPath<Material>).Where(m => m).ToArray();
    var before = new Color32[0][]; var was = go.GetComponentsInChildren<Renderer>(true).ToDictionary(r => r, r => r.sharedMaterials);
    // 部件带有开关时，Modular Avatar 用动画把骨骼缩放设为 NaN 来删除网格。截图不播放动画，按默认状态去掉这些三角形
    Func<List<(SkinnedMeshRenderer, Mesh)>> trim = () => {
        var cuts = new List<(SkinnedMeshRenderer, Mesh)>();
        var gone = new HashSet<Transform>(go.GetComponentsInChildren<VRC.SDK3.Dynamics.Constraint.Components.VRCScaleConstraint>(true).Where(c => float.IsNaN(c.GlobalWeight)).Select(c => c.transform));
        if (gone.Count > 0) foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) {
            var off = new HashSet<int>(s.bones.Select((b, i) => (b, i)).Where(x => x.b && gone.Contains(x.b)).Select(x => x.i)); if (off.Count == 0) continue;
            var mesh = UnityEngine.Object.Instantiate(s.sharedMesh); trash.Add(mesh); var counts = mesh.GetBonesPerVertex(); var weights = mesh.GetAllBoneWeights(); var hide = new bool[mesh.vertexCount];
            for (int v = 0, x = 0; v < hide.Length; v++) for (var k = 0; k < counts[v]; k++, x++) if (off.Contains(weights[x].boneIndex)) hide[v] = true;
            for (var k = 0; k < mesh.subMeshCount; k++) { var t = mesh.GetTriangles(k); mesh.SetTriangles(Enumerable.Range(0, t.Length / 3).Where(i => !hide[t[i * 3]] && !hide[t[i * 3 + 1]] && !hide[t[i * 3 + 2]]).SelectMany(i => new[] { t[i * 3], t[i * 3 + 1], t[i * 3 + 2] }).ToArray(), k); }
            cuts.Add((s, s.sharedMesh)); s.sharedMesh = mesh;
        }
        return cuts;
    };
    var errors = nadena.dev.ndmf.ErrorReport.CaptureErrors(() => {
        var ctx = new nadena.dev.ndmf.BuildContext(go, null);
        run.Invoke(null, new object[] { ctx, nadena.dev.ndmf.BuildPhase.BuiltInPhases.First(), nadena.dev.ndmf.BuildPhase.Transforming });
        var registry = (nadena.dev.ndmf.IObjectRegistry)typeof(nadena.dev.ndmf.BuildContext).GetProperty("ObjectRegistry", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).GetValue(ctx);
        // 构建会复制材质。找到复制之前的原材质，这样服装自带的换色不会被当成变色
        Func<Material, Material, Material> source = (m, old) => {
            if (!m || EditorUtility.IsPersistent(m)) return m;
            if (registry.GetReference(m).Object is Material o && EditorUtility.IsPersistent(o)) return o;
            var name = System.Text.RegularExpressions.Regex.Replace(m.name, @"\s*\([^()]*Clone\)", "");
            return old && old.name == name ? old : mats.FirstOrDefault(x => x.name == name) ?? old;
        };
        // 上排：同一个模型换回编辑时的材质。这样两排只有材质不同，形状和显示的部件不会影响比较
        var all = go.GetComponentsInChildren<Renderer>(true); var built = all.Select(r => r.sharedMaterials).ToArray();
        for (var i = 0; i < all.Length; i++) { was.TryGetValue(all[i], out var old); all[i].sharedMaterials = built[i].Select((m, k) => source(m, old != null && k < old.Length ? old[k] : null)).ToArray(); }
        var cut = trim(); before = render(0); foreach (var (s, m) in cut) s.sharedMesh = m;
        for (var i = 0; i < all.Length; i++) all[i].sharedMaterials = built[i];
        run.Invoke(null, new object[] { ctx, nadena.dev.ndmf.BuildPhase.Optimizing, nadena.dev.ndmf.BuildPhase.Optimizing });
    });
    foreach (var g in errors.GroupBy(e => (e.TheError.Severity, text: ((e.TheError as nadena.dev.ndmf.SimpleError)?.FormatTitle() ?? e.TheError.ToMessage()).Split('\n')[0].Trim()))) {
        if (g.Key.text.Contains("d4rkAvatarOptimizer")) continue; // AAO 看到 d4rk 组件时的固定提示，不影响构建
        var line = $"{g.First().Plugin?.DisplayName}: {g.Key.text}" + (g.Count() > 1 ? $" ×{g.Count()}" : "");
        var where = g.SelectMany(e => (e.TheError as nadena.dev.ndmf.SimpleError)?.References ?? new nadena.dev.ndmf.ObjectReference[0]).Select(r => r?.Path).Where(x => !string.IsNullOrEmpty(x)).Distinct().Take(4).ToArray();
        if (where.Length > 0) line += "（" + string.Join("、", where) + "）";
        if (g.Key.Severity >= nadena.dev.ndmf.ErrorSeverity.Error) problems.Add("构建错误，会阻止上传: " + line);
        else if (g.Key.Severity == nadena.dev.ndmf.ErrorSeverity.NonFatal) notes.Add("警告 " + line);
    }
    if (before.Length == 0) throw new Exception("构建中断: " + string.Join(" / ", problems));
    var st = new VRC.SDKBase.Validation.Performance.Stats.AvatarPerformanceStats(false); VRC.SDKBase.Validation.Performance.AvatarPerformance.CalculatePerformanceStats(go.name, go, st, false);
    notes.Add($"面数 {st.polyCount}，PhysBone {st.physBone?.componentCount}，材质槽 {st.materialCount}（不含 d4rk 的优化，实际上传会更少）");
    trim(); var after = render(1);

    // 只比较两次都画出了人物的像素；正常变化面积很小，整件变色会明显超过
    Func<Color32, bool> back = c => Mathf.Abs(c.r - bg.r * 255) < 3 && Mathf.Abs(c.g - bg.g * 255) < 3 && Mathf.Abs(c.b - bg.b * 255) < 3;
    Func<Color32, float> lum = c => .2126f * c.r + .7152f * c.g + .0722f * c.b;
    var names = new[] { "正面", "背面", "上半身", "腿部" }; var rates = new List<string>(); var worst = 0f;
    for (var i = 0; i < views.Length; i++) {
        int body = 0, dark = 0, tint = 0;
        for (var k = 0; k < before[i].Length; k++) {
            Color32 a = before[i][k], b = after[i][k]; if (back(a) || back(b)) continue; body++;
            if (lum(a) - lum(b) > 60) dark++; else if (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > 120) tint++;
        }
        var d = 100f * dark / Mathf.Max(1, body); var t = 100f * tint / Mathf.Max(1, body); worst = Mathf.Max(worst, d + t); rates.Add($"{names[i]} 变暗 {d:0.0}% 变色 {t:0.0}%");
    }
    (worst > 5 ? problems : notes).Add((worst > 5 ? "构建后颜色和编辑时不同: " : "构建前后颜色: ") + string.Join("，", rates));

    var ps = desc.expressionParameters; if (ps) { var cost = ps.CalcTotalCost(); (cost > VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters.MAX_PARAMETER_COST ? problems : notes).Add($"同步参数 {cost}/{VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters.MAX_PARAMETER_COST} bit"); }
    cam.targetTexture = null; sheet.Apply(); System.IO.File.WriteAllBytes(output, sheet.EncodeToPNG());
    return new { image = output, problems, notes, seconds = Math.Round(watch.Elapsed.TotalSeconds, 1) };
} finally {
    UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
    foreach (var o in trash.Concat(new UnityEngine.Object[] { rt, sheet, shot })) UnityEngine.Object.DestroyImmediate(o);
    var clear = typeof(UnityEditor.SceneManagement.EditorSceneManager).GetMethod("ClearSceneDirtiness", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
    foreach (var s in clean) if (s.isDirty) clear?.Invoke(null, new object[] { s });
}
