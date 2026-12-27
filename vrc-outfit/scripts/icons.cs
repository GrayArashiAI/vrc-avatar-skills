// 拍摄菜单项控制的部件，生成透明背景带描边的图标，保存到服装文件夹的 Icons/ 并设置到菜单。已有的图标不改动。
// 参数: path = 服装 prefab, out = 预览图的绝对路径; dry = true 时只生成预览图
// view = 「菜单项=水平角度,俯视角度,手臂放下的角度」，用 | 分隔，省略时按部位自动选择; parts = 「菜单项=部件,部件」，指定拍哪些部件，也可以写父物体的名字
// edge = 描边颜色，从外到内用 | 分隔，none 表示不描边; only = 只处理这些菜单项，用 | 分隔; replace = true 时替换已有的图标
var path = (string)args["path"]; const int size = 256, big = 1024; object result = null;
Func<string, Dictionary<string, string[]>> map = k => list(k).Select(x => x.Split('=')).ToDictionary(x => x[0].Trim(), x => x.Length == 2 ? x[1].Split(',').Select(y => y.Trim()).ToArray() : throw new Exception(k + " 的格式不对: " + x[0]));
var views = map("view"); var parts = map("parts"); var only = list("only"); var replace = flag("replace");
var edges = args["edge"] == null ? new[] { "#606060", "#FFFFFF" } : (string)args["edge"] == "none" ? new string[0] : list("edge");
var colors = edges.Select(e => ColorUtility.TryParseHtmlString(e, out var c) ? new Vector3(c.r, c.g, c.b) * 255 : throw new Exception("不是颜色: " + e)).ToArray();
var dest = System.IO.Path.GetDirectoryName(path).Replace('\\', '/'); var outfit = System.IO.Path.GetFileNameWithoutExtension(path); if (System.IO.Path.GetFileName(dest) != outfit) dest += "/" + outfit; dest += "/Icons";
Func<string, string> file = name => dest + "/" + string.Concat(name.Split(System.IO.Path.GetInvalidFileNameChars())) + ".png";
var icons = new List<(string key, string name, Color32[] px)>(); var log = new List<string>();
Func<GameObject, nadena.dev.modular_avatar.core.ModularAvatarMenuItem[]> items = r => r.GetComponentsInChildren<nadena.dev.modular_avatar.core.ModularAvatarMenuItem>(true).Where(m => m.Control != null && (only.Length == 0 || only.Contains(m.name)) && (replace || !m.Control.icon)).ToArray();
stage(() => {
    var go = (GameObject)PrefabUtility.InstantiatePrefab(load(path), scene); PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
    var renderers = go.GetComponentsInChildren<Renderer>(true).Where(r => r is SkinnedMeshRenderer || r is MeshRenderer).ToArray(); var shown = renderers.Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
    var names = go.GetComponentsInChildren<nadena.dev.modular_avatar.core.ModularAvatarMenuItem>(true).Select(m => m.name).ToArray();
    foreach (var n in views.Keys.Concat(parts.Keys).Concat(only)) if (!names.Contains(n)) throw new Exception("找不到菜单项 " + n);
    Func<Renderer, string, bool> under = (r, n) => { for (var t = r.transform; t && t != go.transform; t = t.parent) if (t.name == n) return true; return false; };
    foreach (var n in parts.Values.SelectMany(x => x)) if (!renderers.Any(r => under(r, n))) throw new Exception("找不到部件 " + n);
    var active = new HashSet<Transform>(go.GetComponentsInChildren<Transform>());
    foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.SetActive(true);
    foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.forceMatrixRecalculationPerRender = true;   // 同一帧里要换几次姿势
    // 上臂骨骼，以及它指向的下一节骨骼
    var isArm = new System.Text.RegularExpressions.Regex(@"upper[_ .]?arm|^(left|right)?[_ ]?arm([_. ][lr])?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase); var arms = new List<(Transform t, Transform next, Quaternion rot)>();
    foreach (var t in go.GetComponentsInChildren<Transform>(true).Where(t => isArm.IsMatch(t.name) && t.childCount > 0)) { var up = false; for (var p = t.parent; p; p = p.parent) up |= isArm.IsMatch(p.name); if (!up) arms.Add((t, t.Cast<Transform>().OrderByDescending(c => (c.position - t.position).sqrMagnitude).First(), t.localRotation)); }
    var hips = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => System.Text.RegularExpressions.Regex.IsMatch(t.name, "^(J_Bip_C_)?hips?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
    var original = renderers.ToDictionary(r => r, r => r.sharedMaterials);
    var box = renderers.ToDictionary(r => r, r => { var v = points(r); return v.Length > 0 ? bounds(v, Quaternion.identity) : new Bounds(); });
    Func<Renderer, float> area = r => { var v = points(r); var t = (r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh)?.triangles ?? new int[0]; var sum = 0f; for (var i = 0; i < t.Length; i += 3) sum += Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).magnitude; return sum; };
    cam.fieldOfView = 12; var light = scene.GetRootGameObjects().Select(g => g.GetComponent<Light>()).First(l => l); rt = new RenderTexture(big, big, 24) { antiAliasing = 8 }; var shot = new Texture2D(big, big, TextureFormat.RGB24, false); trash.Add(shot);
    foreach (var m in items(go)) {
        var key = AnimationUtility.CalculateTransformPath(m.transform, go.transform);
        if (!replace && AssetDatabase.LoadAssetAtPath<Texture2D>(file(m.name))) { icons.Add((key, m.name, null)); log.Add(m.name + ": 使用 Icons/ 里已有的图片"); continue; }
        // 切换材质的菜单项使用切换后的材质
        var swap = m.GetComponents<nadena.dev.modular_avatar.core.ModularAvatarMaterialSwap>().SelectMany(c => c.Swaps).Where(x => x.From && x.To).GroupBy(x => x.From).ToDictionary(g => g.Key, g => g.First().To);
        Renderer[] show;
        if (parts.TryGetValue(m.name, out var chosen)) show = renderers.Where(r => chosen.Any(n => under(r, n))).ToArray();
        else if (m.PortableControl.Type == nadena.dev.modular_avatar.core.PortableControlType.SubMenu) {   // 整套服装只拍躯干上表面积较大的部件，去掉头饰、鞋袜和小配件
            var body = shown.Where(r => !hips || box[r].max.y > hips.position.y && box[r].center.y < hips.position.y + .5f).ToArray(); if (body.Length == 0) body = shown;
            var most = body.Length > 0 ? body.Max(area) : 0; show = body.Where(r => area(r) > most * .07f).ToArray();
        } else {
            // 优先拍开关会脱掉的部件，其次是会穿上的部件
            var all = m.GetComponents<nadena.dev.modular_avatar.core.ModularAvatarObjectToggle>().SelectMany(c => c.Objects).Where(o => (o.Object?.referencePath ?? "").StartsWith(go.name + "/")).Select(o => (t: go.transform.Find(o.Object.referencePath.Substring(go.name.Length + 1)), o.Active)).Where(x => x.t).ToArray();
            var targets = new[] { all.Where(x => !x.Active && active.Contains(x.t)), all.Where(x => x.Active && !active.Contains(x.t)), all }.Select(x => x.Select(y => y.t).ToArray()).FirstOrDefault(x => x.Length > 0) ?? new Transform[0];
            show = renderers.Where(r => targets.Any(t => r.transform.IsChildOf(t)) || targets.Length == 0 && r.transform.IsChildOf(m.transform)).ToArray();
            if (show.Length == 0) show = renderers.Where(r => shown.Contains(r) && r.sharedMaterials.Any(x => x && swap.ContainsKey(x))).ToArray();
        }
        if (show.Length == 0) { log.Add(m.name + ": 没有可以拍摄的部件"); continue; }
        foreach (var r in renderers) { r.enabled = show.Contains(r); r.sharedMaterials = original[r].Select(x => x && swap.TryGetValue(x, out var to) ? to : x).ToArray(); }
        // 按部位选择角度：鞋从斜上方拍，袜子从斜前方拍，带袖子的上衣从正面拍并放下手臂，垂袖很长时手臂平举
        foreach (var a in arms) a.t.localRotation = a.rot;
        var whole = box[show[0]]; foreach (var r in show) whole.Encapsulate(box[r]);
        var sleeve = show.OfType<SkinnedMeshRenderer>().Any(s => { var on = new HashSet<int>(s.bones.Select((b, i) => (b, i)).Where(x => x.b && arms.Any(a => x.b.IsChildOf(a.t))).Select(x => x.i)); var w = s.sharedMesh ? s.sharedMesh.boneWeights : new BoneWeight[0]; return w.Count(x => on.Contains(x.boneIndex0)) > w.Length * .1f; });
        // 振袖放下手臂后会在身前交叉。袖子里离手臂较远（超过上臂长度的 0.8 倍）的面积占 20% 以上时算长垂袖，普通袖子和斗篷在 16% 以下
        float cloth = 0, hang = 0;
        if (sleeve) foreach (var s in show.OfType<SkinnedMeshRenderer>().Where(s => s.sharedMesh && s.sharedMesh.boneWeights.Length > 0)) {
            var v = points(s); var t = s.sharedMesh.triangles; var w = s.sharedMesh.boneWeights;
            foreach (var a in arms) {
                var on = new HashSet<int>(s.bones.Select((b, i) => (b, i)).Where(x => x.b && x.b.IsChildOf(a.t)).Select(x => x.i)); var axis = a.next.position - a.t.position;
                for (var i = 0; i < t.Length; i += 3) { if (!on.Contains(w[t[i]].boneIndex0)) continue; var f = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).magnitude; cloth += f; if (Vector3.Cross(v[t[i]] - a.t.position, axis).magnitude > axis.sqrMagnitude * .8f) hang += f; }
            }
        }
        var view = views.TryGetValue(m.name, out var given) ? given.Select(float.Parse).ToArray() : hips && whole.max.y < hips.position.y && whole.min.y < hips.position.y * .4f ? (whole.size.y < hips.position.y * .3f ? new[] { 40f, 35 } : new[] { 50f, 20 }) : sleeve ? new[] { 0f, 0, hang > cloth * .2f ? 0 : 50 } : new[] { 25f, 5 };
        if (view.Length > 2) foreach (var a in arms) { var side = Mathf.Sign(a.t.position.x - go.transform.position.x); var target = Quaternion.AngleAxis(-view[2] * side, Vector3.forward) * Vector3.right * side; a.t.rotation = Quaternion.FromToRotation(a.next.position - a.t.position, target) * a.t.rotation; }
        var dir = Quaternion.Euler(-(view.Length > 1 ? view[1] : 0), view[0], 0) * Vector3.forward; var rot = Quaternion.LookRotation(-dir); var frame = bounds(show.SelectMany(points), Quaternion.Inverse(rot));
        cam.transform.SetPositionAndRotation(rot * frame.center + dir * (Mathf.Max(frame.size.x, frame.size.y) * 1.15f / 2 / Mathf.Tan(cam.fieldOfView / 2 * Mathf.Deg2Rad) + frame.size.z / 2), rot); light.transform.rotation = rot * Quaternion.Euler(25, -20, 0);
        // 黑白背景各拍一次，算出透明度，再按轮廓裁切并缩小
        Func<Color, Color32[]> on2 = c => { cam.backgroundColor = c; snap(shot, 0, 0); return shot.GetPixels32(); };
        Color32[] k = on2(Color.black), w2 = on2(Color.white); int x0 = big, x1 = 0, y0 = big, y1 = 0;
        for (var i = 0; i < k.Length; i++) if (w2[i].g - k[i].g < 200) { int x = i % big, y = i / big; x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
        if (x1 <= x0) { log.Add(m.name + ": 部件在图里看不到"); continue; }
        var ratio = Mathf.Max(x1 - x0 + 1, y1 - y0 + 1) / (float)(size - 2 * (4 + 6 * colors.Length)); float cx = (x0 + x1) / 2f, cy = (y0 + y1) / 2f; var rgb = new Vector3[size * size]; var alpha = new float[size * size]; const int sub = 4;
        for (var i = 0; i < alpha.Length; i++) for (var j = 0; j < sub * sub; j++) {
            int x = Mathf.RoundToInt(cx + (i % size + (j % sub + .5f) / sub - size / 2f) * ratio), y = Mathf.RoundToInt(cy + (i / size + (j / sub + .5f) / sub - size / 2f) * ratio); if (x < 0 || y < 0 || x >= big || y >= big) continue;
            var q = x + y * big; alpha[i] += Mathf.Clamp01(1 - (w2[q].g - k[q].g) / 255f) / (sub * sub); rgb[i] += new Vector3(k[q].r, k[q].g, k[q].b) / (sub * sub);
        }
        // 从最外层的描边开始叠加，颜色按透明度预乘
        var sum = new Vector3[alpha.Length]; var cover = new float[alpha.Length];
        for (var e = 0; e < colors.Length; e++) {
            var radius = 6f * (colors.Length - e); var n = Mathf.CeilToInt(radius + 1); var disc = new List<(int x, int y, float f)>(); for (var dy = -n; dy <= n; dy++) for (var dx = -n; dx <= n; dx++) { var f = Mathf.Clamp01(radius + .5f - Mathf.Sqrt(dx * dx + dy * dy)); if (f > 0) disc.Add((dx, dy, f)); }
            for (var i = 0; i < alpha.Length; i++) { int x = i % size, y = i / size; var g = 0f; foreach (var d in disc) { if (x + d.x < 0 || x + d.x >= size || y + d.y < 0 || y + d.y >= size) continue; var h = d.f * alpha[i + d.x + d.y * size]; if (h > g) { g = h; if (g >= .999f) break; } } sum[i] = sum[i] * (1 - g) + colors[e] * g; cover[i] = cover[i] * (1 - g) + g; }
        }
        var px = new Color32[alpha.Length]; var empty = colors.Length > 0 ? colors[0] : Vector3.one * 128;
        for (var i = 0; i < px.Length; i++) { var c = sum[i] * (1 - alpha[i]) + rgb[i]; var o = cover[i] * (1 - alpha[i]) + alpha[i]; c = o > 0 ? c / o : empty; px[i] = new Color32((byte)Mathf.Clamp(c.x, 0, 255), (byte)Mathf.Clamp(c.y, 0, 255), (byte)Mathf.Clamp(c.z, 0, 255), (byte)Mathf.Clamp(o * 255, 0, 255)); }
        icons.Add((key, m.name, px)); log.Add($"{m.name}: {string.Join(", ", show.Select(r => r.name))}，角度 {string.Join(",", view)}");
    }
    // 预览图使用接近游戏菜单的深色背景，每个图标旁边是缩小后的样子
    var pics = icons.Where(x => x.px != null).ToArray(); if (pics.Length == 0) return;
    const int cell = 340; var cols = Mathf.Min(4, pics.Length); var rows = (pics.Length + cols - 1) / cols; var sheet = new Texture2D(cell * cols, size * rows, TextureFormat.RGB24, false); trash.Add(sheet); var back = new Vector3(26, 43, 48); sheet.SetPixels32(Enumerable.Repeat(new Color32(26, 43, 48, 255), cell * cols * size * rows).ToArray());
    for (var n = 0; n < pics.Length; n++) {
        var over = pics[n].px.Select(c => Vector3.Lerp(back, new Vector3(c.r, c.g, c.b), c.a / 255f)).ToArray(); int ox = n % cols * cell, oy = (rows - 1 - n / cols) * size; Func<Vector3, Color32> to = c => new Color32((byte)c.x, (byte)c.y, (byte)c.z, 255);
        sheet.SetPixels32(ox, oy, size, size, over.Select(to).ToArray());
        sheet.SetPixels32(ox + size + 8, oy + 96, 64, 64, Enumerable.Range(0, 64 * 64).Select(i => { var c = Vector3.zero; for (var j = 0; j < 16; j++) c += over[i % 64 * 4 + j % 4 + (i / 64 * 4 + j / 4) * size]; return to(c / 16); }).ToArray());
    }
    sheet.Apply(); System.IO.File.WriteAllBytes((string)args["out"], sheet.EncodeToPNG());
});
var written = false;
if (!flag("dry") && icons.Count > 0) {
    foreach (var same in icons.GroupBy(x => file(x.name)).Where(g => g.Count() > 1)) throw new Exception("有多个同名的菜单项，用 only 分开处理或先改名: " + same.First().name);
    var at = "Assets"; foreach (var part in dest.Split('/').Skip(1)) { if (!AssetDatabase.IsValidFolder(at + "/" + part)) AssetDatabase.CreateFolder(at, part); at += "/" + part; }
    foreach (var (key, name, px) in icons.Where(x => x.px != null)) {
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false); t.SetPixels32(px); System.IO.File.WriteAllBytes(file(name), t.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(file(name)); var im = (TextureImporter)AssetImporter.GetAtPath(file(name)); im.maxTextureSize = size; im.mipmapEnabled = false; im.alphaIsTransparency = true; im.wrapMode = TextureWrapMode.Clamp; im.textureCompression = TextureImporterCompression.Compressed; im.SaveAndReimport();
    }
    var root = PrefabUtility.LoadPrefabContents(path);
    try {
        foreach (var m in items(root)) { var hit = icons.FirstOrDefault(x => x.key == AnimationUtility.CalculateTransformPath(m.transform, root.transform)); if (hit.key != null) { m.Control.icon = AssetDatabase.LoadAssetAtPath<Texture2D>(file(hit.name)); written = true; } }
        if (written) PrefabUtility.SaveAsPrefabAsset(root, path);
    } finally { PrefabUtility.UnloadPrefabContents(root); }
}
return new { image = icons.Any(x => x.px != null) ? (string)args["out"] : null, written, folder = dest, log };
