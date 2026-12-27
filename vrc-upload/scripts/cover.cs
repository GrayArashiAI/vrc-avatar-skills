// 需要 stage.cs。在 play 模式里拍封面用的透明底图片，这样头发和裙摆有物理效果。
// play 从只有相机和灯光的临时场景开始，不运行也不修改用户打开的场景。
// 参数: step = open | place | try | shoot | close
//   open   记录 play 设置并建立临时场景。之后用 isuzu-unity-cli call play_mode_play 进入 play
//   place  avatars = 形象 prefab 的路径|…，copies = 每个形象放几个，默认 1。试姿势时放 5 个会更快
//   try    name = 形象，anims = 动画或文件夹|…，out = 输出文件夹。每个姿势拍一张小图，用来挑选
//   shoot  name = 形象，out = 图片路径。不写 anim 时保持现在的姿势，只换镜头
//          anim = 动画的路径，muscle = "肌肉=数值|…"，数值写成 ~0.2 或 ~-0.2 时在原来的基础上增减
//          face = "形态键=数值|…"，没有写的形态键恢复成形象原来的数值
//          size = 画面高度（米），默认是视线高度的一半。y = 画面中心比头部骨骼高多少米，yaw = 从哪个方向拍，pitch = 镜头比画面中心高多少度
//          light = "俯角,方向,强度,环境光"，settle = 等待物理静止的秒数
//   close  退出 play 之后运行。还原 play 设置，删除临时场景
const string TempScene = "Assets/vrc-cover-temp.unity"; const string Key = "vrc-cover.";
const string Saved = "Library/vrc-cover-play.txt";   // 原来的 play 设置。存成文件，Unity 中途崩溃后也能还原
string Arg(string k) => args[k] == null ? "" : args[k].ToString();
float Num(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
float Opt(string k, float d) => Arg(k) == "" ? d : Num(Arg(k));
Scene[] Opened() => Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Where(s => s.isLoaded && !s.path.StartsWith("Packages/")).ToArray();
SkinnedMeshRenderer Face(GameObject go) {
    var d = go.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>(); if (d && d.VisemeSkinnedMesh) return d.VisemeSkinnedMesh;
    return go.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => s.name == "Body") ?? throw new Exception("找不到脸部网格: " + go.name);
}
GameObject[] Placed() => SceneManager.GetActiveScene().GetRootGameObjects().Where(g => g.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>()).ToArray();
GameObject[] Copies(string name) { var r = Placed().Where(g => g.name == name || g.name.StartsWith(name + "#")).ToArray(); return r.Length > 0 ? r : throw new Exception($"没有放入 {name}。已有: {string.Join(", ", Placed().Select(g => g.name))}"); }
void SetFace(GameObject go) {
    var face = Face(go); var was = SessionState.GetString(Key + "face." + go.name, "").Split(','); for (var i = 0; i < face.sharedMesh.blendShapeCount && i < was.Length; i++) if (was[i] != "") face.SetBlendShapeWeight(i, Num(was[i]));
    foreach (var f in list("face")) { var kv = f.Split('='); var i = face.sharedMesh.GetBlendShapeIndex(kv[0]); if (i < 0) throw new Exception("没有形态键: " + kv[0]); face.SetBlendShapeWeight(i, Num(kv[1])); }
}
// 从现在的姿势慢慢过渡到目标姿势，让 PhysBone 自然跟上，再等它静止。直接切换姿势时头发和裙摆会乱飞
async System.Threading.Tasks.Task Pose((GameObject go, AnimationClip clip)[] jobs, float settle) {
    var all = new List<(HumanPoseHandler hp, HumanPose from, HumanPose to)>();
    try {
        foreach (var (go, clip) in jobs) {
            var an = go.GetComponent<Animator>(); var pos = go.transform.position; var rot = go.transform.rotation; var hp = new HumanPoseHandler(an.avatar, go.transform); var from = new HumanPose(); var to = new HumanPose(); all.Add((hp, from, to));
            hp.GetHumanPose(ref from); clip.SampleAnimation(go, 0); go.transform.SetPositionAndRotation(pos, rot); hp.GetHumanPose(ref to); SetFace(go);   // 姿势动画可能自带表情，所以之后再设置表情
            // GetHumanPose 返回世界坐标，SetHumanPose 会再加一次根物体的位置
            from.bodyPosition -= pos / an.humanScale; to.bodyPosition -= pos / an.humanScale;
            foreach (var m in list("muscle")) { var kv = m.Split('='); var i = Array.IndexOf(HumanTrait.MuscleName, kv[0]); if (i < 0) throw new Exception("没有肌肉: " + kv[0]); to.muscles[i] = kv[1][0] == '~' ? to.muscles[i] + Num(kv[1].Substring(1)) : Num(kv[1]); }
            all[all.Count - 1] = (hp, from, to);
        }
        Time.captureFramerate = 60; var now = new HumanPose { muscles = new float[HumanTrait.MuscleCount] };
        for (var k = 1; k <= 60; k++) {
            guard(); var e = Mathf.SmoothStep(0, 1, k / 60f);
            foreach (var (hp, from, to) in all) { for (var i = 0; i < now.muscles.Length; i++) now.muscles[i] = Mathf.Lerp(from.muscles[i], to.muscles[i], e); now.bodyPosition = Vector3.Lerp(from.bodyPosition, to.bodyPosition, e); now.bodyRotation = Quaternion.Slerp(from.bodyRotation, to.bodyRotation, e); hp.SetHumanPose(ref now); }
            await McpSnippet.Frames(1);
        }
    } finally { foreach (var x in all) x.hp.Dispose(); }
    await McpSnippet.Frames((int)(settle * 60) + 3);
}
AnimationClip Clip(string p) { var c = AssetDatabase.LoadAssetAtPath<AnimationClip>(p) ?? throw new Exception("找不到动画: " + p); return c.isHumanMotion ? c : throw new Exception("不是 Humanoid 动画: " + p); }
// size 和 y 的默认值按视线高度的比例计算，不同身高的形象取景相同
Vector3 Frame(GameObject go, float size, float y) {
    var eye = eyeHeight(go); size *= eye; y *= eye; var look = bone(go, HumanBodyBones.Head).position + Vector3.up * Opt("y", y);
    cam.transform.position = look + Quaternion.Euler(-Opt("pitch", 0), Opt("yaw", 0), 0) * Vector3.forward * (Opt("size", size) / 2 / Mathf.Tan(cam.fieldOfView / 2 * Mathf.Deg2Rad)); cam.transform.LookAt(look); return look;
}
void Light() {
    var v = (Arg("light") == "" ? "35,215,0.95,0.6" : Arg("light")).Split(',').Select(Num).ToArray(); var l = GameObject.Find("Light").GetComponent<Light>();
    l.transform.rotation = Quaternion.Euler(v[0], v[1], 0); l.intensity = v[2]; RenderSettings.ambientLight = new Color(v[3], v[3], v[3]);
}

