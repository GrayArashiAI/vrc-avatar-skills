// 生成遮罩，用 MA Mesh Cutter 删除衣服里面看不到的身体，解决穿模。遮罩里黑色的部分会被删除，可以手工修改。
// 参数: path、add、press 与 fit 相同, prefab = 要写入的服装 prefab, on = 遮住身体的部件，相对于服装根物体, region = fit 给出的部位，用逗号分隔
//       out = 对比图的绝对路径; margin = 可选，看得见的皮肤周围保留的宽度，单位毫米，默认 4; ignore = 可选，静止时同一处允许露出的面积，单位平方毫米，默认 6; dry = true 时只计算和对比，不写入; replace = true 时重新生成已有的遮罩
// 做法: 先假设整个部位都删除，再从各个角度检查，把看得见的地方连同周围一圈补回来，最后把边界修平滑
var prefab = (string)args["prefab"]; var on = (string)args["on"]; var wanted = ((string)args["region"]).Split(',').Select(x => x.Trim()).ToArray();
var margin = args["margin"] == null ? .004f : (float)args["margin"] / 1000; var ignore = args["ignore"] == null ? 6 : (int)args["ignore"];
var outfit = System.IO.Path.GetFileNameWithoutExtension(prefab); var dest = System.IO.Path.GetDirectoryName(prefab).Replace('\\', '/'); if (System.IO.Path.GetFileName(dest) != outfit) dest += "/" + outfit; dest += "/Textures"; var file = $"{dest}/Mask_{System.IO.Path.GetFileName(on)}.png";
if (!load(prefab).transform.Find(on)) throw new Exception("找不到部件 " + on);
if (!flag("dry") && !flag("replace") && System.IO.File.Exists(file)) throw new Exception("遮罩已存在，可能有手工修改。确认要重新生成时加上 replace=true: " + file);
const int size = 2048; Color32[] mask = null; string bodyPath = null; object result = null; var slot = 0;
Func<Transform, nadena.dev.modular_avatar.core.ModularAvatarMeshCutter> attach = t => {
    var cutter = t.gameObject.AddComponent<nadena.dev.modular_avatar.core.ModularAvatarMeshCutter>(); cutter.Object = new nadena.dev.modular_avatar.core.AvatarObjectReference { referencePath = bodyPath };
    var filter = t.gameObject.AddComponent<nadena.dev.modular_avatar.core.vertex_filters.VertexFilterByMaskComponent>(); filter.MaterialIndex = slot; filter.DeleteMode = nadena.dev.modular_avatar.core.vertex_filters.ByMaskMode.DeleteBlack; filter.SelectionMode = nadena.dev.modular_avatar.core.vertex_filters.VertexSelectionMode.AllVertices; return cutter;
};
stage(() => {
    Func<GameObject, SkinnedMeshRenderer> partOf = g => g.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => ("/" + AnimationUtility.CalculateTransformPath(s.transform, g.transform)).EndsWith("/" + outfit + "/" + on)) ?? throw new Exception($"path 里没有 {outfit}/{on}");
    // 重新生成时先去掉已有的遮罩。同一套服装其他部件的遮罩也去掉，否则内外两层都有遮罩时，外层只剩下零碎的一圈可以删除
    Func<GameObject> fresh = () => {
        var g = place(); var t = partOf(g); var top = t.transform; foreach (var _ in on.Split('/')) top = top.parent;
        foreach (var x in top.GetComponentsInChildren<nadena.dev.modular_avatar.core.ModularAvatarMeshCutter>(true)) {
            var masks = x.GetComponents<nadena.dev.modular_avatar.core.vertex_filters.VertexFilterByMaskComponent>(); if (masks.Length == 0 && x.gameObject != t.gameObject) continue; foreach (var m in masks) UnityEngine.Object.DestroyImmediate(m); UnityEngine.Object.DestroyImmediate(x);
        }
        return g;
    };
    var go = fresh(); var skins = bodies(go); var part = partOf(go); bake(go); foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.forceMatrixRecalculationPerRender = true;
    if (!part.enabled || !part.gameObject.activeInHierarchy) throw new Exception(on + " 没有显示");
    var bones = new HashSet<Transform>(skins.SelectMany(main).Where(b => b)); var (moves, posed, still, strike, region) = motion(go, bones); var swing = new HashSet<Transform>(physBones(go).Where(t => !bones.Contains(t)));
    var skin = skins.Where(s => s.enabled && s.gameObject.activeInHierarchy).OrderByDescending(s => s.sharedMesh.vertexCount).First();
    bodyPath = AnimationUtility.CalculateTransformPath(skin.transform, go.transform); var tris = skin.sharedMesh.triangles; var bone0 = main(skin); var count = tris.Length / 3;
    if (skin.sharedMesh.subMeshCount > 1) slot = Enumerable.Range(0, skin.sharedMesh.subMeshCount).OrderByDescending(k => skin.sharedMesh.GetTriangles(k).Count(i => wanted.Contains(region(bone0[i])))).First();
    // 位置相同的顶点合并成一个点，建立相邻关系。mirror 是左右对称的点
    var v = points(skin); var node = new int[v.Length]; var spot = new List<Vector3>();
    {
        var known = new Dictionary<Vector3Int, int>();
        for (var i = 0; i < v.Length; i++) { var x = Vector3Int.RoundToInt(v[i] * 20000); if (!known.TryGetValue(x, out node[i])) { known[x] = node[i] = spot.Count; spot.Add(v[i]); } }
    }
    var tn = tris.Select(i => node[i]).ToArray(); var edges = new Dictionary<(int, int), List<int>>();
    for (var t = 0; t < count; t++) for (var k = 0; k < 3; k++) {
        int a = tn[t * 3 + k], b = tn[t * 3 + (k + 1) % 3]; if (a == b) continue; var e = a < b ? (a, b) : (b, a); if (!edges.TryGetValue(e, out var l)) edges[e] = l = new List<int>(); l.Add(t);
    }
    var links = edges.Keys.Select(e => (a: e.Item1, b: e.Item2, d: Vector3.Distance(spot[e.Item1], spot[e.Item2]))).ToArray(); var around = Enumerable.Range(0, 27).Select(i => new Vector3Int(i % 3 - 1, i / 3 % 3 - 1, i / 9 - 1)).ToArray();
    var mirror = new int[spot.Count];
    {
        Func<Vector3, Vector3Int> cell = x => Vector3Int.FloorToInt(x / .002f); var grid = Enumerable.Range(0, spot.Count).GroupBy(i => cell(spot[i])).ToDictionary(g => g.Key, g => g.ToArray());
        for (var i = 0; i < mirror.Length; i++) {
            var x = new Vector3(-spot[i].x, spot[i].y, spot[i].z);
            mirror[i] = around.SelectMany(o => grid.TryGetValue(cell(x) + o, out var l) ? l : new int[0]).Where(j => (spot[j] - x).sqrMagnitude < 4e-6f).OrderBy(j => (spot[j] - x).sqrMagnitude).DefaultIfEmpty(-1).First();
        }
    }
    // 沿着身体表面的距离，超过 2 厘米的不再计算。变化小于 1 微米时忽略：Mono 用双精度比较、用单精度保存，否则会因为舍入一直循环
    Func<Func<int, bool>, float[]> distance = from => {
        var d = Enumerable.Range(0, spot.Count).Select(i => from(i) ? 0f : 1f).ToArray();
        for (int pass = 0, moved = 1; moved > 0 && pass < 200; pass++) {
            guard(); moved = 0;
            foreach (var (a, b, l) in links) { if (d[a] < .02f && d[a] + l < d[b] - 1e-6f) { d[b] = d[a] + l; moved++; } if (d[b] < .02f && d[b] + l < d[a] - 1e-6f) { d[a] = d[b] + l; moved++; } }
        }
        return d;
    };
    var inside = Enumerable.Range(0, count).Select(t => Enumerable.Range(0, 3).All(k => wanted.Contains(region(bone0[tris[t * 3 + k]])))).ToArray();
    var focus = Enumerable.Range(0, count).Where(t => inside[t]).ToArray(); if (focus.Length == 0) throw new Exception("身体上没有这个部位");

    // 每个镜头里露出来的三角形。hole 会看到身体内部，soft 只会看到衣服内衬
    var zone = new int[count]; var zones = new List<int[]>();
    {
        Func<Vector3, Vector3Int> cell = x => Vector3Int.FloorToInt(x / .01f); var known = new Dictionary<Vector3Int, int>(); var keys = new List<Vector3Int>();
        foreach (var t in focus) {
            var c = cell((spot[tn[t * 3]] + spot[tn[t * 3 + 1]] + spot[tn[t * 3 + 2]]) / 3); if (!known.TryGetValue(c, out zone[t])) { known[c] = zone[t] = keys.Count; keys.Add(c); }
        }
        foreach (var c in keys) zones.Add(around.Where(o => known.ContainsKey(c + o)).Select(o => known[c + o]).ToArray());
    }
    var twin = new int[count];
    {
        var known = new Dictionary<(int, int, int), int>(); Func<int, int, int, (int, int, int)> key = (x, y, z) => { var l = new[] { x, y, z }; Array.Sort(l); return (l[0], l[1], l[2]); };
        for (var t = 0; t < count; t++) known[key(tn[t * 3], tn[t * 3 + 1], tn[t * 3 + 2])] = t;
        for (var t = 0; t < count; t++) twin[t] = known.TryGetValue(key(mirror[tn[t * 3]], mirror[tn[t * 3 + 1]], mirror[tn[t * 3 + 2]]), out var o) ? o : -1;
    }
    var shown = new bool[count]; var poke = new int[count]; var before = new int[moves.Length]; var sums = new int[zones.Count]; var even = false; var gone = new int[0];
    var left = new int[moves.Length]; Func<bool, int, int, List<(int p, bool below, (int t, int n)[] hole, (int t, int n)[] soft)>> peek = (first, from, to) => {
        var views = new List<(int, bool, (int, int)[], (int, int)[])>(); var off = new bool[count]; foreach (var t in gone) off[t] = true; Array.Clear(left, from, to - from);
        scan(go, skin, part, swing, strike, Enumerable.Range(from, to - from), focus, gone.Length > 0 ? gone : null, (p, dir, hits) => {
            foreach (var x in hits) if (x.Key < 0 && inside[-x.Key - 1]) { if (first) { poke[-x.Key - 1] += x.Value; before[p] += x.Value; } else if (!off[-x.Key - 1]) left[p] += x.Value; }
            views.Add((p, dir.y < -.5f, hits.Where(x => x.Key > 0 && x.Key < lining && inside[x.Key - 1]).Select(x => (x.Key - 1, x.Value)).ToArray(), hits.Where(x => x.Key > lining).Select(x => (x.Key - lining - 1, x.Value)).ToArray()));
        }); return views;
    };
    // 把看得见的地方补回来：同一个镜头里，1 厘米附近一共露出的面积超过限度时才补，零星的一两个像素不算
    Func<IEnumerable<(int p, (int t, int n)[] l)>, Func<int, bool>, int, Func<int, bool>, int> restore = (views, cut, limit, where) => {
        var found = 0; foreach (var (p, l) in views) {
            guard(); var mine = l.Where(x => cut(x.t)).ToArray(); if (mine.Length == 0) continue; Array.Clear(sums, 0, sums.Length); foreach (var x in mine) sums[zone[x.t]] += x.n;
            foreach (var x in mine) if (!shown[x.t] && zones[zone[x.t]].Sum(z => sums[z]) > limit && where(x.t)) { shown[x.t] = true; found++; if (even && twin[x.t] >= 0) shown[twin[x.t]] = true; }
        }
        return found;
    };
    // 从看得见的范围得出要删除的形状: 填平小缝，去掉细条，左右对称，再把边界修平滑
    var ring = Enumerable.Range(0, spot.Count).Select(i => new List<int>()).ToArray(); for (var t = 0; t < count; t++) if (inside[t]) for (var k = 0; k < 3; k++) ring[tn[t * 3 + k]].Add(t); var wide = new bool[spot.Count];
    Action<bool> shape = strict => {
        guard(); var free = new bool[spot.Count]; for (var t = 0; t < count; t++) if (inside[t]) for (var k = 0; k < 3; k++) free[tn[t * 3 + k]] = true;
        for (var t = 0; t < count; t++) if (!inside[t]) for (var k = 0; k < 3; k++) free[tn[t * 3 + k]] = false; for (var i = 0; i < free.Length; i++) free[i] &= wide[i];
        var able = (bool[])free.Clone(); var see = new bool[spot.Count]; for (var t = 0; t < count; t++) if (shown[t]) for (var k = 0; k < 3; k++) see[tn[t * 3 + k]] = true;
        var near = distance(i => see[i]); for (var i = 0; i < free.Length; i++) if (near[i] <= margin) free[i] = false;
        if (!strict) { var gap = distance(i => free[i]); var hole = distance(i => gap[i] > .006f); for (var i = 0; i < free.Length; i++) free[i] |= able[i] && hole[i] > .006f; }
        var deep = distance(i => !free[i]); var core = distance(i => deep[i] > .008f); for (var i = 0; i < free.Length; i++) free[i] &= core[i] <= .008f;
        if (!even) { var both = Enumerable.Range(0, free.Length).Count(i => free[i] && mirror[i] >= 0 && free[mirror[i]]); even = both > free.Count(x => x) * .75f; if (even) for (var t = 0; t < count; t++) if (shown[t] && twin[t] >= 0) shown[twin[t]] = true; }
        var inner = distance(i => !free[i]); var outer = distance(i => free[i]);
        var field = Enumerable.Range(0, free.Length).Select(i => free[i] ? Mathf.Min(inner[i], .02f) : -Mathf.Min(outer[i], .02f)).ToArray();
        if (even) field = field.Select((x, i) => mirror[i] >= 0 ? (x + field[mirror[i]]) / 2 : x).ToArray();
        for (var k = 0; k < 40; k++) {
            var sum = new float[field.Length]; var n = new int[field.Length]; foreach (var (a, b, _) in links) { sum[a] += field[b]; n[a]++; sum[b] += field[a]; n[b]++; }
            for (var i = 0; i < field.Length; i++) if (n[i] > 0) field[i] = (field[i] + sum[i] / n[i]) / 2;
        }
        var held = field.Select((x, i) => x > 0 && able[i] && (near[i] > margin / 2 || !strict && free[i])).ToArray(); Func<int, bool> all3 = t => held[tn[t * 3]] && held[tn[t * 3 + 1]] && held[tn[t * 3 + 2]];
        // 只有一条边相连的三角形是锯齿
        for (var k = 0; k < 4; k++) {
            var open = new Dictionary<(int, int), int>();
            foreach (var e in edges) {
                var x = e.Value.Where(all3).ToArray();
                if (x.Length == 1) { foreach (var i in new[] { e.Key.Item1, e.Key.Item2 }) open[(x[0], i)] = open.TryGetValue((x[0], i), out var c) ? c + 1 : 1; }
            }
            var tips = open.Where(x => x.Value == 2).Select(x => x.Key.Item2).ToArray(); if (tips.Length == 0) break; foreach (var i in tips) held[i] = false;
        }
        // 在边界附近 8 毫米内增减顶点，只要能让边界变短就保留
        Func<int, float> length = i => {
            var sum = 0f;
            foreach (var t in ring[i]) for (var k = 0; k < 3; k++) {
                int a = tn[t * 3 + k], b = tn[t * 3 + (k + 1) % 3]; if (a == b) continue; var e = edges[a < b ? (a, b) : (b, a)]; var n = 0; foreach (var x in e) if (all3(x)) n++;
                if (n == 1) sum += Vector3.Distance(spot[a], spot[b]) / (a == i || b == i ? 2 : 1);
            }
            return sum;
        };
        for (int pass = 0, moved = 1; moved > 0 && pass < 12; pass++) {
            guard(); moved = 0;
            for (var i = 0; i < held.Length; i++) {
                if (!able[i] || Mathf.Abs(field[i]) > .008f || !held[i] && near[i] <= margin / 2 && (strict || !free[i])) continue; var old = length(i); if (old == 0) continue; held[i] = !held[i];
                if (length(i) < old - 1e-5f) { moved++; if (even && mirror[i] >= 0) held[mirror[i]] = held[i]; } else held[i] = !held[i];
            }
        }
        // 只保留能解决穿模的整块
        var parent = Enumerable.Range(0, spot.Count).ToArray(); Func<int, int> root = null; root = x => { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; };
        gone = Enumerable.Range(0, count).Where(all3).ToArray(); foreach (var t in gone) { parent[root(tn[t * 3 + 1])] = root(tn[t * 3]); parent[root(tn[t * 3 + 2])] = root(tn[t * 3]); }
        var blocks = gone.GroupBy(t => root(tn[t * 3])).Where(g => g.Count() >= 40).ToDictionary(g => g.Key, g => g.ToArray());
        var useful = new HashSet<int>(blocks.Where(x => x.Value.Sum(t => poke[t]) > 100).Select(x => x.Key));
        foreach (var x in blocks) if (!useful.Contains(x.Key) && x.Value.Any(t => twin[t] >= 0 && all3(twin[t]) && useful.Contains(root(tn[twin[t] * 3])))) useful.Add(x.Key);
        gone = blocks.Where(x => useful.Contains(x.Key)).SelectMany(x => x.Value).ToArray(); if (gone.Length == 0) throw new Exception("这个部位没有能删除的地方：要么没有穿模，要么都看得见");
    };
    // 可以删除的范围：身体晃动时会动的部位，以及穿模的地方，都向外放宽 1 厘米
    Action<Func<int, bool>> widen = from => { var d = distance(from); for (var i = 0; i < wide.Length; i++) wide[i] |= d[i] < .01f; };
    {
        var swung = new float[spot.Count]; strike(0); var a = points(skin);
        for (var p = still; p < moves.Length; p++) {
            if (moves[p].Contains("时")) continue; strike(p); var b = points(skin); for (var i = 0; i < b.Length; i++) swung[node[i]] = Mathf.Max(swung[node[i]], Vector3.Distance(a[i], b[i]));
        }
        strike(0); widen(i => swung[i] > .005f);
    }
    // 先整片删除，再检查。从上面和侧面的开口看得见的皮肤要留下；从裙子下面往上看时，会看到身体内部才留下，看到衣服内衬没有关系
    Func<List<(int p, bool below, (int t, int n)[] hole, (int t, int n)[] soft)>, Func<int, bool>, int> calms = (l, lost) => restore(l.Select(x => (x.p, x.hole)), lost, ignore, t => true) + restore(l.Where(x => !x.below).Select(x => (x.p, x.soft)), lost, ignore, t => true);
    // 晃动时短暂露出的空洞，限度放宽，从裙子下面看时放得更宽，并且只在露出比穿模更明显的地方补
    Func<List<(int p, bool below, (int t, int n)[] hole, (int t, int n)[] soft)>, Func<int, bool>, int> sways = (l, lost) => {
        var loss = new int[zones.Count]; foreach (var x in l) foreach (var y in x.hole) loss[zone[y.t]] += y.n; foreach (var t in focus) loss[zone[t]] -= poke[t];
        var worse = zones.Select(z => z.Sum(i => (long)loss[i]) > 0).ToArray();
        return restore(l.Where(x => !x.below).Select(x => (x.p, x.hole)), lost, ignore * 8, t => worse[zone[t]]) + restore(l.Where(x => x.below).Select(x => (x.p, x.hole)), lost, ignore * 60, t => worse[zone[t]]);
    };
    gone = focus; var calm = peek(true, 0, still); var last = peek(true, still, moves.Length);
    {
        var hurt = new int[zones.Count]; foreach (var t in focus) hurt[zone[t]] += poke[t]; var at = new bool[spot.Count];
        foreach (var t in focus) if (poke[t] > 0 && zones[zone[t]].Sum(z => (long)hurt[z]) > 200) for (var k = 0; k < 3; k++) at[tn[t * 3 + k]] = true; widen(i => at[i]);
    }
    calms(calm, t => inside[t]); sways(last, t => inside[t]);
    // 修完以后重新检查，还有露出来的就继续补
    for (var round = 0; ; round++) {
        shape(round > 1); var lost = new HashSet<int>(gone); if (round < 2) foreach (var t in gone) shown[t] = false; calm = peek(false, 0, still); if (calms(calm, lost.Contains) > 0 && round < 8) continue;
        last = peek(false, still, moves.Length); if (sways(last, lost.Contains) == 0 || round >= 8) break;
    }
    var hollow = new HashSet<int>(gone);
    Func<IEnumerable<(int p, (int t, int n)[] l)>, string> most = l => {
        var best = l.Select(x => (x.p, n: x.l.Sum(y => hollow.Contains(y.t) ? y.n : 0))).OrderByDescending(x => x.n).FirstOrDefault(); return best.n + (best.n > 0 ? $"（{moves[best.p]}）" : "");
    };
    var solved = gone.Sum(t => (long)poke[t]); var total = focus.Sum(t => (long)poke[t]);
    // 先涂三角形内部，方便手工修改；再按顶点修正，因为 Mesh Cutter 只读取顶点所在的像素
    var uv = skin.sharedMesh.uv; mask = Enumerable.Repeat(new Color32(255, 255, 255, 255), size * size).ToArray(); var black = new Color32(0, 0, 0, 255); var white = new Color32(255, 255, 255, 255);
    var dropped = new HashSet<int>(gone.SelectMany(t => new[] { tn[t * 3], tn[t * 3 + 1], tn[t * 3 + 2] })); var drop = new HashSet<int>(tris.Where(i => dropped.Contains(node[i])));
    Func<Vector2, int> pixel = x => Mathf.Clamp((int)(Mathf.Repeat(x.x, 1) * size), 0, size - 1) + Mathf.Clamp((int)(Mathf.Repeat(x.y, 1) * size), 0, size - 1) * size;
    foreach (var t in gone) {
        Vector2 a = uv[tris[t * 3]] * size, b = uv[tris[t * 3 + 1]] * size, c = uv[tris[t * 3 + 2]] * size; var area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x); if (Mathf.Abs(area) < 1e-6f) continue;
        for (var y = Mathf.Max(0, (int)Mathf.Min(a.y, b.y, c.y)); y <= Mathf.Min(size - 1, (int)Mathf.Max(a.y, b.y, c.y)); y++) for (var x = Mathf.Max(0, (int)Mathf.Min(a.x, b.x, c.x)); x <= Mathf.Min(size - 1, (int)Mathf.Max(a.x, b.x, c.x)); x++) {
            float px = x + .5f, py = y + .5f; float s = ((b.x - px) * (c.y - py) - (b.y - py) * (c.x - px)) / area, r = ((c.x - px) * (a.y - py) - (c.y - py) * (a.x - px)) / area; if (s >= -.01f && r >= -.01f && s + r <= 1.01f) mask[x + y * size] = black;
        }
    }
    foreach (var i in drop) mask[pixel(uv[i])] = black; foreach (var i in tris.Distinct()) if (!drop.Contains(i)) mask[pixel(uv[i])] = white;

    // 给另一个实例加上遮罩，逐像素比较静止时删除前后的画面
    var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true); trash.Add(texture); texture.SetPixels32(mask); texture.Apply();
    var other = fresh();
    var body2 = other.transform.Find(bodyPath).GetComponent<SkinnedMeshRenderer>();
    attach(partOf(other).transform).GetComponent<nadena.dev.modular_avatar.core.vertex_filters.VertexFilterByMaskComponent>().MaskTexture = texture; bake(other);
    foreach (var s in other.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.forceMatrixRecalculationPerRender = true;
    var strike2 = motion(other, new HashSet<Transform>(bodies(other).SelectMany(main).Where(b => b))).strike; const int px2 = 384; rt = new RenderTexture(px2, px2, 24); cam.allowMSAA = false;
    var view = new Texture2D(px2, px2, TextureFormat.RGB24, false); trash.Add(view);
    var worst = (n: 0, p: 0, yaw: 0, pitch: 0f); var box = bounds(gone.SelectMany(t => new[] { v[tris[t * 3]], v[tris[t * 3 + 1]], v[tris[t * 3 + 2]] }), Quaternion.identity);
    var frame = Mathf.Max(box.size.magnitude * 1.5f, .3f); var hips = bone(go, HumanBodyBones.Hips); var local = hips.InverseTransformPoint(box.center);
    Action<int, float, int> look = (yaw, pitch, k) => {
        var c = hips.TransformPoint(local); var dir = Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
        cam.transform.position = c + dir * (frame / 2 / Mathf.Tan(cam.fieldOfView / 2 * Mathf.Deg2Rad)); cam.transform.LookAt(c, Mathf.Abs(pitch) > 75 ? go.transform.forward : Vector3.up);
        go.SetActive(k == 0); other.SetActive(k == 1);
    };
    for (var p = 0; p < still; p++) {
        guard(); strike(p); strike2(p);
        foreach (var pitch in new[] { -10f, 20, 55 }) for (var yaw = 0; yaw < 360; yaw += 45) {
            look(yaw, pitch, 0); snap(view, 0, 0); var a = view.GetPixels32(); look(yaw, pitch, 1); snap(view, 0, 0); var b = view.GetPixels32(); var n = 0; for (var i = 0; i < a.Length; i++) if (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b) > 40) n++;
            if (n > worst.n) worst = (n, p, yaw, pitch);
        }
    }
    var pair = new Texture2D(px2 * 4, px2, TextureFormat.RGB24, false); trash.Add(pair); strike(worst.p); strike2(worst.p); if (worst.n == 0) worst.yaw = 30; for (var k = 0; k < 2; k++) { look(worst.yaw, worst.pitch, k); snap(pair, k * px2, 0); }
    // 用网格示意图画出删除的形状，从删除部位的正面看
    { var lost = hollow; Func<Vector3, bool> close = x => (x - box.center).magnitude < frame; var show = Enumerable.Range(0, count).Where(t => close(v[tris[t * 3]])).ToArray(); var normal = gone.Aggregate(Vector3.zero, (s, t) => s + Vector3.Cross(v[tris[t * 3 + 1]] - v[tris[t * 3]], v[tris[t * 3 + 2]] - v[tris[t * 3]])).normalized;
        var plan = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; trash.Add(plan);
        plan.vertices = show.SelectMany(t => new[] { v[tris[t * 3]], v[tris[t * 3 + 1]], v[tris[t * 3 + 2]] }).Concat(show.SelectMany(t => new[] { v[tris[t * 3]], v[tris[t * 3 + 1]], v[tris[t * 3 + 2]] }).Select(x => x + normal * .0008f)).ToArray();
        var m = show.Length * 3;
        plan.colors32 = Enumerable.Range(0, m * 2).Select(i => {
            var x = lost.Contains(show[i % m / 3]);
            return i < m ? (x ? new Color32(200, 90, 90, 255) : new Color32(170, 195, 220, 255)) : (x ? new Color32(130, 50, 50, 255) : new Color32(120, 140, 165, 255));
        }).ToArray();
        plan.subMeshCount = 2; plan.SetIndices(Enumerable.Range(0, m).ToArray(), MeshTopology.Triangles, 0);
        plan.SetIndices(Enumerable.Range(0, show.Length).SelectMany(t => new[] { m + t * 3, m + t * 3 + 1, m + t * 3 + 1, m + t * 3 + 2, m + t * 3 + 2, m + t * 3 }).ToArray(), MeshTopology.Lines, 1);
        var paint = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave }; trash.Add(paint); paint.SetInt("_Cull", 2); paint.SetInt("_ZWrite", 1);
        paint.SetInt("_ZTest", 4); var board = EditorUtility.CreateGameObjectWithHideFlags("plan", HideFlags.HideAndDontSave, typeof(MeshFilter), typeof(MeshRenderer));
        SceneManager.MoveGameObjectToScene(board, scene); board.GetComponent<MeshFilter>().sharedMesh = plan; board.GetComponent<MeshRenderer>().sharedMaterials = new[] { paint, paint };
        go.SetActive(false); other.SetActive(false); cam.transform.position = box.center + normal * (frame / 2 / Mathf.Tan(cam.fieldOfView / 2 * Mathf.Deg2Rad)); cam.transform.LookAt(box.center); snap(pair, px2 * 2, 0); }
    pair.SetPixels32(px2 * 3, 0, px2, px2, Enumerable.Range(0, px2 * px2).Select(i => mask[i % px2 * size / px2 + i / px2 * size / px2 * size]).ToArray()); pair.Apply(); System.IO.File.WriteAllBytes((string)args["out"], pair.EncodeToPNG());
    Func<int, float> cm = n => Mathf.Round(n * frame / px2 * frame / px2 * 1e6f) / 100;
    result = new {
        image = (string)args["out"], body = bodyPath, triangles = gone.Length, removed = (tris.Length - body2.sharedMesh.triangles.Length) / 3,
        visible = worst.n == 0 ? "固定姿势下看不出差别" : $"固定姿势下最多相差 {cm(worst.n)} 平方厘米（{moves[worst.p]}，水平 {worst.yaw}，俯视 {worst.pitch}）",
        holes = $"单个镜头里能看到的身体空洞，单位平方毫米。静止时最多 {most(calm.Select(x => (x.p, x.hole)))}，晃动到极限时从上面和侧面看最多 {most(last.Where(x => !x.below).Select(x => (x.p, x.hole)))}，从裙子下面看最多 {most(last.Where(x => x.below).Select(x => (x.p, x.hole)))}",
        inside = $"皮肤换成衣服内衬的面积。静止时从上面和侧面看最多 {most(calm.Where(x => !x.below).Select(x => (x.p, x.soft)))}，从裙子下面看最多 {most(calm.Where(x => x.below).Select(x => (x.p, x.soft)))}",
        poke = $"穿出的面积减少 {(total > 0 ? 100 * solved / total : 0)}%",
        left = moves.Select((m, p) => (m, a: before[p], b: left[p])).GroupBy(x => x.m).Where(g => g.Max(x => x.a) > 1000).Select(g => $"{g.Key} {g.Max(x => x.a)} → {g.Max(x => x.b)}").ToArray(), pressed
    };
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
