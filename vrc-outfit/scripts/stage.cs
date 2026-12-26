// 多个脚本共用的部分，由 run.sh 放在脚本前面。在独立的预览场景里摆放、烘焙和截图，不改动打开的场景。
// 注意: RenderSettings 属于用户打开的场景，不要在脚本里修改。
Func<string, string[]> list = k => args[k] == null ? new string[0] : ((string)args[k]).Split('|').Select(x => x.Trim()).Where(x => x != "").ToArray();
Func<string, bool> flag = k => args[k] != null && (bool)args[k];
Func<string, GameObject> load = p => AssetDatabase.LoadAssetAtPath<GameObject>(p) ?? throw new Exception("找不到 prefab: " + p);
var trash = new List<UnityEngine.Object>(); Scene scene = default; Camera cam = null; RenderTexture rt = null;
var hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
Action<Action> stage = body => {
    if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Unity 正在 play，请先停止");
    // 部分插件烘焙时会把用户的场景误标记为未保存；只还原运行前没有改动的场景
    var clean = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Where(s => !s.isDirty).ToArray();
    scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
    try {
        var light = EditorUtility.CreateGameObjectWithHideFlags("light", HideFlags.HideAndDontSave, typeof(Light)).GetComponent<Light>(); SceneManager.MoveGameObjectToScene(light.gameObject, scene);
        light.type = LightType.Directional; light.transform.rotation = Quaternion.Euler(30, 200, 0);
        cam = EditorUtility.CreateGameObjectWithHideFlags("cam", HideFlags.HideAndDontSave, typeof(Camera)).GetComponent<Camera>(); SceneManager.MoveGameObjectToScene(cam.gameObject, scene);
        cam.scene = scene; cam.enabled = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.45f, .45f, .48f); cam.fieldOfView = 20; cam.nearClipPlane = .05f; cam.farClipPlane = 50;
        body();
    } finally {
        RenderTexture.active = null; if (cam) cam.targetTexture = null; if (rt) UnityEngine.Object.DestroyImmediate(rt);
        UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
        foreach (var o in trash) if (o) UnityEngine.Object.DestroyImmediate(o);
        var clear = typeof(UnityEditor.SceneManagement.EditorSceneManager).GetMethod("ClearSceneDirtiness", hidden);
        foreach (var s in clean) if (s.isDirty) clear?.Invoke(null, new object[] { s });
    }
};
// 放入 prefab、临时附加的 prefab，并按下指定的开关
var pressed = new List<string>(); var extra = new List<string>(); var removable = new HashSet<Transform>();   // removable 是菜单开关能脱掉的部件
Func<GameObject> place = () => {
    pressed.Clear(); removable.Clear(); var go = (GameObject)PrefabUtility.InstantiatePrefab(load((string)args["path"]), scene);
    foreach (var p in list("add").Concat(extra)) PrefabUtility.UnpackPrefabInstance((GameObject)PrefabUtility.InstantiatePrefab(load(p), go.transform), PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
    PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
    foreach (var name in list("press")) {
        var hits = go.GetComponentsInChildren<nadena.dev.modular_avatar.core.ModularAvatarMenuItem>(true).Where(m => m.name == name).ToArray();
        if (hits.Length == 0) throw new Exception("找不到开关: " + name);
        foreach (var m in hits) { m.isDefault = !m.isDefault; pressed.Add(m.name); }
    }
    foreach (var t in go.GetComponentsInChildren<nadena.dev.modular_avatar.core.ModularAvatarObjectToggle>(true)) foreach (var o in t.Objects) { var hit = o.Object?.Get(t); if (hit) removable.Add(hit.transform); }
    return go;
};
// 只执行到 Transforming 阶段，跳过优化器；assetRootPath 传 null 时 NDMF 不写入临时资产
Action<GameObject> bake = go => {
    // lilycalInventory 的材质统一步骤必须写入资产文件，且只影响光照参数，预览时去掉
    foreach (var c in go.GetComponentsInChildren<Component>(true).Where(c => c && (c.GetType().Namespace ?? "").StartsWith("jp.lilxyzw.lilycalinventory")).ToArray()) UnityEngine.Object.DestroyImmediate(c);
    var run = typeof(nadena.dev.ndmf.AvatarProcessor).GetMethod("ProcessAvatar", hidden, null, new[] { typeof(nadena.dev.ndmf.BuildContext), typeof(nadena.dev.ndmf.BuildPhase), typeof(nadena.dev.ndmf.BuildPhase) }, null);
    run.Invoke(null, new object[] { new nadena.dev.ndmf.BuildContext(go, null), nadena.dev.ndmf.BuildPhase.BuiltInPhases.First(), nadena.dev.ndmf.BuildPhase.Transforming });
    // 部件带有开关时，Modular Avatar 用动画把骨骼缩放设为 NaN 来删除网格，默认删除的骨骼带有权重为 NaN 的约束。预览不播放动画，直接去掉这些三角形
    var gone = new HashSet<Transform>(go.GetComponentsInChildren<VRC.SDK3.Dynamics.Constraint.Components.VRCScaleConstraint>(true).Where(c => float.IsNaN(c.GlobalWeight)).Select(c => c.transform));
    if (gone.Count > 0) foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) {
        var off = new HashSet<int>(s.bones.Select((b, i) => (b, i)).Where(x => x.b && gone.Contains(x.b)).Select(x => x.i)); if (off.Count == 0) continue;
        var mesh = UnityEngine.Object.Instantiate(s.sharedMesh); trash.Add(mesh); var counts = mesh.GetBonesPerVertex(); var weights = mesh.GetAllBoneWeights(); var cut = new bool[mesh.vertexCount];
        for (int v = 0, w = 0; v < cut.Length; v++) for (var k = 0; k < counts[v]; k++, w++) if (off.Contains(weights[w].boneIndex)) cut[v] = true;
        for (var k = 0; k < mesh.subMeshCount; k++) { var t = mesh.GetTriangles(k); mesh.SetTriangles(Enumerable.Range(0, t.Length / 3).Where(i => !cut[t[i * 3]] && !cut[t[i * 3 + 1]] && !cut[t[i * 3 + 2]]).SelectMany(i => new[] { t[i * 3], t[i * 3 + 1], t[i * 3 + 2] }).ToArray(), k); }
        s.sharedMesh = mesh;
    }
};
Func<GameObject, float> eyeHeight = go => (go.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>() ?? throw new Exception("不是 avatar，没有 VRCAvatarDescriptor: " + go.name)).ViewPosition.y;
Func<GameObject, HumanBodyBones, Transform> bone = (go, b) => { var a = go.GetComponent<Animator>(); return a && a.isHuman ? a.GetBoneTransform(b) : null; };
// 部件在当前姿势下的顶点（世界坐标），以及它们在指定朝向下的范围
Func<Renderer, Vector3[]> points = r => {
    Vector3[] v; if (r is SkinnedMeshRenderer s) { if (!s.sharedMesh) return new Vector3[0]; var m = new Mesh(); s.BakeMesh(m, true); v = m.vertices; UnityEngine.Object.DestroyImmediate(m); } else v = r.GetComponent<MeshFilter>()?.sharedMesh?.vertices ?? new Vector3[0];
    var w = r.transform.localToWorldMatrix; return v.Select(x => w.MultiplyPoint3x4(x)).ToArray();
};
Func<IEnumerable<Vector3>, Quaternion, Bounds> bounds = (v, inv) => { var min = Vector3.one * 1e9f; var max = -min; foreach (var x in v) { var y = inv * x; min = Vector3.Min(min, y); max = Vector3.Max(max, y); } var b = new Bounds(); b.SetMinMax(min, max); return b; };
// 从 look 的 yaw 方向拍一张，size 是画面高度（米）
Action<Vector3, float, float> aim = (look, size, yaw) => { cam.transform.position = look + Quaternion.Euler(0, yaw, 0) * Vector3.forward * (size / 2 / Mathf.Tan(cam.fieldOfView / 2 * Mathf.Deg2Rad)); cam.transform.LookAt(look); };
Action<Texture2D, int, int> snap = (sheet, x, y) => { cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt; sheet.ReadPixels(new Rect(0, 0, rt.width, rt.height), x, y); RenderTexture.active = null; };
// 每个顶点权重最大的骨骼
Func<SkinnedMeshRenderer, Transform[]> main = s => { var b = s.bones; return s.sharedMesh.boneWeights.Select(x => x.boneIndex0 < b.Length ? b[x.boneIndex0] : null).ToArray(); };
Func<GameObject, Transform[]> physBones = go => go.GetComponentsInChildren<VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBone>(true).SelectMany(p => (p.rootTransform ? p.rootTransform : p.transform).GetComponentsInChildren<Transform>(true)).ToArray();
// 素体的网格是根物体的直接子物体。去掉脸、头发、耳朵、尾巴，剩下的是身体和内衣。需要在构建之前调用
Func<GameObject, List<SkinnedMeshRenderer>> bodies = go => {
    var head = bone(go, HumanBodyBones.Head); if (!head) throw new Exception("需要 Humanoid 骨骼"); var moving = new HashSet<Transform>(physBones(go));
    return go.transform.Cast<Transform>().Select(t => t.GetComponent<SkinnedMeshRenderer>()).Where(s => s && s.sharedMesh).Where(s => { var m = main(s); return m.Length > 0 && m.Count(b => b && !moving.Contains(b) && !b.IsChildOf(head)) > m.Length * .3f; }).ToList();
};
// 让构建后的 avatar 换姿势。前 still 个是固定姿势，后面是原始姿势加上身体晃动；region 把骨骼对应到人形骨骼名，用于报告位置
Func<GameObject, HashSet<Transform>, (string[] moves, int still, Action<int> strike, Func<Transform, string> region)> motion = (go, bodyBones) => {
    var human = new Dictionary<Transform, string>(); for (var b = HumanBodyBones.Hips; b < HumanBodyBones.LastBone; b++) { var t = bone(go, b); if (t) human[t] = b.ToString(); }
    Func<Transform, string> region = t => { for (; t; t = t.parent) if (human.TryGetValue(t, out var n)) return n; return "?"; };
    var handler = new HumanPoseHandler(go.GetComponent<Animator>().avatar, go.transform); var rest = new HumanPose(); handler.GetHumanPose(ref rest);
    var index = HumanTrait.MuscleName.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i);
    var poses = new[] {
        ("原始姿势", new (string, float)[0]),
        ("放下手臂", new[] { ("* Arm Down-Up", -.7f) }),
        ("举手", new[] { ("* Arm Down-Up", 1f), ("* Shoulder Down-Up", .8f) }),
        ("坐下", new[] { ("* Arm Down-Up", -.5f), ("* Upper Leg Front-Back", -.6f), ("* Lower Leg Stretch", -.1f) }),
        ("下蹲", new[] { ("* Arm Down-Up", -.4f), ("* Upper Leg Front-Back", -1f), ("* Lower Leg Stretch", -.9f), ("Spine Front-Back", -.4f) }),
        ("迈步转身", new[] { ("* Arm Down-Up", -.3f), ("Left Upper Leg Front-Back", -.1f), ("Right Upper Leg Front-Back", 1f), ("Spine Twist Left-Right", .6f), ("Chest Twist Left-Right", .6f) }),
    };
    // 由 PhysBone 或约束带动的躯干部位，例如胸部。转动最外层被带动的骨骼：衣服经常绑在外层、身体绑在内层，只转内层会误报
    var driven = new HashSet<Transform>(physBones(go).Concat(go.GetComponentsInChildren<VRC.Dynamics.VRCConstraintBase>(true).Select(c => c.TargetTransform ? c.TargetTransform : c.transform)));
    Func<Transform, Transform> outer = b => { Transform top = null; for (var t = b; t && !human.ContainsKey(t); t = t.parent) if (driven.Contains(t)) top = t; return top && new[] { "Hips", "Spine", "Chest", "UpperChest" }.Contains(region(b)) ? top : null; };
    var roots = bodyBones.Select(outer).Where(t => t).Distinct().Select(t => (t, r: t.localRotation)).ToArray();
    // 35 度接近 marshmallow PB 等常见设置允许的上限
    var tilts = roots.Length == 0 ? new Vector2[0] : Enumerable.Range(0, 8).Select(i => new Vector2(Mathf.Cos(i * Mathf.PI / 4), Mathf.Sin(i * Mathf.PI / 4)) * 35).ToArray();
    Action<int> strike = p => {
        var q = new HumanPose { bodyPosition = rest.bodyPosition, bodyRotation = rest.bodyRotation, muscles = (float[])rest.muscles.Clone() };
        foreach (var (n, v) in poses[p < poses.Length ? p : 0].Item2) foreach (var side in n.StartsWith("*") ? new[] { "Left" + n.Substring(1), "Right" + n.Substring(1) } : new[] { n }) q.muscles[index[side]] = v;
        handler.SetHumanPose(ref q);
        foreach (var (t, r) in roots) { t.localRotation = r; if (p >= poses.Length) t.rotation = Quaternion.AngleAxis(tilts[p - poses.Length].x, go.transform.right) * Quaternion.AngleAxis(tilts[p - poses.Length].y, go.transform.up) * t.rotation; }
    };
    return (poses.Select(x => x.Item1).Concat(tilts.Select(_ => "身体晃动")).ToArray(), poses.Length, strike, region);
};
// 从外面能看到的身体三角形，以及它们在全部角度里累计露出的像素数（每个像素约 1 毫米宽），用来判断哪些部位可以删除。只有 part、不能脱掉的衣服和脸算作遮挡，裙摆、头发等会摆动的部分不算。
// 给每个三角形涂上不同的颜色，从各个方向平行投影。皮肤正穿出衣服的位置不算开口
Func<GameObject, SkinnedMeshRenderer, SkinnedMeshRenderer, HashSet<Transform>, Action<int>, int, Dictionary<int, int>> exposed = (go, skin, part, swing, strike, count) => {
    const int px = 512, views = 90; var seen = new Dictionary<int, int>(); var layer = cam.cullingMask; var back = cam.backgroundColor; var old = rt; var physics = scene.GetPhysicsScene(); var head = bone(go, HumanBodyBones.Head);
    rt = new RenderTexture(px, px, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point }; var view = new Texture2D(px, px, TextureFormat.RGBA32, false, true); trash.Add(view);
    var paint = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave }; trash.Add(paint); paint.SetInt("_Cull", 2); paint.SetInt("_ZWrite", 1); paint.SetInt("_ZTest", 4);
    var flat = EditorUtility.CreateGameObjectWithHideFlags("flat", HideFlags.HideAndDontSave, typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider)); SceneManager.MoveGameObjectToScene(flat, scene); flat.layer = 31; flat.GetComponent<MeshRenderer>().sharedMaterial = paint; var collider = flat.GetComponent<MeshCollider>();
    var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; trash.Add(mesh); var solid = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; trash.Add(solid); var temp = new Mesh(); trash.Add(temp);
    cam.cullingMask = 1 << 31; cam.allowMSAA = false; cam.allowHDR = false; cam.backgroundColor = Color.clear; cam.orthographic = true;
    var covers = go.GetComponentsInChildren<SkinnedMeshRenderer>().Where(s => s == part || s.enabled && s.sharedMesh && s.sharedMesh.vertexCount > 0 && s.bones.Length > 0 && s != skin && !removable.Any(t => t && s.transform.IsChildOf(t))).ToArray();
    var tris = skin.sharedMesh.triangles; var shells = covers.Select(s => {
        var b = main(s); var list2 = new List<int>();
        for (var k = 0; k < s.sharedMesh.subMeshCount; k++) {
            var mat = k < s.sharedMaterials.Length ? s.sharedMaterials[k] : null; if (mat && mat.shader.name.Contains("Transparent")) continue; var t = s.sharedMesh.GetTriangles(k); var twoSided = !mat || !mat.HasProperty("_Cull") || mat.GetFloat("_Cull") != 2;
            for (var i = 0; i < t.Length; i += 3) { var x = b.Length > 0 ? b[t[i]] : null; if (!x || swing.Contains(x) || x.IsChildOf(head) && s.transform.parent != go.transform) continue; list2.Add(t[i]); list2.Add(t[i + 1]); list2.Add(t[i + 2]); if (twoSided) { list2.Add(t[i]); list2.Add(t[i + 2]); list2.Add(t[i + 1]); } }
        }
        return list2.ToArray();
    }).ToArray();
    var total = tris.Length + shells.Sum(x => x.Length); var colors = new Color32[total]; for (var i = 0; i < total; i++) { var id = i < tris.Length ? i / 3 + 1 : 0; colors[i] = new Color32((byte)id, (byte)(id >> 8), (byte)(id >> 16), 255); } var order = Enumerable.Range(0, total).ToArray(); var at = new Vector3[total];
    for (var p = 0; p < count; p++) {
        strike(p); var v = points(skin); for (var i = 0; i < tris.Length; i++) at[i] = v[tris[i]]; var w = tris.Length; var own = new Vector3[0];
        for (var k = 0; k < covers.Length; k++) { var c = points(covers[k]); if (covers[k] == part) own = c; foreach (var i in shells[k]) at[w++] = c[i]; }
        mesh.Clear(); mesh.vertices = at; mesh.colors32 = colors; mesh.triangles = order; flat.GetComponent<MeshFilter>().sharedMesh = mesh; var box = bounds(own, Quaternion.identity); cam.orthographicSize = box.extents.magnitude;
        // 这个姿势里穿出 part 的顶点，以及它们周围 1.2 厘米
        solid.Clear(); solid.vertices = own; solid.triangles = part.sharedMesh.triangles; collider.sharedMesh = null; collider.sharedMesh = solid; Physics.SyncTransforms(); skin.BakeMesh(temp, true); var n = temp.normals; var turn = skin.transform.localToWorldMatrix; box.Expand(.05f);
        var poking = Enumerable.Range(0, v.Length).Where(i => box.Contains(v[i])).Where(i => { var u = turn.MultiplyVector(n[i]).normalized; return !collider.Raycast(new Ray(v[i] + u * .03f, -u), out _, .03f) && collider.Raycast(new Ray(v[i], -u), out _, .012f); }).Select(i => v[i]).ToArray();
        var skip = new HashSet<int>(); if (poking.Length > 0) for (var i = 0; i < tris.Length; i += 3) if (box.Contains(at[i]) && poking.Any(q => (q - at[i]).sqrMagnitude < .000144f)) skip.Add(i / 3);
        for (var k = 0; k < views; k++) {
            var y = 1 - (k + .5f) * 2 / views; var a = (k + p * .37f) * 2.39996f; var dir = new Vector3(Mathf.Cos(a) * Mathf.Sqrt(1 - y * y), y, Mathf.Sin(a) * Mathf.Sqrt(1 - y * y)); cam.transform.position = box.center + dir * 5; cam.transform.LookAt(box.center); snap(view, 0, 0);
            foreach (var q in view.GetPixels32()) { var id = q.r | q.g << 8 | q.b << 16; if (id > 0) seen[id - 1] = (seen.TryGetValue(id - 1, out var sum) ? sum : 0) + (skip.Contains(id - 1) ? 0 : 1); }
        }
    }
    strike(0); UnityEngine.Object.DestroyImmediate(flat); UnityEngine.Object.DestroyImmediate(rt); rt = old; cam.targetTexture = null; cam.cullingMask = layer; cam.backgroundColor = back; cam.orthographic = false; cam.allowMSAA = true; return seen;
};