var step = Arg("step");
if (step == "open") {
    if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) throw new Exception("Unity 正在 play 或编译，请稍后再运行");
    var unsaved = Opened().Where(s => s.isDirty || s.path == "").Select(s => s.name == "" ? "未命名场景" : s.name).ToArray(); if (unsaved.Length > 0) throw new Exception("场景有未保存的改动，请用户先保存: " + string.Join(", ", unsaved));
    if (!System.IO.File.Exists(Saved)) {
        var start = UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene;
        System.IO.File.WriteAllLines(Saved, new[] { EditorSettings.enterPlayModeOptionsEnabled.ToString(), ((int)EditorSettings.enterPlayModeOptions).ToString(), start ? AssetDatabase.GetAssetPath(start) : "" });
    }
    var active = SceneManager.GetActiveScene(); var s = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Additive);
    try {
        SceneManager.SetActiveScene(s); RenderSettings.skybox = null; RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        var l = new GameObject("Light").AddComponent<Light>(); l.type = LightType.Directional;
        var c = new GameObject("Cam").AddComponent<Camera>(); c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(.45f, .45f, .48f); c.fieldOfView = 26; c.nearClipPlane = .05f; c.farClipPlane = 15;
        if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(s, TempScene)) throw new Exception("临时场景没有保存");
    } finally { SceneManager.SetActiveScene(active); UnityEditor.SceneManagement.EditorSceneManager.CloseScene(s, true); }
    // 重新加载脚本会清掉 SDK 面板的登录状态，所以关闭。场景需要重新加载，否则 play 不会从临时场景开始
    EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
    UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(TempScene);
    return "可以进入 play";
}
if (step == "close") {
    if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("请先退出 play: isuzu-unity-cli call play_mode_stop");
    var restored = System.IO.File.Exists(Saved);
    if (restored) {
        var old = System.IO.File.ReadAllLines(Saved); UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene = old[2] == "" ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(old[2]);
        EditorSettings.enterPlayModeOptions = (EnterPlayModeOptions)int.Parse(old[1]); EditorSettings.enterPlayModeOptionsEnabled = bool.Parse(old[0]);
        System.IO.File.Delete(Saved); AssetDatabase.SaveAssets();   // 进入 play 时 Unity 已经把临时的 play 设置写进文件，这里写回原来的
    }
    AssetDatabase.DeleteAsset(TempScene);
    return new { restored, scenes = Opened().Select(s => s.path + (s.isDirty ? "（有未保存的改动）" : "")).ToArray() };
}
if (!EditorApplication.isPlaying || SceneManager.GetActiveScene().path != TempScene) throw new Exception("请先运行 step=open，再进入 play");
if (step == "place") {
    var done = new List<string>(); scene = SceneManager.GetActiveScene();
    foreach (var path in list("avatars")) for (var k = 0; k < (int)Opt("copies", 1); k++) {
        guard(); var name = System.IO.Path.GetFileNameWithoutExtension(path) + (k == 0 ? "" : "#" + (k + 1)); foreach (var old in Placed().Where(g => g.name == name)) UnityEngine.Object.DestroyImmediate(old);
        var x = Placed().Select(g => g.transform.position.x + 20).DefaultIfEmpty(0).Max();   // 间隔大于镜头的距离，其他形象不会入镜
        var go = (GameObject)PrefabUtility.InstantiatePrefab(load(path), scene); PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = name; bake(go); go.transform.position = new Vector3(x, 0, 0);
        var an = go.GetComponent<Animator>(); if (!an || !an.isHuman) throw new Exception("需要 Humanoid 骨骼: " + name); an.runtimeAnimatorController = null; an.applyRootMotion = false; an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        // 部分网格的显示范围固定在原来的位置，形象移动后会整个消失。Modular Avatar 用 NaN 隐藏的骨骼不能重新计算范围
        foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.updateWhenOffscreen = !s.bones.Any(b => b && b.name.StartsWith("NaNimated"));
        var face = Face(go); SessionState.SetString(Key + "face." + name, string.Join(",", Enumerable.Range(0, face.sharedMesh.blendShapeCount).Select(i => face.GetBlendShapeWeight(i).ToString(System.Globalization.CultureInfo.InvariantCulture)))); done.Add(name);
    }
    return done;
}
cam = GameObject.Find("Cam").GetComponent<Camera>(); cam.enabled = false; Light();
if (step == "try") {
    var gos = Copies(Arg("name")); var dir = Arg("out"); System.IO.Directory.CreateDirectory(dir); if (System.IO.Directory.GetFiles(dir, "*.png").Length > 0) throw new Exception("文件夹里已有图片，编号会混在一起，请换一个: " + dir);
    var skipped = new List<string>(); var clips = new List<(string path, AnimationClip clip)>();
    foreach (var p in list("anims").SelectMany(p => AssetDatabase.IsValidFolder(p) ? AssetDatabase.FindAssets("t:AnimationClip", new[] { p }).Select(AssetDatabase.GUIDToAssetPath).Distinct().OrderBy(x => System.Text.RegularExpressions.Regex.Replace(x, @"\d+", m => m.Value.PadLeft(6, '0'))) : (IEnumerable<string>)new[] { p })) {
        try { clips.Add((p, Clip(p))); } catch (Exception e) { skipped.Add(e.Message); }
    }
    rt = new RenderTexture(640, 480, 24) { antiAliasing = 8 }; var shot = new Texture2D(640, 480, TextureFormat.RGB24, false); var names = new List<string>();
    try {
        for (var k = 0; k < clips.Count; k += gos.Length) {
            var round = clips.Skip(k).Take(gos.Length).Select((c, i) => (gos[i], c.clip)).ToArray(); await Pose(round, Opt("settle", .3f));
            for (var i = 0; i < round.Length; i++) {
                Frame(gos[i], .65f, -.08f); snap(shot, 0, 0); var n = (k + i + 1).ToString("000") + "_" + System.IO.Path.GetFileNameWithoutExtension(clips[k + i].path);
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, n + ".png"), shot.EncodeToPNG()); names.Add((k + i + 1) + " = " + clips[k + i].path);
            }
        }
    } finally { cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(shot); }
    return new { poses = names, skipped };
}
if (step == "shoot") {
    var go = Copies(Arg("name"))[0]; if (Arg("anim") != "") await Pose(new[] { (go, Clip(Arg("anim"))) }, Opt("settle", 3.5f)); else if (Arg("face") != "") { SetFace(go); await McpSnippet.Frames(3); }
    int w = (int)Opt("w", 3200), h = (int)Opt("h", 1950); var look = Frame(go, .5f, 0);
    // 黑底和白底各拍一次，算出透明度，保留半透明的发梢和布料
    rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 }; var bg = cam.backgroundColor; var shot = new Texture2D(w, h, TextureFormat.RGB24, false); var final = new Texture2D(w, h, TextureFormat.RGBA32, false);
    try {
        cam.backgroundColor = Color.black; snap(shot, 0, 0); var dark = shot.GetPixels32(); cam.backgroundColor = Color.white; snap(shot, 0, 0); var pale = shot.GetPixels32();
        var lin = Enumerable.Range(0, 256).Select(i => Mathf.GammaToLinearSpace(i / 255f)).ToArray(); var o = new Color32[dark.Length];
        for (var i = 0; i < o.Length; i++) {
            var d = dark[i]; var p = pale[i]; var a = Mathf.Clamp01(1 - ((lin[p.r] - lin[d.r]) + (lin[p.g] - lin[d.g]) + (lin[p.b] - lin[d.b])) / 3); if (a < .004f) continue;
            byte Undo(byte v) => (byte)Mathf.RoundToInt(Mathf.LinearToGammaSpace(Mathf.Clamp01(lin[v] / a)) * 255);
            o[i] = a > .996f ? new Color32(d.r, d.g, d.b, 255) : new Color32(Undo(d.r), Undo(d.g), Undo(d.b), (byte)(a * 255));
        }
        final.SetPixels32(o); System.IO.File.WriteAllBytes(Arg("out"), final.EncodeToPNG());
        var lost = go.GetComponentsInChildren<SkinnedMeshRenderer>().Where(s => s.enabled && (s.bounds.center - look).magnitude > 3).Select(s => s.name).ToArray();
        return new { size = Opt("size", eyeHeight(go) * .5f), filled = o.Count(x => x.a > 250) * 100 / o.Length + "%", problem = lost.Length == 0 ? null : "显示范围不对，这些网格可能没有拍到: " + string.Join(", ", lost) };
    } finally { cam.backgroundColor = bg; cam.targetTexture = null; foreach (var x in new UnityEngine.Object[] { rt, shot, final }) UnityEngine.Object.DestroyImmediate(x); }
}
throw new Exception("没有这个步骤: " + step);
