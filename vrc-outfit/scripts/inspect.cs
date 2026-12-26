// 列出 prefab 的部件、形态键、MA 组件和菜单，并给每个部件拍一张小图。不向工程写入文件。
// 参数: path = prefab 路径, out = 可选，小图的 PNG 绝对路径，只用于服装和发型; materials = true 时列出材质
var path = (string)args["path"];
var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
if (!root) throw new Exception("找不到 prefab: " + path);
Func<Component, string> rel = c => AnimationUtility.CalculateTransformPath(c.transform, root.transform);
// 只把相对父级 prefab 新增的组件算作自己加的
Func<Component, string> who = c => PrefabUtility.IsAddedComponentOverride(c) ? "[自己加]" : "";
Func<Component, string> describe = c => {
    switch (c) {
        case nadena.dev.modular_avatar.core.ModularAvatarObjectToggle t:
            return "ObjectToggle" + who(c) + " " + string.Join(", ", t.Objects.Select(o => (o.Active ? "显示 " : "隐藏 ") + o.Object?.referencePath));
        case nadena.dev.modular_avatar.core.ModularAvatarShapeChanger s:
            return "ShapeChanger" + who(c) + " " + string.Join(", ", s.Shapes.Select(x => x.Object?.referencePath + "." + x.ShapeName + (x.ChangeType == nadena.dev.modular_avatar.core.ShapeChangeType.Delete ? " 删除" : "=" + x.Value)));
        case nadena.dev.modular_avatar.core.ModularAvatarBlendshapeSync b:
            return "BlendshapeSync" + who(c) + " " + string.Join(", ", b.Bindings.Select(x => x.ReferenceMesh?.referencePath + "." + x.Blendshape + (string.IsNullOrEmpty(x.LocalBlendshape) ? "" : "→" + x.LocalBlendshape)));
        default: return c.GetType().Name.Replace("ModularAvatar", "") + who(c);
    }
};
Func<GameObject, string[]> ma = g => g.GetComponents<Component>().Where(c => c && c.GetType().Name.StartsWith("ModularAvatar")).Select(describe).ToArray();
// 每个部件单独拍摄，第一格是整套服装。同时判断部件是否只在身体的一侧
var sides = new Dictionary<string, string>(); var photo = args["out"] != null && !root.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>();   // 整个 avatar 用 preview 查看
stage(() => {
    var go = (GameObject)PrefabUtility.InstantiatePrefab(root, scene); var all = go.GetComponentsInChildren<Renderer>(true).Where(r => r is SkinnedMeshRenderer || r is MeshRenderer).Select(r => (r, v: points(r))).Where(x => x.v.Length > 0).ToArray();
    foreach (var (r, v) in all) { var x = v.Average(p => p.x - go.transform.position.x); if (v.All(p => (p.x - go.transform.position.x) * Mathf.Sign(x) > -.01f) && Mathf.Abs(x) > .03f) sides[AnimationUtility.CalculateTransformPath(r.transform, go.transform)] = x < 0 ? "只在左侧" : "只在右侧"; }
    if (!photo || all.Length == 0) return;
    const int w = 230, h = 230, text = 30, cols = 8; var cells = all.Length + 1; var rows = (cells + cols - 1) / cols; var wide = Mathf.Min(cells, cols);
    rt = new RenderTexture(w, h, 24) { antiAliasing = 4 }; var sheet = new Texture2D(w * wide, (h + text) * rows, TextureFormat.RGB24, false); trash.Add(sheet); sheet.SetPixels(Enumerable.Repeat(cam.backgroundColor, sheet.width * sheet.height).ToArray()); cam.fieldOfView = 12;
    var shown = all.Where(x => x.r.enabled && x.r.gameObject.activeInHierarchy).ToArray(); foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.SetActive(true);
    var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); var label = EditorUtility.CreateGameObjectWithHideFlags("label", HideFlags.HideAndDontSave, typeof(MeshRenderer), typeof(TextMesh)).GetComponent<TextMesh>(); SceneManager.MoveGameObjectToScene(label.gameObject, scene);
    label.font = font; label.fontSize = 40; label.anchor = TextAnchor.MiddleCenter; label.color = Color.white; var ink = label.GetComponent<MeshRenderer>(); ink.sharedMaterial = font.material; ink.enabled = false;
    for (var n = 0; n < cells; n++) {
        var show = n == 0 ? shown.Length > 0 ? shown : all : new[] { all[n - 1] }; foreach (var x in all) x.r.enabled = show.Contains(x); int ox = n % cols * w, oy = (rows - 1 - n / cols) * (h + text);
        var rot = Quaternion.LookRotation(-(Quaternion.Euler(-8, 25, 0) * Vector3.forward)); var frame = bounds(show.SelectMany(x => x.v), Quaternion.Inverse(rot)); var size = Mathf.Max(frame.size.x, frame.size.y, .02f) * 1.1f;
        cam.ResetAspect(); cam.rect = new Rect(0, 0, 1, 1); cam.transform.SetPositionAndRotation(rot * frame.center - rot * Vector3.forward * (size / 2 / Mathf.Tan(cam.fieldOfView / 2 * Mathf.Deg2Rad) + frame.size.z / 2), rot); snap(sheet, ox, oy + text);
        // 名称放在远处单独拍，再取中间的一条
        foreach (var x in all) x.r.enabled = false; ink.enabled = true; label.text = n == 0 ? "（全部）" : all[n - 1].r.name; label.characterSize = 1; font.RequestCharactersInTexture(label.text, 40);
        label.transform.position = Vector3.up * 100; label.transform.rotation = Quaternion.identity; var ext = ink.bounds.size; label.characterSize = Mathf.Min(w * .94f / Mathf.Max(ext.x, .01f), 20 / Mathf.Max(ext.y, .01f));
        cam.transform.SetPositionAndRotation(label.transform.position + Vector3.back * 10, Quaternion.identity); cam.orthographic = true; cam.orthographicSize = h / 2f; cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt; sheet.ReadPixels(new Rect(0, (h - text) / 2, w, text), ox, oy); RenderTexture.active = null; cam.orthographic = false; ink.enabled = false;
    }
    sheet.Apply(); System.IO.File.WriteAllBytes((string)args["out"], sheet.EncodeToPNG());
});
var parts = root.GetComponentsInChildren<Renderer>(true).Select(r => new {
    path = rel(r), active = r.gameObject.activeSelf, side = sides.TryGetValue(rel(r), out var side) ? side : "",
    materials = flag("materials") ? string.Join(" | ", r.sharedMaterials.Select(m => m ? m.name : "(缺失)")) : r.sharedMaterials.Any(m => !m) ? "有缺失的材质" : "",
    shapes = r is SkinnedMeshRenderer s && s.sharedMesh
        ? s.sharedMesh.blendShapeCount > 100 ? s.sharedMesh.blendShapeCount + " 个，略"
        : string.Join(", ", Enumerable.Range(0, s.sharedMesh.blendShapeCount).Select(i => s.sharedMesh.GetBlendShapeName(i) + (s.GetBlendShapeWeight(i) != 0 ? "=" + s.GetBlendShapeWeight(i) : "")))
        : "",
    ma = ma(r.gameObject)
}).ToArray();
var renderers = new HashSet<GameObject>(root.GetComponentsInChildren<Renderer>(true).Select(r => r.gameObject));
var others = root.GetComponentsInChildren<Transform>(true).Where(t => !renderers.Contains(t.gameObject)).Select(t => new { path = rel(t), ma = ma(t.gameObject) }).Where(x => x.ma.Length > 0).ToArray();
// 头部下面的骨骼，用来决定哪些头发和头饰在第一人称可见
var headBone = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.Contains("Head") && t.parent && t.parent.name.Contains("Neck"));
var headBones = headBone ? headBone.Cast<Transform>().SelectMany(t => new[] { t }.Concat(t.Cast<Transform>())).Select(t => AnimationUtility.CalculateTransformPath(t, root.transform)).ToArray() : new string[0];
var src = PrefabUtility.GetCorrespondingObjectFromSource(root);
return new { project = System.IO.Directory.GetCurrentDirectory(), path, image = photo ? (string)args["out"] : null, parent = src ? AssetDatabase.GetAssetPath(src) : "(不是 variant)", hasMenu = root.GetComponentInChildren<nadena.dev.modular_avatar.core.ModularAvatarMenuInstaller>(true) != null, parts, others, headBones };
