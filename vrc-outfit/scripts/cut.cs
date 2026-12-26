// 生成遮罩，用 MA Mesh Cutter 删除衣服里面看不到的身体，解决穿模。遮罩里黑色的部分会被删除，可以手工修改。
// 参数: path、add、press 与 fit 相同, prefab = 要写入的服装 prefab, on = 遮住身体的部件，相对于服装根物体, region = fit 给出的部位，用逗号分隔
//       out = 对比图的绝对路径; margin = 可选，开口周围保留的宽度，单位毫米，默认 2; ignore = 可选，全部角度累计露出不超过这么多像素的地方视为看不见，默认 20; dry = true 时只计算和对比，不写入; replace = true 时重新生成已有的遮罩
var prefab = (string)args["prefab"]; var on = (string)args["on"]; var wanted = ((string)args["region"]).Split(',').Select(x => x.Trim()).ToArray(); var margin = args["margin"] == null ? .002f : (float)args["margin"] / 1000; var ignore = args["ignore"] == null ? 20 : (int)args["ignore"];
var outfit = System.IO.Path.GetFileNameWithoutExtension(prefab); var dest = System.IO.Path.GetDirectoryName(prefab).Replace('\\', '/'); if (System.IO.Path.GetFileName(dest) != outfit) dest += "/" + outfit; dest += "/Textures"; var file = $"{dest}/Mask_{System.IO.Path.GetFileName(on)}.png";
if (!load(prefab).transform.Find(on)) throw new Exception("找不到部件 " + on);
if (!flag("dry") && !flag("replace") && System.IO.File.Exists(file)) throw new Exception("遮罩已存在，可能有手工修改。确认要重新生成时加上 replace=true: " + file);
const int size = 1024; Color32[] mask = null; string bodyPath = null; object result = null; var slot = 0;
Func<Transform, nadena.dev.modular_avatar.core.ModularAvatarMeshCutter> attach = t => {
    var cutter = t.gameObject.AddComponent<nadena.dev.modular_avatar.core.ModularAvatarMeshCutter>(); cutter.Object = new nadena.dev.modular_avatar.core.AvatarObjectReference { referencePath = bodyPath };
    var filter = t.gameObject.AddComponent<nadena.dev.modular_avatar.core.vertex_filters.VertexFilterByMaskComponent>(); filter.MaterialIndex = slot; filter.DeleteMode = nadena.dev.modular_avatar.core.vertex_filters.ByMaskMode.DeleteBlack; filter.SelectionMode = nadena.dev.modular_avatar.core.vertex_filters.VertexSelectionMode.AllVertices; return cutter;
};
stage(() => {
    Func<GameObject, SkinnedMeshRenderer> partOf = g => g.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => ("/" + AnimationUtility.CalculateTransformPath(s.transform, g.transform)).EndsWith("/" + outfit + "/" + on)) ?? throw new Exception($"path 里没有 {outfit}/{on}");
    // 重新生成时先去掉已有的遮罩
    Func<GameObject> fresh = () => { var g = place(); var t = partOf(g); foreach (var x in t.GetComponents<nadena.dev.modular_avatar.core.ModularAvatarMeshCutter>()) UnityEngine.Object.DestroyImmediate(x); foreach (var x in t.GetComponents<nadena.dev.modular_avatar.core.vertex_filters.VertexFilterByMaskComponent>()) UnityEngine.Object.DestroyImmediate(x); return g; };
    var go = fresh(); var skins = bodies(go); var part = partOf(go); bake(go); foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.forceMatrixRecalculationPerRender = true;
    if (!part.enabled || !part.gameObject.activeInHierarchy) throw new Exception(on + " 没有显示");
    var bones = new HashSet<Transform>(skins.SelectMany(main).Where(b => b)); var (moves, still, strike, region) = motion(go, bones); var swing = new HashSet<Transform>(physBones(go).Where(t => !bones.Contains(t)));
    var skin = skins.Where(s => s.enabled && s.gameObject.activeInHierarchy).OrderByDescending(s => s.sharedMesh.vertexCount).First(); bodyPath = AnimationUtility.CalculateTransformPath(skin.transform, go.transform); var tris = skin.sharedMesh.triangles; var bone0 = main(skin);
    if (skin.sharedMesh.subMeshCount > 1) slot = Enumerable.Range(0, skin.sharedMesh.subMeshCount).OrderByDescending(k => skin.sharedMesh.GetTriangles(k).Count(i => wanted.Contains(region(bone0[i])))).First();
    // 固定姿势下看得见的部分，再向外扩展一圈，都保留
    var seen = exposed(go, skin, part, swing, strike, still); var v = points(skin); var keep = new HashSet<int>(seen.Where(x => x.Value > ignore).SelectMany(x => new[] { tris[x.Key * 3], tris[x.Key * 3 + 1], tris[x.Key * 3 + 2] }));
    Func<Vector3, Vector3Int> cell = x => Vector3Int.FloorToInt(x / Mathf.Max(margin, .001f)); var grid = keep.GroupBy(i => cell(v[i])).ToDictionary(g => g.Key, g => g.Select(i => v[i]).ToArray()); var near = new List<Vector3Int>(); for (var i = 0; i < 27; i++) near.Add(new Vector3Int(i % 3 - 1, i / 3 % 3 - 1, i / 9 - 1));
    var cutting = new HashSet<int>(tris.Distinct().Where(i => wanted.Contains(region(bone0[i])) && !keep.Contains(i)).Where(i => { var c = cell(v[i]); return !near.Any(d => grid.TryGetValue(c + d, out var list3) && list3.Any(q => (q - v[i]).sqrMagnitude < margin * margin)); }));
    // 去掉零碎的小块：按共用的位置连接三角形
    var weld = v.Select(x => Vector3Int.RoundToInt(x * 20000)).ToArray(); var parent = new Dictionary<Vector3Int, Vector3Int>(); Func<Vector3Int, Vector3Int> root = null; root = x => { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; };
    var gone = Enumerable.Range(0, tris.Length / 3).Where(t => cutting.Contains(tris[t * 3]) && cutting.Contains(tris[t * 3 + 1]) && cutting.Contains(tris[t * 3 + 2])).ToArray();
    foreach (var t in gone) { for (var k = 0; k < 3; k++) { var x = weld[tris[t * 3 + k]]; if (!parent.ContainsKey(x)) parent[x] = x; } for (var k = 1; k < 3; k++) parent[root(weld[tris[t * 3 + k]])] = root(weld[tris[t * 3]]); }
    gone = gone.GroupBy(t => root(weld[tris[t * 3]])).Where(g => g.Count() >= 40).SelectMany(g => g).ToArray(); if (gone.Length == 0) throw new Exception("这个部位没有完全看不到的地方");
    // 先涂三角形内部，方便手工修改；再按顶点修正，因为 Mesh Cutter 只读取顶点所在的像素
    var uv = skin.sharedMesh.uv; mask = Enumerable.Repeat(new Color32(255, 255, 255, 255), size * size).ToArray(); var black = new Color32(0, 0, 0, 255); var white = new Color32(255, 255, 255, 255); var drop = new HashSet<int>(gone.SelectMany(t => new[] { tris[t * 3], tris[t * 3 + 1], tris[t * 3 + 2] }));
    Func<Vector2, int> pixel = x => Mathf.Clamp((int)(Mathf.Repeat(x.x, 1) * size), 0, size - 1) + Mathf.Clamp((int)(Mathf.Repeat(x.y, 1) * size), 0, size - 1) * size;
    foreach (var t in gone) {
        Vector2 a = uv[tris[t * 3]] * size, b = uv[tris[t * 3 + 1]] * size, c = uv[tris[t * 3 + 2]] * size; var area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x); if (Mathf.Abs(area) < 1e-6f) continue;
        for (var y = Mathf.Max(0, (int)Mathf.Min(a.y, b.y, c.y)); y <= Mathf.Min(size - 1, (int)Mathf.Max(a.y, b.y, c.y)); y++) for (var x = Mathf.Max(0, (int)Mathf.Min(a.x, b.x, c.x)); x <= Mathf.Min(size - 1, (int)Mathf.Max(a.x, b.x, c.x)); x++) {
            float px = x + .5f, py = y + .5f; float s = ((b.x - px) * (c.y - py) - (b.y - py) * (c.x - px)) / area, r = ((c.x - px) * (a.y - py) - (c.y - py) * (a.x - px)) / area; if (s >= -.01f && r >= -.01f && s + r <= 1.01f) mask[x + y * size] = black;
        }
    }
    foreach (var i in drop) mask[pixel(uv[i])] = black; foreach (var i in tris.Distinct()) if (!drop.Contains(i)) mask[pixel(uv[i])] = white;

    // 给另一个实例加上遮罩，逐像素比较删除前后的画面
    var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true); trash.Add(texture); texture.SetPixels32(mask); texture.Apply();
    var after = fresh();
    var body2 = after.transform.Find(bodyPath).GetComponent<SkinnedMeshRenderer>(); attach(partOf(after).transform).GetComponent<nadena.dev.modular_avatar.core.vertex_filters.VertexFilterByMaskComponent>().MaskTexture = texture; bake(after); foreach (var s in after.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.forceMatrixRecalculationPerRender = true;
    var strike2 = motion(after, new HashSet<Transform>(bodies(after).SelectMany(main).Where(b => b))).strike; const int px2 = 384; rt = new RenderTexture(px2, px2, 24); cam.allowMSAA = false; var view = new Texture2D(px2, px2, TextureFormat.RGB24, false); trash.Add(view);
    var worst = (n: 0, p: 0, yaw: 0, pitch: 0f); var worstSway = 0; var box = bounds(gone.SelectMany(t => new[] { v[tris[t * 3]], v[tris[t * 3 + 1]], v[tris[t * 3 + 2]] }), Quaternion.identity); var frame = Mathf.Max(box.size.magnitude * 1.5f, .3f); var hips = bone(go, HumanBodyBones.Hips); var local = hips.InverseTransformPoint(box.center);
    Action<int, float, int> look = (yaw, pitch, k) => { var c = hips.TransformPoint(local); var dir = Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward; cam.transform.position = c + dir * (frame / 2 / Mathf.Tan(cam.fieldOfView / 2 * Mathf.Deg2Rad)); cam.transform.LookAt(c, Mathf.Abs(pitch) > 75 ? go.transform.forward : Vector3.up); go.SetActive(k == 0); after.SetActive(k == 1); };
    for (var p = 0; p < moves.Length; p++) {
        strike(p); strike2(p);
        foreach (var pitch in new[] { -75f, -45, -15, 15, 45, 75 }) for (var yaw = 0; yaw < 360; yaw += p < still ? 30 : 60) {
            look(yaw, pitch, 0); snap(view, 0, 0); var a = view.GetPixels32(); look(yaw, pitch, 1); snap(view, 0, 0); var b = view.GetPixels32(); var n = 0; for (var i = 0; i < a.Length; i++) if (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b) > 40) n++;
            if (p < still) { if (n > worst.n) worst = (n, p, yaw, pitch); } else worstSway = Math.Max(worstSway, n);
        }
    }
    var pair = new Texture2D(px2 * 3, px2, TextureFormat.RGB24, false); trash.Add(pair); strike(worst.p); strike2(worst.p); if (worst.n == 0) worst.yaw = 30; for (var k = 0; k < 2; k++) { look(worst.yaw, worst.pitch, k); snap(pair, k * px2, 0); }
    pair.SetPixels32(px2 * 2, 0, px2, px2, Enumerable.Range(0, px2 * px2).Select(i => mask[i % px2 * size / px2 + i / px2 * size / px2 * size]).ToArray()); pair.Apply(); System.IO.File.WriteAllBytes((string)args["out"], pair.EncodeToPNG());
    Func<int, float> cm = n => Mathf.Round(n * frame / px2 * frame / px2 * 1e6f) / 100; result = new { image = (string)args["out"], body = bodyPath, triangles = gone.Length, removed = (tris.Length - body2.sharedMesh.triangles.Length) / 3, visible = worst.n == 0 ? "固定姿势下看不出差别" : $"固定姿势下最多相差 {cm(worst.n)} 平方厘米（{moves[worst.p]}，水平 {worst.yaw}，俯视 {worst.pitch}）", swaying = $"晃动时最多相差 {cm(worstSway)} 平方厘米，包括已经解决的穿模", pressed };
});
if (flag("dry")) return new { written = false, file, result };
// 写入遮罩和组件。已经有同一个部件的遮罩时只替换图片
var at = "Assets"; foreach (var x in dest.Split('/').Skip(1)) { if (!AssetDatabase.IsValidFolder(at + "/" + x)) AssetDatabase.CreateFolder(at, x); at += "/" + x; }
{ var t = new Texture2D(size, size, TextureFormat.RGB24, false); t.SetPixels32(mask); System.IO.File.WriteAllBytes(file, t.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(t); }
AssetDatabase.ImportAsset(file); var import = (TextureImporter)AssetImporter.GetAtPath(file); import.sRGBTexture = false; import.mipmapEnabled = false; import.filterMode = FilterMode.Point; import.isReadable = true; import.maxTextureSize = size; import.textureCompression = TextureImporterCompression.Uncompressed; import.SaveAndReimport();
var root2 = PrefabUtility.LoadPrefabContents(prefab); var added = false;
try {
    var t = root2.transform.Find(on); var image = AssetDatabase.LoadAssetAtPath<Texture2D>(file);
    if (!t.GetComponents<nadena.dev.modular_avatar.core.vertex_filters.VertexFilterByMaskComponent>().Any(x => x.MaskTexture == image)) {
        if (t.GetComponent<nadena.dev.modular_avatar.core.ModularAvatarMeshCutter>()) throw new Exception(on + " 已经有别的 Mesh Cutter，请手工处理");
        attach(t).GetComponent<nadena.dev.modular_avatar.core.vertex_filters.VertexFilterByMaskComponent>().MaskTexture = image; PrefabUtility.SaveAsPrefabAsset(root2, prefab); added = true;
    }
} finally { PrefabUtility.UnloadPrefabContents(root2); }
return new { written = true, file, added, result };
