// 多个脚本共用的部分，由 run.sh 放在脚本前面。在独立的预览场景里摆放、烘焙和截图，不改动打开的场景。
// 注意: RenderSettings 属于用户打开的场景，不要在脚本里修改。
Func<string, string[]> list = k => args[k] == null ? new string[0] : ((string)args[k]).Split('|').Select(x => x.Trim()).Where(x => x != "").ToArray();
Func<string, bool> flag = k => args[k] != null && (bool)args[k];
Func<string, GameObject> load = p => AssetDatabase.LoadAssetAtPath<GameObject>(p) ?? throw new Exception("找不到 prefab: " + p);
var trash = new List<UnityEngine.Object>(); Scene scene = default; Camera cam = null; RenderTexture rt = null;
var hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
// 脚本占用编辑器的主线程，卡住时用户只能强制关闭 Unity。耗时的循环里都要调用 guard，超时后报错退出，stage 会清理现场
var clock = System.Diagnostics.Stopwatch.StartNew(); Action guard = () => { if (clock.Elapsed.TotalSeconds > 180) throw new Exception("运行超过 3 分钟，已停止"); };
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
var pressed = new List<string>(); var extra = new List<string>(); var removable = new HashSet<Transform>();   // removable 是菜单开关能脱掉的部件。有的脚本会同时摆放两个 avatar，所以一直累加，不清空
Func<GameObject> place = () => {
    pressed.Clear(); var go = (GameObject)PrefabUtility.InstantiatePrefab(load((string)args["path"]), scene);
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
// 材质在某个 UV 处的不透明度。名字带 Transparent 的材质经常实际上是不透明的，所以读取贴图，不按名字判断
var alphas = new Dictionary<Material, Func<Vector2, float>>();
Func<Material, Func<Vector2, float>> opacity = mat => {
    if (!mat) return _ => 1; if (alphas.TryGetValue(mat, out var known)) return known;
    var mode = mat.shader.name.Contains("Multi") && mat.HasProperty("_TransparentMode") ? mat.GetFloat("_TransparentMode") : mat.shader.name.Contains("Cutout") ? 1 : mat.shader.name.Contains("Transparent") ? 2 : 0;
    if (mode == 0) return alphas[mat] = _ => 1;
    Func<string, Func<Vector2, Color>> read = name => {
        var t = mat.HasProperty(name) ? mat.GetTexture(name) : null; if (!t) return _ => Color.white; int w = Mathf.Min(t.width, 1024), h = Mathf.Min(t.height, 1024);
        var small = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear); Graphics.Blit(t, small);
        var copy = new Texture2D(w, h, TextureFormat.RGBA32, false, true); RenderTexture.active = small; copy.ReadPixels(new Rect(0, 0, w, h), 0, 0); RenderTexture.active = null;
        RenderTexture.ReleaseTemporary(small);
        var px = copy.GetPixels32(); UnityEngine.Object.DestroyImmediate(copy); return u => px[Mathf.Min((int)(Mathf.Repeat(u.x, 1) * w), w - 1) + Mathf.Min((int)(Mathf.Repeat(u.y, 1) * h), h - 1) * w];
    };
    var main2 = read("_MainTex"); var tint = mat.HasProperty("_Color") ? mat.GetColor("_Color").a : 1;
    Vector2 tile = mat.HasProperty("_MainTex") ? mat.GetTextureScale("_MainTex") : Vector2.one, shift = mat.HasProperty("_MainTex") ? mat.GetTextureOffset("_MainTex") : Vector2.zero;
    var masked = mat.HasProperty("_AlphaMaskMode") ? (int)mat.GetFloat("_AlphaMaskMode") : 0; var mask2 = masked > 0 ? read("_AlphaMask") : null;
    float gain = masked > 0 ? mat.GetFloat("_AlphaMaskScale") : 1, bias = masked > 0 ? mat.GetFloat("_AlphaMaskValue") : 0; var cutoff = mat.HasProperty("_Cutoff") ? mat.GetFloat("_Cutoff") : .5f;
    return alphas[mat] = u => {
        u = Vector2.Scale(u, tile) + shift; var a = main2(u).a * tint;
        if (masked > 0) { var m = Mathf.Clamp01(mask2(u).r * gain + bias); a = masked == 1 ? m : masked == 2 ? a * m : masked == 3 ? Mathf.Clamp01(a + m) : Mathf.Clamp01(a - m); }
        return mode == 1 ? (a >= cutoff ? 1 : 0) : a;
    };
};
// 一个材质槽里每个三角形的不透明度。least 接近 1 时完全挡住后面；most 接近 1 而 least 较低时是蕾丝这类镂空
Func<SkinnedMeshRenderer, int, (float least, float most)[]> solid = (s, k) => {
    var t = s.sharedMesh.GetTriangles(k); var f = opacity(k < s.sharedMaterials.Length ? s.sharedMaterials[k] : null); var uv = s.sharedMesh.uv; if (uv.Length == 0) return Enumerable.Repeat((1f, 1f), t.Length / 3).ToArray();
    return Enumerable.Range(0, t.Length / 3).Select(i => {
        Vector2 a = uv[t[i * 3]], b = uv[t[i * 3 + 1]], c = uv[t[i * 3 + 2]], m = (a + b + c) / 3;
        float x = f(m), y = f(Vector2.Lerp(m, a, .8f)), z = f(Vector2.Lerp(m, b, .8f)), w = f(Vector2.Lerp(m, c, .8f)); return (Mathf.Min(x, y, Mathf.Min(z, w)), Mathf.Max(x, y, Mathf.Max(z, w)));
    }).ToArray();
};
// 让构建后的 avatar 换姿势。前 posed 个是固定姿势，到 still 为止是原始姿势加上菜单滑杆能调到的体型，后面是身体随物理晃动、压扁和拉伸；region 把骨骼对应到人形骨骼名，用于报告位置
Func<GameObject, HashSet<Transform>, (string[] moves, int posed, int still, Action<int> strike, Func<Transform, string> region)> motion = (go, bodyBones) => {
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
        // 贴近胸部的布料常常有一部分跟着腰，只有躯干弯曲时才会和皮肤错开
        ("弯腰坐下", new[] { ("* Arm Down-Up", -.5f), ("* Upper Leg Front-Back", -.6f), ("* Lower Leg Stretch", -.1f), ("Spine Front-Back", -.8f), ("Chest Front-Back", -.8f) }),
    };
    // 由 PhysBone 或约束带动的躯干部位，例如胸部。转动最外层被带动的骨骼：衣服经常绑在外层、身体绑在内层，只转内层会误报
    var chains = go.GetComponentsInChildren<VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBone>(true).Select(p => (p, top: p.rootTransform ? p.rootTransform : p.transform)).ToArray();
    var ties = go.GetComponentsInChildren<VRC.Dynamics.VRCConstraintBase>(true).Select(c => (c, to: c.TargetTransform ? c.TargetTransform : c.transform)).ToArray();
    var driven = new HashSet<Transform>(physBones(go).Concat(ties.Select(x => x.to)));
    Func<Transform, Transform> outer = b => { Transform top = null; for (var t = b; t && !human.ContainsKey(t); t = t.parent) if (driven.Contains(t)) top = t; return top && new[] { "Hips", "Spine", "Chest", "UpperChest" }.Contains(region(b)) ? top : null; };
    // marshmallow PB 这类工具用另一条 PhysBone 链通过约束带动骨骼：绕链的根部摆动，同时沿这个方向拉伸和压扁
    var roots = bodyBones.Select(outer).Where(t => t).Distinct().Select(t => {
        var from = ties.Where(x => x.to == t && (x.c is VRC.SDK3.Dynamics.Constraint.Components.VRCPositionConstraint || x.c is VRC.SDK3.Dynamics.Constraint.Components.VRCParentConstraint)).SelectMany(x => Enumerable.Range(0, x.c.Sources.Count).Select(i => x.c.Sources[i].SourceTransform)).Where(x => x).ToArray();
        var chain = chains.Where(x => from.Any(y => y.IsChildOf(x.top)) && (x.p.limitType == VRC.Dynamics.VRCPhysBoneBase.LimitType.None || x.p.maxAngleX > 1)).OrderByDescending(x => x.p.maxStretch + x.p.maxSquish > 0).ThenBy(x => x.top.GetComponentsInParent<Transform>(true).Length).FirstOrDefault();
        var pivot = chain.p ? chain.top.position : t.position; var far = Vector3.Distance(pivot, t.position) > .005f; var up = t.parent;
        var way = Quaternion.Inverse(t.rotation) * (t.position - pivot); var axis = Mathf.Abs(way.x) > Mathf.Abs(way.y) && Mathf.Abs(way.x) > Mathf.Abs(way.z) ? Vector3.right : Mathf.Abs(way.y) > Mathf.Abs(way.z) ? Vector3.up : Vector3.forward;
        return (t, far, pivot: up.InverseTransformPoint(pivot), at: t.localPosition, turn: t.localRotation, size: t.localScale, turned: Quaternion.Inverse(up.rotation) * go.transform.rotation, side: go.transform.InverseTransformPoint(t.position).x < 0 ? -1 : 1, axis, scaled: far && ties.Any(x => x.to == t && x.c is VRC.SDK3.Dynamics.Constraint.Components.VRCScaleConstraint),
            limit: chain.p && chain.p.limitType != VRC.Dynamics.VRCPhysBoneBase.LimitType.None ? Mathf.Clamp(chain.p.maxAngleX, 15, 45) : 35, stretch: far ? chain.p.maxStretch : 0, squish: far ? chain.p.maxSquish : 0);
    }).ToArray();
    // 菜单滑杆能改变的体型：同一个剪辑里数值会变化的形态键，取每个关键帧的组合
    var slim = new List<(string name, bool sways, (SkinnedMeshRenderer s, int i, float w)[] set)>(); var known = new HashSet<string>(); var usual = new Dictionary<(SkinnedMeshRenderer, int), float>();
    foreach (var layer in go.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>().baseAnimationLayers.Where(l => l.animatorController)) foreach (var clip in layer.animatorController.animationClips.Distinct()) {
        var curves = AnimationUtility.GetCurveBindings(clip).Where(b => b.type == typeof(SkinnedMeshRenderer) && b.propertyName.StartsWith("blendShape.")).Select(b => {
            var s = go.transform.Find(b.path)?.GetComponent<SkinnedMeshRenderer>();
            return (s, i: s && s.sharedMesh ? s.sharedMesh.GetBlendShapeIndex(b.propertyName.Substring(11)) : -1, c: AnimationUtility.GetEditorCurve(clip, b));
        }).Where(x => x.i >= 0).ToArray();
        var changing = curves.Where(x => x.c.keys.Select(k => k.value).Distinct().Count() > 1).ToArray(); var times = changing.SelectMany(x => x.c.keys.Select(k => k.time)).Distinct().ToArray(); if (times.Length < 2 || times.Length > 5) continue;
        var body = changing.Where(x => x.s.transform.parent == go.transform).Select(x => {
            var m = main(x.s); var d = new Vector3[m.Length]; x.s.sharedMesh.GetBlendShapeFrameVertices(x.i, x.s.sharedMesh.GetBlendShapeFrameCount(x.i) - 1, d, null, null);
            return Enumerable.Range(0, d.Length).Where(i => d[i].sqrMagnitude > 1e-6f && m[i] && bodyBones.Contains(m[i])).Select(i => m[i]).Distinct().ToArray();
        }).SelectMany(x => x).Distinct().ToArray();
        if (body.Length == 0) continue;
        foreach (var time in times) {
            var set = curves.Select(x => (x.s, x.i, w: x.c.Evaluate(time))).ToArray(); var off = set.Where(x => Mathf.Abs(x.s.GetBlendShapeWeight(x.i) - x.w) > 1).ToArray();
            if (off.Length == 0 || !known.Add(string.Join("|", set.Select(x => x.s.name + x.i + ":" + x.w.ToString("0")).OrderBy(x => x, StringComparer.Ordinal)))) continue;
            foreach (var x in set) usual[(x.s, x.i)] = x.s.GetBlendShapeWeight(x.i);
            var said = off.Where(x => x.s.transform.parent == go.transform).Select(x => x.s.sharedMesh.GetBlendShapeName(x.i) + " " + x.w.ToString("0")).Distinct();
            slim.Add((string.Join("、", said), body.Any(b => roots.Any(r => b.IsChildOf(r.t))), set));
        }
    }
    // amount 为正时拉伸，为负时压扁。相对于物理允许的上限
    var sway = new List<(string name, Vector2 tilt, bool mirror, float amount)>(); if (roots.Length > 0) {
        for (var i = 0; i < 8; i++) sway.Add(("晃动", new Vector2(Mathf.Cos(i * Mathf.PI / 4), Mathf.Sin(i * Mathf.PI / 4)), false, 0)); sway.Add(("晃动", new Vector2(0, -1), true, 0)); sway.Add(("晃动", new Vector2(0, 1), true, 0));
        if (roots.Any(r => r.stretch + r.squish > 0)) sway.AddRange(new[] { ("拉伸", Vector2.zero, false, 1f), ("压扁", Vector2.zero, false, -1f), ("压扁", Vector2.zero, false, -.5f), ("拉伸", new Vector2(-.85f, 0), false, .8f), ("压扁", new Vector2(.7f, 0), false, -.6f), ("压扁", new Vector2(0, -.7f), true, -.6f) });
    }
    var some = Enumerable.Range(0, sway.Count).Where(i => i == 0 || i == 1 || i == 4 || i == 8 || i == 9 || i == 11 || i == 14).ToArray(); var all = new List<(string name, int pose, int slim, int sway)>();
    for (var i = 0; i < poses.Length; i++) all.Add((poses[i].Item1, i, -1, -1)); for (var i = 0; i < slim.Count; i++) all.Add((slim[i].name, 0, i, -1)); var still = all.Count;
    for (var i = 0; i < sway.Count; i++) all.Add((sway[i].name, 0, -1, i));
    for (var i = 0; i < slim.Count; i++) if (slim[i].sways) foreach (var k in some) all.Add((slim[i].name + " 时" + sway[k].name, 0, i, k));
    foreach (var p in new[] { 1, 5, 6 }) foreach (var k in some) all.Add((poses[p].Item1 + "时" + sway[k].name, p, -1, k));
    Action<int> strike = p => {
        var now = all[p]; var q = new HumanPose { bodyPosition = rest.bodyPosition, bodyRotation = rest.bodyRotation, muscles = (float[])rest.muscles.Clone() };
        foreach (var (n, v) in poses[now.pose].Item2) foreach (var side in n.StartsWith("*") ? new[] { "Left" + n.Substring(1), "Right" + n.Substring(1) } : new[] { n }) q.muscles[index[side]] = v;
        handler.SetHumanPose(ref q); foreach (var x in usual) x.Key.Item1.SetBlendShapeWeight(x.Key.Item2, x.Value); if (now.slim >= 0) foreach (var x in slim[now.slim].set) x.s.SetBlendShapeWeight(x.i, x.w);
        var move = now.sway < 0 ? ("", Vector2.zero, false, 0f) : sway[now.sway];
        foreach (var r in roots) {
            var spin = Quaternion.AngleAxis(move.Item2.x * r.limit, r.turned * Vector3.right) * Quaternion.AngleAxis(move.Item2.y * r.limit * (move.Item3 ? r.side : 1), r.turned * Vector3.up); var a = move.Item4;
            r.t.localPosition = r.pivot + spin * (r.at - r.pivot) * (1 + (a > 0 ? a * r.stretch : a * r.squish * .85f)); r.t.localRotation = (r.far ? Quaternion.Slerp(Quaternion.identity, spin, .6f) : spin) * r.turn;
            r.t.localScale = !r.scaled ? r.size : Vector3.Scale(r.size, Vector3.one + (a > 0 ? Vector3.one * -.09f + r.axis * .21f : Vector3.one * .3f - r.axis * .39f) * Mathf.Abs(a));   // marshmallow 的缩放约束大致在这个范围里变化
        }
    };
    return (all.Select(x => x.name).ToArray(), poses.Length, still, strike, region);
};
// 逐像素检查身体露在外面的部分。每个姿势用一百个方向的平行投影，再加上衣服附近的广角镜头，包括裙子里面、领口旁边。只有 part、不能脱掉的衣服和脸算作遮挡，裙摆、头发等会大幅摆动的部分不算；part 为 null 时算上现在显示的全部衣服。
// focus 是要看的三角形，为 null 时看整个 part。每个镜头调用一次 report(姿势, 从哪个方向看, 面积)，面积以平方毫米为单位，键是三角形编号加 1，皮肤正穿出衣服的位置为负数。
// drop 是打算删除的三角形，可以为 null。删除以后那里只会露出衣服内衬或别的皮肤时，键再加上 lining；没有加的表示会看到身体内部，或者直接看穿
const int lining = 4000000;
Action<GameObject, SkinnedMeshRenderer, SkinnedMeshRenderer, HashSet<Transform>, Action<int>, IEnumerable<int>, ICollection<int>, ICollection<int>, Action<int, Vector3, Dictionary<int, int>>> scan = (go, skin, part, swing, strike, poses, focus, drop, report) => {
    var order = poses.ToArray(); if (order.Length == 0) return;   // 身体没有会晃动的部位时，晃动的姿势是空的
    const int wide = 1920, far = 100, close = 100; var head = bone(go, HumanBodyBones.Head); Func<string, string, Material> shader = (name, code) => {
        var x = ShaderUtil.CreateShaderAsset("Shader \"Hidden/" + name + "\" { SubShader { Pass { Cull Off ZWrite On ZTest LEqual CGPROGRAM\n#pragma vertex v\n#pragma fragment f\n#pragma target 4.0\n#include \"UnityCG.cginc\"\nTexture2D _Cloth, _Behind; struct o { float4 p:SV_POSITION; nointerpolation float2 id:TEXCOORD0; float d:TEXCOORD1; };\no v(float4 x:POSITION, float2 u:TEXCOORD0) { o r; r.p = mul(UNITY_MATRIX_VP, float4(x.xyz, 1)); r.id = u; r.d = -mul(UNITY_MATRIX_V, float4(x.xyz, 1)).z; return r; }\n" + code + "\nENDCG } } }", true);
        trash.Add(x); var m = new Material(x) { hideFlags = HideFlags.HideAndDontSave }; trash.Add(m); return m;
    };
    var clothPaint = shader("OutfitCloth", "float4 f(o i, bool face:SV_IsFrontFace):SV_Target { if (!face) discard; return float4(i.id.x, i.d, 0, 1); }");
    // 先看有没有被衣服挡住，再区分身体的内壁和外面。皮肤后面 2.5 厘米内就是衣服的外表面时，说明它穿出来了
    var skinPaint = shader("OutfitSkin", "float f(o i, bool face:SV_IsFrontFace):SV_Target { float2 c = _Cloth.Load(int3(i.p.xy, 0)).xy; if (c.x > 0 && c.y <= i.d) return 0; if (!face) return 1e7; return c.x == 1 && c.y - i.d < .025 ? -i.id.x : i.id.y > 0 && _Behind.Load(int3(i.p.xy, 0)).x == 1 ? i.id.x + 4e6 : i.id.x; }");
    var restPaint = shader("OutfitBehind", "float f(o i, bool face:SV_IsFrontFace):SV_Target { if (i.id.x < 0) return face ? 1 : 2; if (!face) discard; return 1; }");
    var covers = go.GetComponentsInChildren<SkinnedMeshRenderer>().Where(s => s == part || s.enabled && s.sharedMesh && s.sharedMesh.vertexCount > 0 && s.bones.Length > 0 && s != skin && (part ? !removable.Any(t => t && s.transform.IsChildOf(t)) : s.transform.parent != go.transform || main(s).Any(b => b && b.IsChildOf(head)))).ToArray();
    var tris = skin.sharedMesh.triangles;
    var loose = covers.Where(s => main(s).Any(b => b && swing.Contains(b))).ToArray(); strike(order[0]);
    // 裙摆等离摆动的根部 7 厘米以内的部分几乎不动，仍然算作遮挡
    Func<Transform, Vector3> hinge = b => { while (b.parent && swing.Contains(b.parent)) b = b.parent; return b.position; }; var hinges = swing.ToDictionary(b => b, hinge);
    var shells = covers.Select(s => {
        var b = main(s); var place2 = loose.Contains(s) ? points(s) : null; Func<Transform, int, bool> sways = (x, i) => swing.Contains(x) && (place2[i] - hinges[x]).sqrMagnitude > .0049f;
        var all = Enumerable.Range(0, s.sharedMesh.subMeshCount).Select(k => (t: s.sharedMesh.GetTriangles(k), a: solid(s, k), mat: k < s.sharedMaterials.Length ? s.sharedMaterials[k] : null)).ToArray(); var list2 = new List<int>();
        foreach (var (t, a, mat) in all) {
            var twoSided = !mat || !mat.HasProperty("_Cull") || mat.GetFloat("_Cull") != 2;
            for (var i = 0; i < t.Length; i += 3) {
                var x = b.Length > 0 ? b[t[i]] : null; if (a[i / 3].least < .9f || !x || sways(x, t[i]) || x.IsChildOf(head) && s.transform.parent != go.transform) continue; list2.Add(t[i]);
                list2.Add(t[i + 1]); list2.Add(t[i + 2]); if (twoSided) { list2.Add(t[i]); list2.Add(t[i + 2]); list2.Add(t[i + 1]); }
            }
        }
        return list2.ToArray();
    }).ToArray();
    // 衣服的每个面朝外还是朝里（内衬），由最近的皮肤朝向决定
    Func<Vector3, float, Vector3Int> cell = (x, size) => Vector3Int.FloorToInt(x / size); var around = Enumerable.Range(0, 27).Select(i => new Vector3Int(i % 3 - 1, i / 3 % 3 - 1, i / 9 - 1)).ToArray();
    var sides = new List<Vector2>();
    { var v = points(skin); var temp = new Mesh(); skin.BakeMesh(temp, true); var n = temp.normals; UnityEngine.Object.DestroyImmediate(temp); var turn = skin.transform.localToWorldMatrix; var grid = tris.Distinct().GroupBy(i => cell(v[i], .02f)).ToDictionary(g => g.Key, g => g.ToArray());
        for (var k = 0; k < covers.Length; k++) {
            var c = points(covers[k]); var t = shells[k]; var side = new Vector2[t.Length];
            System.Threading.Tasks.Parallel.For(0, t.Length / 3, i => {
                Vector3 a = c[t[i * 3]], b = c[t[i * 3 + 1]], d = c[t[i * 3 + 2]], m = (a + b + d) / 3; var best = 1e9f; var at = -1;
                foreach (var o in around) if (grid.TryGetValue(cell(m, .02f) + o, out var near)) foreach (var j in near) { var e = (v[j] - m).sqrMagnitude; if (e < best) { best = e; at = j; } }
                var id = at >= 0 && Vector3.Dot(Vector3.Cross(b - a, d - a), turn.MultiplyVector(n[at])) < 0 ? 2 : 1; side[i * 3] = side[i * 3 + 1] = side[i * 3 + 2] = new Vector2(id, 0);
            });
            sides.AddRange(side);
        }
        }
    Func<Mesh> big = () => { var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.MarkDynamic(); trash.Add(m); return m; };
    Action<Mesh, Vector3[], Vector2[], int[]> fill = (m, x, u, o) => {
        m.Clear(); m.vertices = x; m.uv = u; m.SetIndices(o, MeshTopology.Triangles, 0, false); m.bounds = new Bounds(Vector3.zero, Vector3.one * 100);
    };
    var dropped = new bool[tris.Length / 3]; if (drop != null) foreach (var i in drop) dropped[i] = true;
    var skinMesh = big(); var clothMesh = big(); var skinIds = Enumerable.Range(0, tris.Length).Select(i => new Vector2(i / 3 + 1, dropped[i / 3] ? 1 : 0)).ToArray(); var clothIds = sides.ToArray();
    var skinOrder = Enumerable.Range(0, tris.Length).ToArray(); var clothOrder = Enumerable.Range(0, clothIds.Length).ToArray();
    var restMesh = big(); var restOf = Enumerable.Range(0, tris.Length).Where(i => !dropped[i / 3]).ToArray(); var restIds = Enumerable.Repeat(new Vector2(-1, 0), restOf.Length).ToArray(); var restOrder = Enumerable.Range(0, restOf.Length).ToArray();
    var depth = new RenderTexture(wide, wide, 24, RenderTextureFormat.RGFloat); var shot = new RenderTexture(wide, wide, 24, RenderTextureFormat.RFloat);
    var behind = new RenderTexture(wide, wide, 24, RenderTextureFormat.RFloat); trash.Add(depth); trash.Add(shot); trash.Add(behind);
    var read = new Texture2D(wide, wide, TextureFormat.RFloat, false, true); trash.Add(read); skinPaint.SetTexture("_Cloth", depth); skinPaint.SetTexture("_Behind", behind);
    var px = new float[wide * wide];
    foreach (var p in order) {
        strike(p); var v = points(skin); var at = tris.Select(i => v[i]).ToArray(); var c = new Vector3[clothIds.Length]; var w = 0; var own = v;
        for (var k = 0; k < covers.Length; k++) { var q = points(covers[k]); if (covers[k] == part) own = q; foreach (var i in shells[k]) c[w++] = q[i]; }
        fill(skinMesh, at, skinIds, skinOrder); fill(clothMesh, c, clothIds, clothOrder); if (drop != null) fill(restMesh, restOf.Select(i => at[i]).ToArray(), restIds, restOrder);
        var box = bounds(focus == null ? own : focus.SelectMany(i => new[] { at[i * 3], at[i * 3 + 1], at[i * 3 + 2] }), Quaternion.identity); var half = box.extents.magnitude + .005f;
        var cols = half < .25f ? 5 : half < .4f ? 3 : 2; var tile = wide / cols;
        // 近处的镜头：离衣服和身体至少 5 厘米的位置，朝向要看的部位。这里要算上裙摆等会摆动的部分
        var full = new HashSet<Vector3Int>(at.Concat(c).Concat(loose.SelectMany(s => points(s))).Select(x => cell(x, .05f))); var random = new System.Random(p + 1);
        Func<float, float> any = r => (float)(random.NextDouble() * 2 - 1) * r; var eyes = new List<(Vector3 from, Quaternion to, bool near)>();
        for (var k = 0; k < far; k++) {
            var y = 1 - (k + .5f) * 2 / far; var a = (k + p * .37f) * 2.39996f; var d = new Vector3(Mathf.Cos(a) * Mathf.Sqrt(1 - y * y), y, Mathf.Sin(a) * Mathf.Sqrt(1 - y * y));
            eyes.Add((box.center + d * 2, Quaternion.LookRotation(-d, Mathf.Abs(y) > .95f ? Vector3.forward : Vector3.up), false));
        }
        for (var k = 0; k < 4000 && eyes.Count < far + close; k++) {
            var x = box.center + new Vector3(any(box.extents.x + .3f), any(box.extents.y + .4f), any(box.extents.z + .3f)); if (around.Any(o => full.Contains(cell(x, .05f) + o))) continue;
            var d = box.center + new Vector3(any(box.extents.x), any(box.extents.y), any(box.extents.z)) * .6f - x;
            eyes.Add((x, Quaternion.LookRotation(d, Mathf.Abs(d.normalized.y) > .95f ? Vector3.forward : Vector3.up), true));
        }
        for (var k = 0; k < eyes.Count; k += cols * cols) {
            guard();
            using (var cb = new UnityEngine.Rendering.CommandBuffer()) {
                foreach (var (target, mesh, paint) in new[] { (depth, clothMesh, clothPaint), (behind, clothMesh, restPaint), (shot, skinMesh, skinPaint) }) {
                    if (target == behind && drop == null) continue; cb.SetRenderTarget(target); cb.ClearRenderTarget(true, true, Color.clear);
                    for (var q = 0; q < cols * cols && k + q < eyes.Count; q++) {
                        var e = eyes[k + q]; cb.SetViewport(new Rect(q % cols * tile, q / cols * tile, tile, tile));
                        cb.SetViewProjectionMatrices(Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(e.from, e.to, Vector3.one).inverse, e.near ? Matrix4x4.Perspective(90, 1, .01f, 5) : Matrix4x4.Ortho(-half, half, -half, half, .01f, 5));
                        cb.DrawMesh(mesh, Matrix4x4.identity, paint); if (target == behind) cb.DrawMesh(restMesh, Matrix4x4.identity, paint);
                    }
                }
                Graphics.ExecuteCommandBuffer(cb);
            }
            RenderTexture.active = shot; read.ReadPixels(new Rect(0, 0, wide, wide), 0, 0, false); read.GetRawTextureData<float>().CopyTo(px); RenderTexture.active = null; var found = new Dictionary<int, int>[Math.Min(cols * cols, eyes.Count - k)];
            System.Threading.Tasks.Parallel.For(0, found.Length, q => {
                var hits = new Dictionary<int, int>(); var wall = 0;
                for (var y = 0; y < tile; y++) for (int i = (q / cols * tile + y) * wide + q % cols * tile, end = i + tile; i < end; i++) {
                    var id = (int)px[i]; if (id == 0) continue; if (id == 10000000) { wall++; continue; } hits[id] = hits.TryGetValue(id, out var sum) ? sum + 1 : 1;
                }
                var e = eyes[k + q]; if (e.near && wall > tile * tile / 200) return;   // 镜头在身体里面
                var size = (e.near ? Vector3.Distance(e.from, box.center) : half) * 2 / tile * 1000; found[q] = hits.ToDictionary(x => x.Key, x => Mathf.Max(1, Mathf.RoundToInt(x.Value * size * size)));
            });
            for (var q = 0; q < found.Length; q++) if (found[q] != null) report(p, (eyes[k + q].from - box.center).normalized, found[q]);
        }
    }
    strike(0);
};
// 从外面能看到的身体三角形，以及它们在全部镜头里累计露出的面积，用来判断哪些部位可以删除
Func<GameObject, SkinnedMeshRenderer, SkinnedMeshRenderer, HashSet<Transform>, Action<int>, int, Dictionary<int, int>> exposed = (go, skin, part, swing, strike, count) => {
    var seen = new Dictionary<int, int>();
    scan(go, skin, part, swing, strike, Enumerable.Range(0, count), null, null, (p, dir, hits) => {
        foreach (var x in hits) if (x.Key > 0) seen[x.Key - 1] = (seen.TryGetValue(x.Key - 1, out var sum) ? sum : 0) + x.Value;
    });
    return seen;
};
