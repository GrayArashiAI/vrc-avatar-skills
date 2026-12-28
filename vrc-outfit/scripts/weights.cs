// 让贴身的衣服跟着皮肤晃动，解决胸部等部位晃动时的穿模。把身体的权重复制到衣服网格的副本上，不修改原文件，静止时的形状不变。
// 参数: path、add、press 与 fit 相同, prefab = 要写入的服装 prefab, on = 穿模的部件，相对于服装根物体
//       out = 对比图的绝对路径，上排是现在，下排是修改后; dry = true 时只计算和对比，不写入; replace = true 时从商品的网格重新生成已有的副本
// 做法: 找出会晃动的骨骼，把附近皮肤的权重交给衣服，离开这个范围后逐渐恢复原来的权重。同步体型的形态键也改成跟着皮肤走，否则调整体型以后布料会对到另一块皮肤上
var prefab = (string)args["prefab"]; var on = (string)args["on"]; var outfit = System.IO.Path.GetFileNameWithoutExtension(prefab);
var dest = System.IO.Path.GetDirectoryName(prefab).Replace('\\', '/'); if (System.IO.Path.GetFileName(dest) != outfit) dest += "/" + outfit; dest += "/Meshes"; var file = $"{dest}/{System.IO.Path.GetFileName(on)}.asset";
var target = load(prefab).transform.Find(on)?.GetComponent<SkinnedMeshRenderer>(); if (!target || !target.sharedMesh) throw new Exception("找不到部件，或者部件没有骨骼绑定: " + on);
var made = AssetDatabase.LoadAssetAtPath<Mesh>(file); if (made && !flag("dry") && !flag("replace")) throw new Exception("已经有网格副本。确认要重新生成时加上 replace=true: " + file);
// 重新生成时从商品的网格开始，不在上一次的结果上继续改
var raw = made && target.sharedMesh == made ? PrefabUtility.GetCorrespondingObjectFromOriginalSource(target)?.sharedMesh : target.sharedMesh; if (!raw || raw == made) throw new Exception("找不到原来的网格");
// 单位米。离皮肤超过 reach 的布料不改；turned 是朝向不同时折算成的距离；even 和 flow 是权重和形态键的平滑范围，让叠在一起的几层布一起动；pinned 是不动的部件周围的过渡范围
const float reach = .035f, turned = .02f, even = .004f, flow = .008f, pinned = .02f;
Mesh mesh = null; object result = null;
stage(() => {
    Func<GameObject, SkinnedMeshRenderer> partOf = g => g.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => ("/" + AnimationUtility.CalculateTransformPath(s.transform, g.transform)).EndsWith("/" + outfit + "/" + on)) ?? throw new Exception($"path 里没有 {outfit}/{on}");
    Func<BoneWeight, (int b, float w)[]> parts = x => new[] { (x.boneIndex0, x.weight0), (x.boneIndex1, x.weight1), (x.boneIndex2, x.weight2), (x.boneIndex3, x.weight3) }.Where(y => y.Item2 > 0).ToArray();
    // 摆好一个 avatar，部件换成指定的网格。返回构建之后的身体、部件，以及各个姿势。ready 在构建之前调用
    Func<Mesh, Action<SkinnedMeshRenderer, SkinnedMeshRenderer>, (GameObject go, SkinnedMeshRenderer skin, SkinnedMeshRenderer part, HashSet<Transform> swing, string[] moves, int still, Action<int> strike)> dress = (m, ready) => {
        var g = place(); var skins = bodies(g); var p = partOf(g); var keep = Enumerable.Range(0, p.sharedMesh.blendShapeCount).Select(p.GetBlendShapeWeight).ToArray(); p.sharedMesh = m; for (var i = 0; i < keep.Length; i++) p.SetBlendShapeWeight(i, keep[i]);
        ready?.Invoke(skins.OrderByDescending(s => s.sharedMesh.vertexCount).First(), p); bake(g); foreach (var s in g.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.forceMatrixRecalculationPerRender = true;
        if (!p.enabled || !p.gameObject.activeInHierarchy) throw new Exception(on + " 没有显示");
        var bones = new HashSet<Transform>(skins.SelectMany(main).Where(b => b)); var (moves, _, still, strike, _) = motion(g, bones);
        return (g, skins.Where(s => s.enabled && s.gameObject.activeInHierarchy).OrderByDescending(s => s.sharedMesh.vertexCount).First(), p, new HashSet<Transform>(physBones(g).Where(t => !bones.Contains(t))), moves, still, strike);
    };
    // 构建会删除一部分身体，还可能移动骨骼，所以先记下完整的网格和骨骼。形态键的同步关系也要在构建之前读取
    Mesh bodyMesh = null; Transform[] bodyNow = null; var follow = new List<(int mine, int body)>(); var odd = new List<string>();
    var a = dress(raw, (whole, part) => {
        bodyMesh = whole.sharedMesh; bodyNow = whole.bones;
        foreach (var sync in part.GetComponents<nadena.dev.modular_avatar.core.ModularAvatarBlendshapeSync>()) foreach (var x in sync.Bindings) {
            if (x.ReferenceMesh?.Get(sync) != whole.gameObject) continue; var name = string.IsNullOrEmpty(x.LocalBlendshape) ? x.Blendshape : x.LocalBlendshape; int i = raw.GetBlendShapeIndex(name), j = bodyMesh.GetBlendShapeIndex(x.Blendshape); if (i < 0 || j < 0) continue;
            var simple = (!x.RemapCurveIsValid || Mathf.Abs(x.RemapCurve.Evaluate(50) - 50) < .5f) && raw.GetBlendShapeFrameCount(i) == 1 && Mathf.Abs(raw.GetBlendShapeFrameWeight(i, 0) - 100) < .1f; if (simple) follow.Add((i, j)); else odd.Add(name);
        }
    });
    a.strike(0); var root = a.go.transform; var n = raw.vertexCount;
    if (a.part.bones.Length != raw.bindposes.Length || a.part.sharedMesh.bindposes.Length != raw.bindposes.Length) throw new Exception("构建之后部件的骨骼数量变了，不能处理");
    // 完整的身体和部件，姿势与构建之后的 avatar 相同
    Func<SkinnedMeshRenderer, Mesh, Transform[], SkinnedMeshRenderer> twin = (like, m, b) => {
        var s = EditorUtility.CreateGameObjectWithHideFlags("twin", HideFlags.HideAndDontSave, typeof(SkinnedMeshRenderer)).GetComponent<SkinnedMeshRenderer>(); SceneManager.MoveGameObjectToScene(s.gameObject, scene);
        s.transform.SetPositionAndRotation(like.transform.position, like.transform.rotation); s.transform.localScale = like.transform.lossyScale; s.sharedMesh = m; s.bones = b; s.rootBone = like.rootBone; s.forceMatrixRecalculationPerRender = true;
        for (var i = 0; i < m.blendShapeCount; i++) { var j = like.sharedMesh.GetBlendShapeIndex(m.GetBlendShapeName(i)); if (j >= 0) s.SetBlendShapeWeight(i, like.GetBlendShapeWeight(j)); } return s;
    };
    var body = twin(a.skin, bodyMesh, bodyNow); var posed = UnityEngine.Object.Instantiate(raw); trash.Add(posed); posed.bindposes = a.part.sharedMesh.bindposes; var cloth = twin(a.part, posed, a.part.bones);
    var bv = points(body); var cv = points(cloth); Func<SkinnedMeshRenderer, Vector3[]> facing = s => { var m = new Mesh(); s.BakeMesh(m, true); var x = m.normals; UnityEngine.Object.DestroyImmediate(m); return x.Select(y => s.transform.TransformDirection(y).normalized).ToArray(); }; var bn = facing(body); var cn = facing(cloth);

    // 会晃动的骨骼：只有胸部等部位移动时，位置、角度或大小变了的骨骼。身体常常绑在内层、衣服绑在外层，所以上级骨骼也要检查
    var rest = bodyNow.Where(b => b).SelectMany(b => b.GetComponentsInParent<Transform>(true)).Where(b => b != root && b.IsChildOf(root)).Distinct().ToDictionary(b => b, b => (b.position, b.rotation, b.lossyScale)); var loose = new HashSet<Transform>();
    for (var p = a.still; p < a.moves.Length; p++) {
        if (a.moves[p].Contains("时")) continue; a.strike(p);
        foreach (var x in rest) if (Vector3.Distance(x.Key.position, x.Value.position) > .001f || Quaternion.Angle(x.Key.rotation, x.Value.rotation) > 1 || Vector3.Distance(x.Key.lossyScale, x.Value.lossyScale) > .01f) loose.Add(x.Key);
    }
    a.strike(0);
    // 身体的骨骼对应到部件的骨骼。合并骨架以后是同一个物体，或者是它下面位置相同的子物体；没有对应时用上一级
    var own = new Dictionary<Transform, int>(); for (var pass = 0; pass < 2; pass++) for (var i = 0; i < a.part.bones.Length; i++) {
        var b = a.part.bones[i]; if (!b) continue; if (pass == 1) { var up = b.parent; if (!up || Vector3.Distance(up.position, b.position) > .0005f || Quaternion.Angle(up.rotation, b.rotation) > .5f) continue; b = up; }
        if (!own.ContainsKey(b)) own[b] = i;
    }
    var used = new HashSet<int>(bodyMesh.boneWeights.SelectMany(parts).Select(x => x.b)); var sways = bodyNow.Select((b, i) => b && used.Contains(i) && loose.Contains(b)).ToArray(); var lacks = new HashSet<string>(); var map = new int[bodyNow.Length];
    for (var i = 0; i < map.Length; i++) {
        map[i] = -1; if (!bodyNow[i] || !used.Contains(i)) continue; for (var t = bodyNow[i]; t && t != root && map[i] < 0 && (!sways[i] || loose.Contains(t)); t = t.parent) if (own.TryGetValue(t, out var k)) map[i] = k;
        if (map[i] < 0 && sways[i]) lacks.Add(bodyNow[i].name);
    }
    if (!sways.Any(x => x)) throw new Exception("身体没有会晃动的部位");
    if (lacks.Count > 0) throw new Exception($"{on} 没有这些会晃动的骨骼，不能用权重解决: " + string.Join("、", lacks));
    var looseOwn = new HashSet<int>(Enumerable.Range(0, a.part.bones.Length).Where(i => a.part.bones[i] && loose.Any(b => a.part.bones[i].IsChildOf(b))));
    // 蝴蝶结、飘带等有自己的物理，这部分权重保持不变
    var free = new HashSet<int>(Enumerable.Range(0, a.part.bones.Length).Where(i => a.part.bones[i] && a.swing.Contains(a.part.bones[i]) && !rest.ContainsKey(a.part.bones[i]) && !map.Contains(i)));

    // 每块布料对应的皮肤：优先选离得近、朝向一致的，否则胸部下面的腰带会跟着胸部动。离皮肤越远，参考的范围越大，跨过胸口中间的布料会同时跟着左右两边
    var bw = bodyMesh.boneWeights.Select(parts).ToArray(); var cw = raw.boneWeights.Select(parts).ToArray(); Func<Vector3, Vector3Int> cell = x => Vector3Int.FloorToInt(x / reach); var around = Enumerable.Range(0, 27).Select(i => new Vector3Int(i % 3 - 1, i / 3 % 3 - 1, i / 9 - 1)).ToArray();
    var moving = new HashSet<Vector3Int>(Enumerable.Range(0, bv.Length).Where(i => bw[i].Any(x => sways[x.b])).SelectMany(i => around.Select(o => cell(bv[i]) + o)));
    var grid = Enumerable.Range(0, bv.Length).Where(i => moving.Contains(cell(bv[i]))).GroupBy(i => cell(bv[i])).ToDictionary(g => g.Key, g => g.ToArray()); var tie = new (int j, float g)[n][]; var fade = new float[n];
    System.Threading.Tasks.Parallel.For(0, n, i => {
        if (!moving.Contains(cell(cv[i]))) return; var near = new List<(int j, float d)>(); var least = reach; var plain = 0f;
        foreach (var o in around) if (grid.TryGetValue(cell(cv[i]) + o, out var l)) foreach (var j in l) { var d = Vector3.Distance(bv[j], cv[i]) + turned * (1 - Mathf.Abs(Vector3.Dot(bn[j], cn[i]))); if (d < reach) { near.Add((j, d)); if (d < least) { least = d; plain = Vector3.Distance(bv[j], cv[i]); } } }
        if (near.Count == 0) return; var size = Mathf.Max(.003f, plain); var best = near.Select(x => (x.j, g: Mathf.Exp((least * least - x.d * x.d) / (2 * size * size)))).Where(x => x.g > .01f).ToArray(); var sum = best.Sum(x => x.g); tie[i] = best.Select(x => (x.j, x.g / sum)).ToArray(); fade[i] = Mathf.SmoothStep(1, 0, least / reach * 2 - 1);
    });
    // 腰带、胸前的蝴蝶结等独立的部分，原来完全不跟着晃动时保持不变
    var firm = 0; {
        var still = new List<int>(); var parent = Enumerable.Range(0, n).ToArray(); Func<int, int> top = null; top = x => { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; };
        foreach (var g in Enumerable.Range(0, n).GroupBy(i => Vector3Int.RoundToInt(cv[i] * 20000))) foreach (var i in g) parent[top(i)] = top(g.First()); var t = raw.triangles; for (var i = 0; i < t.Length; i += 3) { parent[top(t[i + 1])] = top(t[i]); parent[top(t[i + 2])] = top(t[i]); }
        var pieces = Enumerable.Range(0, n).GroupBy(top).Where(g => g.Any(i => tie[i] != null)).Select(g => (l: g.ToArray(), sways: g.Max(i => cw[i].Where(x => looseOwn.Contains(x.b)).Sum(x => x.w)) >= .1f)).ToArray();
        if (pieces.Any(x => x.sways)) foreach (var x in pieces) if (!x.sways) { firm++; foreach (var i in x.l) { tie[i] = null; still.Add(i); } }
        // 被它们压住的布料也逐渐恢复原来的权重，否则会从腰带后面顶出来
        var pins = still.GroupBy(i => Vector3Int.FloorToInt(cv[i] / pinned)).ToDictionary(g => g.Key, g => g.ToArray());
        System.Threading.Tasks.Parallel.For(0, n, i => { if (tie[i] == null) return; var d = pinned; foreach (var o in around) if (pins.TryGetValue(Vector3Int.FloorToInt(cv[i] / pinned) + o, out var l)) foreach (var j in l) d = Mathf.Min(d, Vector3.Distance(cv[i], cv[j])); fade[i] *= Mathf.SmoothStep(0, 1, d / pinned * 1.5f - .5f); });
    }
    guard(); var tied = Enumerable.Range(0, n).Where(i => tie[i] != null).ToArray();
    // 按空间距离平滑。滚边等叠在一起的布料会一起动，左右胸部交界的地方也不会起皱
    Func<float, (int j, float g)[][]> nearby = size => {
        var r = size * 2.5f; var g = tied.GroupBy(i => Vector3Int.FloorToInt(cv[i] / r)).ToDictionary(x => x.Key, x => x.ToArray()); var o = new (int, float)[n][];
        System.Threading.Tasks.Parallel.ForEach(tied, i => {
            var l = new List<(int j, float g)>(); foreach (var c in around) if (g.TryGetValue(Vector3Int.FloorToInt(cv[i] / r) + c, out var q)) foreach (var j in q) { var d = (cv[j] - cv[i]).sqrMagnitude; if (d < r * r) l.Add((j, Mathf.Exp(-d / (2 * size * size)))); }
            var sum = l.Sum(x => x.g); o[i] = l.Select(x => (x.j, x.g / sum)).ToArray();
        });
        guard(); return o;
    };
    var want = new Dictionary<int, float>[n]; var calm = new Dictionary<int, float>[n]; Action<Dictionary<int, float>, int, float> add = (d, k, w) => d[k] = (d.TryGetValue(k, out var x) ? x : 0) + w;
    foreach (var i in tied) { want[i] = new Dictionary<int, float>(); foreach (var (j, g) in tie[i]) foreach (var (b, w) in bw[j]) if (map[b] >= 0) add(want[i], map[b], w * g); }
    { var l = nearby(even); foreach (var i in tied) { calm[i] = new Dictionary<int, float>(); foreach (var (j, g) in l[i]) foreach (var x in want[j]) add(calm[i], x.Key, x.Value * g); } }
    var weights = raw.boneWeights; var ease = new float[n]; var changed = 0;
    foreach (var i in tied) {
        var sum = calm[i].Values.Sum(); if (sum <= 0) continue; var loft = cw[i].Where(x => free.Contains(x.b)).Sum(x => x.w); var was = cw[i].Where(x => looseOwn.Contains(x.b)).Sum(x => x.w); var will = calm[i].Where(x => looseOwn.Contains(x.Key)).Sum(x => x.Value) / sum;
        var full = Mathf.SmoothStep(0, 1, Mathf.Max(was, will) / .1f) * fade[i]; ease[i] = full * (1 - loft); if (ease[i] < .001f) { ease[i] = 0; continue; }
        // 只换胸部等晃动部位的权重。手臂、肩膀等其他骨骼之间的比例尽量沿用商品原来的，避免换姿势时变形
        var calmer = new Dictionary<int, float>(); foreach (var x in calm[i]) if (!looseOwn.Contains(x.Key)) add(calmer, x.Key, x.Value / sum * .1f); foreach (var (b, w) in cw[i]) if (!looseOwn.Contains(b) && !free.Contains(b)) add(calmer, b, w); var share = calmer.Values.Sum();
        var mix = new Dictionary<int, float>(); foreach (var x in calm[i]) if (looseOwn.Contains(x.Key)) add(mix, x.Key, x.Value / sum * ease[i]); if (share > 0) foreach (var x in calmer) add(mix, x.Key, x.Value / share * (1 - will) * ease[i]); foreach (var (b, w) in cw[i]) add(mix, b, free.Contains(b) ? w : w * (1 - full));
        var top = mix.OrderByDescending(x => x.Value).ThenBy(x => x.Key).Take(4).Select(x => (b: x.Key, w: x.Value)).ToList(); var all = top.Sum(x => x.w); while (top.Count < 4) top.Add((0, 0));
        weights[i] = new BoneWeight { boneIndex0 = top[0].b, weight0 = top[0].w / all, boneIndex1 = top[1].b, weight1 = top[1].w / all, boneIndex2 = top[2].b, weight2 = top[2].w / all, boneIndex3 = top[3].b, weight3 = top[3].w / all }; changed++;
    }
    if (changed == 0) throw new Exception(on + " 没有盖住会晃动的部位");

    // 形态键：布料的位移改成和对应的皮肤相同，再调整原来的形状，抵消现在的数值带来的变化
    mesh = UnityEngine.Object.Instantiate(raw); trash.Add(mesh); mesh.name = System.IO.Path.GetFileName(on); mesh.boneWeights = weights;
    var bind = posed.bindposes; var now = a.part.bones.Select((b, i) => b ? b.localToWorldMatrix * bind[i] : Matrix4x4.identity).ToArray(); var turn = new Matrix4x4[n];
    Func<(int b, float w)[], Matrix4x4> back = l => { var m = new Matrix4x4(); foreach (var (b, w) in l) for (var e = 0; e < 16; e++) m[e] += now[b][e] * w; return m.inverse; };
    var moved = new Dictionary<int, Vector3[]>(); var basis = raw.vertices; var wide = nearby(flow);
    foreach (var i in tied) if (ease[i] > 0) { turn[i] = back(parts(weights[i])); basis[i] += turn[i].MultiplyPoint3x4(cv[i]) - back(cw[i]).MultiplyPoint3x4(cv[i]); }
    foreach (var (mine, theirs) in follow) {
        var keep = body.GetBlendShapeWeight(theirs); body.SetBlendShapeWeight(theirs, 0); var from = points(body); body.SetBlendShapeWeight(theirs, 100); var to = points(body); body.SetBlendShapeWeight(theirs, keep);
        if (!tied.Any(i => ease[i] > 0 && tie[i].Any(x => (to[x.j] - from[x.j]).sqrMagnitude > 1e-6f))) continue;   // 不影响这个部位
        var drift = new Vector3[n]; var push = new Vector3[n]; foreach (var i in tied) foreach (var (j, g) in tie[i]) push[i] += (to[j] - from[j]) * g;
        var old = new Vector3[n]; raw.GetBlendShapeFrameVertices(mine, 0, old, null, null); var fresh = (Vector3[])old.Clone(); var held = cloth.GetBlendShapeWeight(mine) / 100;
        // 调到另一种体型时，布料不能比原来更贴近皮肤
        var other = held > .5f ? -held : 1 - held; var gap = new float[n]; var away = new Vector3[n]; body.SetBlendShapeWeight(theirs, held > .5f ? 0 : 100); var skin2 = facing(body); body.SetBlendShapeWeight(theirs, keep);
        foreach (var i in tied) { if (ease[i] == 0) continue; var sum = Vector3.zero; foreach (var (j, g) in wide[i]) sum += push[j] * g; drift[i] = sum; foreach (var (j, g) in tie[i]) away[i] += skin2[j] * g; away[i] = away[i].normalized; gap[i] = Mathf.Max(0, Vector3.Dot((turn[i].inverse.MultiplyVector(old[i]) - sum) * other, away[i])); }
        foreach (var i in tied) { if (ease[i] == 0) continue; var lift = 0f; foreach (var (j, g) in wide[i]) lift += gap[j] * g; fresh[i] = Vector3.Lerp(old[i], turn[i].MultiplyVector(drift[i] + away[i] * lift / other), ease[i]); basis[i] += (old[i] - fresh[i]) * held; }
        moved[mine] = fresh;
    }
    mesh.vertices = basis; if (moved.Count > 0) {
        mesh.ClearBlendShapes(); for (var k = 0; k < raw.blendShapeCount; k++) for (var f = 0; f < raw.GetBlendShapeFrameCount(k); f++) {
            var d = new Vector3[n]; var dn = new Vector3[n]; var dt = new Vector3[n]; raw.GetBlendShapeFrameVertices(k, f, d, dn, dt); mesh.AddBlendShapeFrame(raw.GetBlendShapeName(k), raw.GetBlendShapeFrameWeight(k, f), moved.TryGetValue(k, out var x) ? x : d, dn, dt);
        }
    }
    foreach (var s in new[] { body, cloth }) UnityEngine.Object.DestroyImmediate(s.gameObject);

    // 比较修改前后穿出的面积，并找出改之前最明显的几个角度。只看改动范围附近 2 厘米内的皮肤
    var spots = tied.Where(i => ease[i] > .1f).Select(i => cv[i]).ToArray(); var zone = new HashSet<Vector3Int>(spots.SelectMany(x => around.Select(o => Vector3Int.FloorToInt(x / .02f) + o)));
    a.strike(0); var sv = points(a.skin); var tris = a.skin.sharedMesh.triangles; var focus = new HashSet<int>(Enumerable.Range(0, tris.Length / 3).Where(t => Enumerable.Range(0, 3).All(k => zone.Contains(Vector3Int.FloorToInt(sv[tris[t * 3 + k]] / .02f))))); if (focus.Count == 0) throw new Exception("部件附近没有皮肤");
    var sn = facing(a.skin); var front = Vector3.zero; foreach (var t in focus) front += sn[tris[t * 3]]; front.Normalize();
    var c = dress(mesh, null); c.strike(0); var shift = 0f; { var p = points(a.part); var q = points(c.part); if (p.Length == q.Length) shift = Enumerable.Range(0, p.Length).Max(i => Vector3.Distance(p[i], q[i])) * 1000; }
    // 静止时就已经穿出的体型不是晃动造成的，不放进图里
    int[] before = null; Func<int, int> calmOf = p => { var i = a.moves[p].IndexOf("时"); return before[i < 0 ? 0 : Mathf.Max(0, Array.IndexOf(a.moves, a.moves[p].Substring(0, i).Trim()))]; };
    var worst = new Dictionary<string, (int n, int p, Vector3 dir)>(); var rough = (n: 0, p: 0, dir: Vector3.forward); Func<(GameObject go, SkinnedMeshRenderer skin, SkinnedMeshRenderer part, HashSet<Transform> swing, string[] moves, int still, Action<int> strike), bool, int[]> count = (x, note) => {
        var sum = new int[x.moves.Length]; (note ? c : a).go.SetActive(false); x.go.SetActive(true);
        scan(x.go, x.skin, x.part, x.swing, x.strike, Enumerable.Range(0, sum.Length), focus, null, (p, dir, hits) => { var out2 = hits.Where(y => y.Key < 0 && focus.Contains(-y.Key - 1)).Sum(y => y.Value); sum[p] += out2;
            if (p < x.still || dir.y < -.5f || Vector3.Dot(dir, front) < .3f || note && worst.TryGetValue(x.moves[p], out var w) && out2 <= w.n) return; if (note) worst[x.moves[p]] = (out2, p, dir); else if (before[p] > calmOf(p) * 2 && out2 > rough.n) rough = (out2, p, dir);
        });
        return sum;
    };
    before = count(a, true); var after = count(c, false);
    const int size = 420; rt = new RenderTexture(size, size, 24) { antiAliasing = 4 };
    var show = worst.Values.Where(x => before[x.p] > calmOf(x.p) * 2).OrderByDescending(x => x.n).Take(4).ToArray(); if (show.Length > 0) {
        if (rough.n > 0) show = show.Append(rough).ToArray();
        // 身体用单一颜色显示，穿出来的位置更容易看清。头发和能脱掉的衣服不显示
        var flat = new Material(Shader.Find("Unlit/Color")) { hideFlags = HideFlags.HideAndDontSave, color = new Color(1, .35f, .75f) }; trash.Add(flat); foreach (var x in new[] { a, c }) {
            x.skin.sharedMaterials = x.skin.sharedMaterials.Select(_ => flat).ToArray(); var head = bone(x.go, HumanBodyBones.Head); var face = x.go.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>().VisemeSkinnedMesh;
            foreach (var q in x.go.GetComponentsInChildren<Renderer>(true)) if (q != x.skin && q != x.part && !(q is SkinnedMeshRenderer z && z.sharedMesh && !removable.Any(t => t && z.transform.IsChildOf(t)) && (z == face || !main(z).Any(b => b && b.IsChildOf(head))))) q.enabled = false;
        }
        var sheet = new Texture2D(size * show.Length, size * 2, TextureFormat.RGB24, false); trash.Add(sheet); var box = bounds(spots, Quaternion.identity); var frame = Mathf.Max(box.extents.magnitude * 1.9f, .2f);
        foreach (var (x, row) in new[] { (a, 1), (c, 0) }) { a.go.SetActive(row == 1); c.go.SetActive(row == 0); for (var k = 0; k < show.Length; k++) {
            x.strike(show[k].p); var dir = show[k].dir; cam.transform.position = box.center + dir * (frame / 2 / Mathf.Tan(cam.fieldOfView / 2 * Mathf.Deg2Rad)); cam.transform.LookAt(box.center, Mathf.Abs(dir.y) > .95f ? Vector3.forward : Vector3.up); snap(sheet, k * size, row * size); } }
        sheet.Apply(); System.IO.File.WriteAllBytes((string)args["out"], sheet.EncodeToPNG());
    }
    result = new {
        image = show.Length > 0 ? (string)args["out"] : "晃动时没有穿模，不用处理", columns = show.Select((x, i) => (rough.n > 0 && i == show.Length - 1 ? "修改后最明显的位置：" : "") + a.moves[x.p]).ToArray(), changed = $"{changed}/{n} 个顶点" + (firm > 0 ? $"，另有 {firm} 个独立的部分本来就不跟着晃动，保持不变" : ""), bones = Enumerable.Range(0, map.Length).Where(i => sways[i]).GroupBy(i => map[i]).Select(g => string.Join("、", g.Select(i => bodyNow[i].name)) + " → " + a.part.bones[g.Key].name).ToArray(), rest = $"静止时的形状最多相差 {shift:0.00} 毫米",
        shapes = moved.Keys.Select(raw.GetBlendShapeName).ToArray(), skipped = odd.ToArray(),
        left = a.moves.Select((m, p) => (m, x: before[p], y: after[p])).GroupBy(x => x.m).Where(g => g.Max(x => Mathf.Max(x.x, x.y)) > 1000).Select(g => $"{g.Key} {g.Max(x => x.x)} → {g.Max(x => x.y)}").ToArray(), pressed
    };
    if (!flag("dry")) trash.Remove(mesh);
});
if (flag("dry")) return new { written = false, file, result };
// 写入网格，已有副本时替换内容，引用不变
var at = "Assets"; foreach (var x in dest.Split('/').Skip(1)) { if (!AssetDatabase.IsValidFolder(at + "/" + x)) AssetDatabase.CreateFolder(at, x); at += "/" + x; }
if (made) { EditorUtility.CopySerialized(mesh, made); UnityEngine.Object.DestroyImmediate(mesh); mesh = made; EditorUtility.SetDirty(made); } else AssetDatabase.CreateAsset(mesh, file); AssetDatabase.SaveAssetIfDirty(mesh);
if (target.sharedMesh != mesh) {
    var root2 = PrefabUtility.LoadPrefabContents(prefab);
    try {
        var s = root2.transform.Find(on).GetComponent<SkinnedMeshRenderer>(); var keep = Enumerable.Range(0, s.sharedMesh.blendShapeCount).Select(s.GetBlendShapeWeight).ToArray(); var box = s.localBounds;
        s.sharedMesh = mesh; for (var i = 0; i < keep.Length; i++) s.SetBlendShapeWeight(i, keep[i]); s.localBounds = box; PrefabUtility.SaveAsPrefabAsset(root2, prefab);
    } finally { PrefabUtility.UnloadPrefabContents(root2); }
}
return new { written = true, file, result };
