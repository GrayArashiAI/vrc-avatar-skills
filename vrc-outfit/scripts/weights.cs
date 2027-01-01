// 让贴身的衣服跟着皮肤晃动，解决胸部等部位晃动时的穿模。只添加组件和遮罩，不修改也不复制网格。
// 需要 Bone Weight Modifier，以及带有 Transfer 的 Blend Shape Modifier，安装方法见 vrc-setup。
// 参数: path = 已经组合好的形象, prefab = 形象里的服装 prefab, on = 穿模的部件，相对于服装根物体, press 与 fit 相同
//       out = 对比图的绝对路径，上排是现在，下排是修改后; dry = true 时只计算和对比，不写入; replace = true 时重新生成已有的遮罩和组件
//       middle = 可选，胸口正中使用更宽平滑的范围，单位毫米，默认 0。压扁时胸口正中出现裂缝才需要，一般用 30
// 做法: 找出会晃动的骨骼，把附近皮肤的权重画成遮罩，由 Bone Weight Modifier 交给衣服，写在服装 prefab 里。
//       同步体型的形态键由 Blend Shape Modifier 改成跟着皮肤走，否则调整体型以后布料会对到另一块皮肤上。它要同时引用身体和衣服，所以写在形象 prefab 里
var path = (string)args["path"]; var prefab = (string)args["prefab"]; var on = (string)args["on"]; var outfit = System.IO.Path.GetFileNameWithoutExtension(prefab); var label = System.IO.Path.GetFileName(on);
var dest = System.IO.Path.GetDirectoryName(prefab).Replace('\\', '/'); if (System.IO.Path.GetFileName(dest) != outfit) dest += "/" + outfit; dest += "/Textures";
var target = load(prefab).transform.Find(on)?.GetComponent<SkinnedMeshRenderer>(); if (!target || !target.sharedMesh) throw new Exception("找不到部件，或者部件没有骨骼绑定: " + on); var raw = target.sharedMesh;
if (list("add").Length > 0 || path == prefab) throw new Exception("组件要引用形象里的身体，先用 compose 组合形象，path 写组合好的形象，不要写 add");
// 这两个工具的类型都不公开，只能按名字查找
var any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
Func<string, string, Type> type = (tool, name) => AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == $"net.nekobako.{tool}.Runtime")?.GetType($"net.nekobako.{tool}.Runtime.{name}");
Type tWeights = type("BoneWeightModifier", "BoneWeightModifier"), tWeight = type("BoneWeightModifier", "BoneWeightByMask"), tShapes = type("BlendShapeModifier", "BlendShapeModifier"), tShape = type("BlendShapeModifier", "BlendShape"), tFrame = type("BlendShapeModifier", "BlendShapeFrame");
Type tSample = type("BlendShapeModifier", "BlendShapeSampleExpression"), tMerge = type("BlendShapeModifier", "BlendShapeMergeExpression"), tFilter = type("BlendShapeModifier", "BlendShapeFilterByMaskExpression"), tTransfer = type("BlendShapeModifier", "BlendShapeTransferExpression");
if (tWeights == null) throw new Exception("工程里没有 Bone Weight Modifier，安装方法见 vrc-setup"); if (tTransfer == null) throw new Exception("工程里没有 Blend Shape Modifier，或者版本太旧，没有 Transfer。安装方法见 vrc-setup");
Action<object, string, object> put = (o, k, v) => o.GetType().GetField(k, any).SetValue(o, v); Func<object, string, System.Collections.IList> items = (o, k) => (System.Collections.IList)o.GetType().GetField(k, any).GetValue(o);
Func<Type, (string k, object v)[], object> make = (t, l) => { var o = Activator.CreateInstance(t, true); foreach (var (k, v) in l) put(o, k, v); return o; };
string nameW = "Weights_" + label, nameS = "Shapes_" + label;
var hasW = load(prefab).transform.Find(nameW); var hasS = load(path).transform.Find(nameS); var keepW = hasW && !flag("replace");
if (hasS && !flag("dry") && !flag("replace")) throw new Exception($"形象里已经有 {nameS}。确认要重新生成时加上 replace=true");
// 单位米。离皮肤超过 reach 的布料不改；turned 是朝向不同时折算成的距离；even 是权重的平滑范围，让叠在一起的几层布一起动
// 胸口正中 middle 以内用更宽的 broad 平滑，左右两边挤压时布料才不会交叠翻面。腰带等不动的部件周围，pinned 以内逐渐恢复原来的权重，near 以内不增加跟随胸部的比例，否则晃动时会被拉离腰带，露出折缝
const float reach = .035f, turned = .02f, even = .004f, broad = .025f, pinned = .012f, near = .09f; var middle = args["middle"] == null ? 0 : (float)args["middle"] / 1000;
const int size = 2048; var masks = new Dictionary<string, Color32[]>(); object result = null;
Action<GameObject, SkinnedMeshRenderer, Func<string, Texture2D>> addWeights = null, addShapes = null; Func<GameObject, SkinnedMeshRenderer> partOf = null;
stage(() => {
    partOf = g => g.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => ("/" + AnimationUtility.CalculateTransformPath(s.transform, g.transform)).EndsWith("/" + outfit + "/" + on)) ?? throw new Exception($"形象里没有 {outfit}/{on}");
    Func<BoneWeight, (int b, float w)[]> parts = x => new[] { (x.boneIndex0, x.weight0), (x.boneIndex1, x.weight1), (x.boneIndex2, x.weight2), (x.boneIndex3, x.weight3) }.Where(y => y.Item2 > 0).ToArray();
    // 摆好一个 avatar，去掉上次生成的组件。返回构建之后的身体、部件，以及各个姿势。ready 在构建之前调用
    Func<bool, Action<GameObject, SkinnedMeshRenderer, SkinnedMeshRenderer>, (GameObject go, SkinnedMeshRenderer skin, SkinnedMeshRenderer part, HashSet<Transform> swing, string[] moves, int still, Action<int> strike)> dress = (keep, ready) => {
        var g = place(); var skins = bodies(g); var p = partOf(g); foreach (var x in g.GetComponentsInChildren<Transform>(true).Where(x => x.name == nameS || x.name == nameW && !keep && p.transform.IsChildOf(x.parent)).ToArray()) UnityEngine.Object.DestroyImmediate(x.gameObject);
        ready?.Invoke(g, skins.OrderByDescending(s => s.sharedMesh.vertexCount).First(), p); bake(g); foreach (var s in g.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.forceMatrixRecalculationPerRender = true;
        if (!p.enabled || !p.gameObject.activeInHierarchy) throw new Exception(on + " 没有显示");
        var bones = new HashSet<Transform>(skins.SelectMany(main).Where(b => b)); var (moves, _, still, strike, _) = motion(g, bones);
        return (g, skins.Where(s => s.enabled && s.gameObject.activeInHierarchy).OrderByDescending(s => s.sharedMesh.vertexCount).First(), p, new HashSet<Transform>(physBones(g).Where(t => !bones.Contains(t))), moves, still, strike);
    };
    // 构建会删除一部分身体，还可能移动骨骼，所以先记下完整的网格和骨骼。形态键的同步关系也要在构建之前读取
    Mesh bodyMesh = null; Transform[] bodyNow = null; string bodyName = null; var hold = new Dictionary<int, float>(); var follow = new List<(int mine, int body)>(); var odd = new List<string>();
    var a = dress(false, (g, whole, part) => {
        bodyMesh = whole.sharedMesh; bodyNow = whole.bones; bodyName = whole.name;
        foreach (var sync in part.GetComponents<nadena.dev.modular_avatar.core.ModularAvatarBlendshapeSync>()) foreach (var x in sync.Bindings) {
            if (x.ReferenceMesh?.Get(sync) != whole.gameObject) continue; var name = string.IsNullOrEmpty(x.LocalBlendshape) ? x.Blendshape : x.LocalBlendshape; int i = raw.GetBlendShapeIndex(name), j = bodyMesh.GetBlendShapeIndex(x.Blendshape); if (i < 0 || j < 0) continue;
            var simple = (!x.RemapCurveIsValid || Mathf.Abs(x.RemapCurve.Evaluate(50) - 50) < .5f) && raw.GetBlendShapeFrameCount(i) == 1 && Mathf.Abs(raw.GetBlendShapeFrameWeight(i, 0) - 100) < .1f; if (simple) { follow.Add((i, j)); hold[i] = whole.GetBlendShapeWeight(j); } else odd.Add(name);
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
    var grid = Enumerable.Range(0, bv.Length).Where(i => moving.Contains(cell(bv[i]))).GroupBy(i => cell(bv[i])).ToDictionary(g => g.Key, g => g.ToArray()); var tie = new (int j, float g)[n][]; var fade = new float[n]; var gentle = Enumerable.Repeat(1f, n).ToArray();
    System.Threading.Tasks.Parallel.For(0, n, i => {
        if (!moving.Contains(cell(cv[i]))) return; var close = new List<(int j, float d)>(); var least = reach; var plain = 0f;
        foreach (var o in around) if (grid.TryGetValue(cell(cv[i]) + o, out var l)) foreach (var j in l) { var d = Vector3.Distance(bv[j], cv[i]) + turned * (1 - Mathf.Abs(Vector3.Dot(bn[j], cn[i]))); if (d < reach) { close.Add((j, d)); if (d < least) { least = d; plain = Vector3.Distance(bv[j], cv[i]); } } }
        if (close.Count == 0) return; var size = Mathf.Max(.003f, plain); var best = close.Select(x => (x.j, g: Mathf.Exp((least * least - x.d * x.d) / (2 * size * size)))).Where(x => x.g > .01f).ToArray(); var sum = best.Sum(x => x.g); tie[i] = best.Select(x => (x.j, x.g / sum)).ToArray(); fade[i] = Mathf.SmoothStep(1, 0, least / reach * 2 - 1);
    });
    // 腰带、胸前的蝴蝶结等独立的部分，原来完全不跟着晃动时保持不变
    var firm = 0; {
        var still = new List<int>(); var parent = Enumerable.Range(0, n).ToArray(); Func<int, int> top = null; top = x => { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; };
        foreach (var g in Enumerable.Range(0, n).GroupBy(i => Vector3Int.RoundToInt(cv[i] * 20000))) foreach (var i in g) parent[top(i)] = top(g.First()); var t = raw.triangles; for (var i = 0; i < t.Length; i += 3) { parent[top(t[i + 1])] = top(t[i]); parent[top(t[i + 2])] = top(t[i]); }
        var pieces = Enumerable.Range(0, n).GroupBy(top).Where(g => g.Any(i => tie[i] != null)).Select(g => (l: g.ToArray(), sways: g.Max(i => cw[i].Where(x => looseOwn.Contains(x.b)).Sum(x => x.w)) >= .1f)).ToArray();
        if (pieces.Any(x => x.sways)) foreach (var x in pieces) if (!x.sways) { firm++; foreach (var i in x.l) { tie[i] = null; still.Add(i); } }
        // 被它们压住的布料也逐渐恢复原来的权重，否则会从腰带后面顶出来
        var pins = still.GroupBy(i => Vector3Int.FloorToInt(cv[i] / near)).ToDictionary(g => g.Key, g => g.ToArray());
        System.Threading.Tasks.Parallel.For(0, n, i => { if (tie[i] == null) return; var d = near; foreach (var o in around) if (pins.TryGetValue(Vector3Int.FloorToInt(cv[i] / near) + o, out var l)) foreach (var j in l) d = Mathf.Min(d, Vector3.Distance(cv[i], cv[j])); fade[i] *= Mathf.SmoothStep(0, 1, d / pinned * 1.5f - .5f); gentle[i] = Mathf.SmoothStep(0, 1, d / near * 1.5f - .5f); });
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
    if (middle > 0) { var l = nearby(broad); foreach (var i in tied) {
        var s = Mathf.SmoothStep(1, 0, (Mathf.Abs(root.InverseTransformPoint(cv[i]).x) / middle - .3f) / .7f); if (s <= 0) continue;
        var m = new Dictionary<int, float>(); foreach (var x in calm[i]) add(m, x.Key, x.Value * (1 - s)); foreach (var (j, g) in l[i]) foreach (var x in want[j]) add(m, x.Key, x.Value * g * s); calm[i] = m;
    } }
    // 胸部长在 high 上，lows 是它下面的腰部骨骼。胸部下缘的布料跟着腰时，弯腰会被挤上去，皮肤却留在原处，所以把腰部的比例换给 high
    var high = loose.Where(x => !loose.Contains(x.parent)).Select(x => own.TryGetValue(x.parent, out var k) ? k : -1).FirstOrDefault(k => k >= 0); var lows = high < 0 || !a.part.bones[high] ? new int[0] : a.part.bones[high].GetComponentsInParent<Transform>(true).Where(x => x != a.part.bones[high] && own.ContainsKey(x)).Select(x => own[x]).ToArray();
    var weights = raw.boneWeights; var ease = new float[n]; var changed = 0;
    foreach (var i in tied) {
        var sum = calm[i].Values.Sum(); if (sum <= 0) continue; var loft = cw[i].Where(x => free.Contains(x.b)).Sum(x => x.w); var was = cw[i].Where(x => looseOwn.Contains(x.b)).Sum(x => x.w); var will = calm[i].Where(x => looseOwn.Contains(x.Key)).Sum(x => x.Value) / sum;
        var full = Mathf.SmoothStep(0, 1, Mathf.Max(was, will) / .1f) * fade[i]; ease[i] = full * (1 - loft); if (ease[i] < .001f) { ease[i] = 0; continue; }
        // 只换胸部等晃动部位的权重。手臂、肩膀等其他骨骼之间的比例尽量沿用商品原来的，避免换姿势时变形
        var calmer = new Dictionary<int, float>(); foreach (var x in calm[i]) if (!looseOwn.Contains(x.Key)) add(calmer, x.Key, x.Value / sum * .1f); foreach (var (b, w) in cw[i]) if (!looseOwn.Contains(b) && !free.Contains(b)) add(calmer, b, w);
        foreach (var k in lows) if (calmer.TryGetValue(k, out var bend)) { calmer[k] = bend * (1 - will); add(calmer, high, bend * will); } var share = calmer.Values.Sum(); var soft = will > 0 ? Mathf.Lerp(Mathf.Min(was, will), will, gentle[i]) / will : 1; will *= soft;
        var mix = new Dictionary<int, float>(); foreach (var x in calm[i]) if (looseOwn.Contains(x.Key)) add(mix, x.Key, x.Value / sum * soft * ease[i]); if (share > 0) foreach (var x in calmer) add(mix, x.Key, x.Value / share * (1 - will) * ease[i]); foreach (var (b, w) in cw[i]) add(mix, b, free.Contains(b) ? w : w * (1 - full));
        var top = mix.OrderByDescending(x => x.Value).ThenBy(x => x.Key).Take(4).Select(x => (b: x.Key, w: x.Value)).ToList(); var all = top.Sum(x => x.w); while (top.Count < 4) top.Add((0, 0));
        weights[i] = new BoneWeight { boneIndex0 = top[0].b, weight0 = top[0].w / all, boneIndex1 = top[1].b, weight1 = top[1].w / all, boneIndex2 = top[2].b, weight2 = top[2].w / all, boneIndex3 = top[3].b, weight3 = top[3].w / all }; changed++;
    }
    if (changed == 0) throw new Exception(on + " 没有盖住会晃动的部位");

    // 骨骼的遮罩。zone 是要改的范围；其余每根骨骼一张，先按 zone 清掉原来的权重，再按遮罩加上新的权重。zone 不是全白的地方会留下一部分原来的权重，要从遮罩里减去
    var slots = Enumerable.Range(0, raw.subMeshCount).Where(k => raw.GetIndices(k).Any(i => ease[i] > 0)).ToArray(); var uv = raw.uv; if (uv.Length != n) throw new Exception(on + " 没有 UV，不能使用遮罩");
    Func<string, int, string> title = (b, k) => $"Weight_{label}" + (slots.Length > 1 ? $"_{k}" : "") + (b == "" ? "" : "_" + b); Func<BoneWeight, int, float> of = (x, b) => parts(x).Where(y => y.b == b).Sum(y => y.w);
    Action<string, Func<int, float>> paint = (b, f) => { foreach (var k in slots) {
        var q = new float[size * size]; var t = raw.GetTriangles(k); if (!t.Any(i => f(i) > .002f)) continue; Func<int, int> wrap = x => (x % size + size) % size;
        // 先涂三角形内部，方便手工修改；再按顶点修正，因为组件只读取顶点所在的像素
        for (var i = 0; i < t.Length; i += 3) {
            float va = f(t[i]), vb = f(t[i + 1]), vc = f(t[i + 2]); if (va + vb + vc <= 0) continue; Vector2 pa = uv[t[i]] * size, pb = uv[t[i + 1]] * size, pc = uv[t[i + 2]] * size; var area = (pb.x - pa.x) * (pc.y - pa.y) - (pb.y - pa.y) * (pc.x - pa.x); if (Mathf.Abs(area) < 1e-6f) continue;
            int x0 = Mathf.FloorToInt(Mathf.Min(pa.x, pb.x, pc.x)), x1 = Mathf.Min(x0 + size, Mathf.FloorToInt(Mathf.Max(pa.x, pb.x, pc.x))), y0 = Mathf.FloorToInt(Mathf.Min(pa.y, pb.y, pc.y)), y1 = Mathf.Min(y0 + size, Mathf.FloorToInt(Mathf.Max(pa.y, pb.y, pc.y)));
            for (var y = y0; y <= y1; y++) for (var x = x0; x <= x1; x++) {
                float px = x + .5f, py = y + .5f, s = ((pb.x - px) * (pc.y - py) - (pb.y - py) * (pc.x - px)) / area, r = ((pc.x - px) * (pa.y - py) - (pc.y - py) * (pa.x - px)) / area; if (s < -.01f || r < -.01f || s + r > 1.01f) continue;
                var at = wrap(x) + wrap(y) * size; q[at] = Mathf.Max(q[at], va * s + vb * r + vc * (1 - s - r));
            }
        }
        foreach (var g in t.Distinct().GroupBy(i => wrap((int)(uv[i].x * size)) + wrap((int)(uv[i].y * size)) * size)) q[g.Key] = g.Average(f);
        masks[title(b, k)] = q.Select(x => { var v = (byte)Mathf.RoundToInt(Mathf.Clamp01(x) * 255); return new Color32(v, v, v, 255); }).ToArray(); guard();
    } };
    var was2 = raw.boneWeights; var bones = Enumerable.Range(0, raw.bindposes.Length).Where(b => a.part.bones[b] && Enumerable.Range(0, n).Any(i => ease[i] > 0 && Mathf.Abs(of(was2[i], b) - of(weights[i], b)) > .05f)).ToArray();
    Func<int, string> boneName = b => System.Text.RegularExpressions.Regex.Replace(target.bones[b].name, @"[\\/:*?""<>|=,]", "_") + (bones.Count(x => target.bones[x].name == target.bones[b].name) > 1 ? $"_{b}" : "");
    paint("", i => ease[i]); foreach (var b in bones) paint(boneName(b), i => { if (ease[i] <= 0) return 0; var rest2 = (1 - ease[i]) * of(was2[i], b); return Mathf.Clamp01((of(weights[i], b) - rest2) / Mathf.Max(.001f, 1 - rest2)); });
    addWeights = (g, part, mask) => {
        var up = part.transform; foreach (var _ in on.Split('/')) up = up.parent; var holder = new GameObject(nameW); holder.transform.SetParent(up, false);
        foreach (var b in bones) {
            var c = holder.AddComponent(tWeights); put(c, "Bone", part.bones[b]); put(c, "Renderer", part); var l = items(c, "Weights"); l.Clear();
            foreach (var k in slots) l.Add(make(tWeight, new (string, object)[] { ("Slot", k), ("Mask", mask(title("", k))), ("Weight", 0f) })); foreach (var k in slots) if (masks.ContainsKey(title(boneName(b), k))) l.Add(make(tWeight, new (string, object)[] { ("Slot", k), ("Mask", mask(title(boneName(b), k))), ("Weight", 1f) }));
        }
    };

    // 形态键：改动范围内换成从身体传递过来的位移，范围外保持原样。形态键现在不是 0 时，衣服是按这个体型贴合的，所以另加一个固定的形态键，抵消替换带来的变化
    var moved = follow.Where(x => {
        var keep = body.GetBlendShapeWeight(x.body); body.SetBlendShapeWeight(x.body, 0); var from = points(body); body.SetBlendShapeWeight(x.body, 100); var to = points(body); body.SetBlendShapeWeight(x.body, keep);
        return tied.Any(i => ease[i] > 0 && tie[i].Any(y => (to[y.j] - from[y.j]).sqrMagnitude > 1e-6f));   // 不影响这个部位的不处理
    }).ToArray();
    addShapes = (g, part, mask) => {
        var skin = g.transform.Find(bodyName).GetComponent<SkinnedMeshRenderer>(); foreach (var (mine, theirs) in follow) part.SetBlendShapeWeight(mine, hold[mine]);   // 传递时要求衣服和身体是同一种体型
        if (moved.Length == 0) return; var holder = new GameObject(nameS); holder.transform.SetParent(g.transform, false); var c = holder.AddComponent(tShapes); put(c, "Renderer", part); var l = items(c, "Shapes"); l.Clear();
        Func<string, float, object> sample = (name, w) => make(tSample, new (string, object)[] { ("Name", name), ("Weight", w) }); Func<string, float, object> transfer = (name, w) => make(tTransfer, new (string, object)[] { ("Renderer", skin), ("Name", name), ("Weight", w) });
        Func<object[], object> merge = x => { var o = make(tMerge, new (string, object)[0]); var e = items(o, "Expressions"); e.Clear(); foreach (var y in x) e.Add(y); return o; };
        Func<Func<object>, object[]> inside = x => slots.Select(k => make(tFilter, new (string, object)[] { ("Slot", k), ("Mask", mask(title("", k))), ("Expression", x()) })).ToArray();
        Action<string, float, object> add2 = (name, w, x) => { var f = make(tFrame, new (string, object)[] { ("Weight", 100f), ("Expression", x) }); var s = make(tShape, new (string, object)[] { ("Name", name), ("Weight", w) }); var e = items(s, "Frames"); e.Clear(); e.Add(f); l.Add(s); };
        foreach (var (mine, theirs) in moved) {
            var name = raw.GetBlendShapeName(mine); var from = bodyMesh.GetBlendShapeName(theirs); var h = hold[mine];
            if (h != 0) { var x = inside(() => merge(new[] { sample(name, h), transfer(from, -h) })); add2(name + "_Fit", 100, x.Length == 1 ? x[0] : merge(x)); }
            add2(name, h, merge(inside(() => merge(new[] { transfer(from, 100), sample(name, -100) })).Prepend(sample(name, 100)).ToArray()));
        }
    };
    foreach (var s in new[] { body, cloth }) UnityEngine.Object.DestroyImmediate(s.gameObject);
    var drawn = masks.ToDictionary(x => x.Key, x => { var t = new Texture2D(size, size, TextureFormat.RGBA32, false, true); trash.Add(t); t.SetPixels32(x.Value); t.Apply(); return t; });

    // 比较修改前后穿出的面积，并找出改之前最明显的几个角度。只看改动范围附近 2 厘米内的皮肤
    var spots = tied.Where(i => ease[i] > .1f).Select(i => cv[i]).ToArray(); var zone = new HashSet<Vector3Int>(spots.SelectMany(x => around.Select(o => Vector3Int.FloorToInt(x / .02f) + o)));
    a.strike(0); var sv = points(a.skin); var tris = a.skin.sharedMesh.triangles; var focus = new HashSet<int>(Enumerable.Range(0, tris.Length / 3).Where(t => Enumerable.Range(0, 3).All(k => zone.Contains(Vector3Int.FloorToInt(sv[tris[t * 3 + k]] / .02f))))); if (focus.Count == 0) throw new Exception("部件附近没有皮肤");
    var sn = facing(a.skin); var front = Vector3.zero; foreach (var t in focus) front += sn[tris[t * 3]]; front.Normalize();
    var c = dress(keepW, (g, whole, part) => { if (!keepW) addWeights(g, part, x => drawn[x]); addShapes(g, part, x => drawn[x]); }); c.strike(0); var shift = 0f; { var p = points(a.part); var q = points(c.part); if (p.Length == q.Length) shift = Enumerable.Range(0, p.Length).Max(i => Vector3.Distance(p[i], q[i])) * 1000; }
    // 构建之后的权重和计算结果的差别。左右两边共用同一块贴图时，遮罩不能分别记录
    var off = 0; { var got = c.part.sharedMesh.boneWeights; if (got.Length == n) for (var i = 0; i < n; i++) if (ease[i] > 0 && bones.Any(b => Mathf.Abs(of(got[i], b) - of(weights[i], b)) > .1f)) off++; }
    // 静止时就已经穿出的体型不是晃动造成的，不放进图里
    int[] before = null; Func<int, int> calmOf = p => { var i = a.moves[p].IndexOf("时"); return before[i < 0 ? 0 : Mathf.Max(0, Array.IndexOf(a.moves, a.moves[p].Substring(0, i).Trim()))]; };
    var worst = new Dictionary<string, (int n, int p, Vector3 dir)>(); var rough = (n: 0, p: 0, dir: Vector3.forward); Func<(GameObject go, SkinnedMeshRenderer skin, SkinnedMeshRenderer part, HashSet<Transform> swing, string[] moves, int still, Action<int> strike), bool, int[]> count = (x, note) => {
        var sum = new int[x.moves.Length]; (note ? c : a).go.SetActive(false); x.go.SetActive(true);
        scan(x.go, x.skin, x.part, x.swing, x.strike, Enumerable.Range(0, sum.Length), focus, null, (p, dir, hits) => { var out2 = hits.Where(y => y.Key < 0 && focus.Contains(-y.Key - 1)).Sum(y => y.Value); sum[p] += out2;
            if (p < x.still && x.moves[p] != "弯腰坐下" || dir.y < -.5f || Vector3.Dot(dir, front) < .3f || note && worst.TryGetValue(x.moves[p], out var w) && out2 <= w.n) return; if (note) worst[x.moves[p]] = (out2, p, dir); else if (before[p] > calmOf(p) * 2 && out2 > rough.n) rough = (out2, p, dir);
        });
        return sum;
    };
    before = count(a, true); var after = count(c, false);
    const int pic = 420; rt = new RenderTexture(pic, pic, 24) { antiAliasing = 4 };
    var show = worst.Values.Where(x => before[x.p] > calmOf(x.p) * 2).OrderByDescending(x => x.n).Take(4).ToArray(); if (show.Length > 0) {
        if (rough.n > 0) show = show.Append(rough).ToArray();
        // 身体用单一颜色显示，穿出来的位置更容易看清。头发和能脱掉的衣服不显示
        var flat = new Material(Shader.Find("Unlit/Color")) { hideFlags = HideFlags.HideAndDontSave, color = new Color(1, .35f, .75f) }; trash.Add(flat); foreach (var x in new[] { a, c }) {
            x.skin.sharedMaterials = x.skin.sharedMaterials.Select(_ => flat).ToArray(); var head = bone(x.go, HumanBodyBones.Head); var face = x.go.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>().VisemeSkinnedMesh;
            foreach (var q in x.go.GetComponentsInChildren<Renderer>(true)) if (q != x.skin && q != x.part && !(q is SkinnedMeshRenderer z && z.sharedMesh && !removable.Any(t => t && z.transform.IsChildOf(t)) && (z == face || !main(z).Any(b => b && b.IsChildOf(head))))) q.enabled = false;
        }
        var sheet = new Texture2D(pic * show.Length, pic * 2, TextureFormat.RGB24, false); trash.Add(sheet); var box = bounds(spots, Quaternion.identity); var frame = Mathf.Max(box.extents.magnitude * 1.9f, .2f);
        foreach (var (x, row) in new[] { (a, 1), (c, 0) }) { a.go.SetActive(row == 1); c.go.SetActive(row == 0); for (var k = 0; k < show.Length; k++) {
            x.strike(show[k].p); var dir = show[k].dir; cam.transform.position = box.center + dir * (frame / 2 / Mathf.Tan(cam.fieldOfView / 2 * Mathf.Deg2Rad)); cam.transform.LookAt(box.center, Mathf.Abs(dir.y) > .95f ? Vector3.forward : Vector3.up); snap(sheet, k * pic, row * pic); } }
        sheet.Apply(); System.IO.File.WriteAllBytes((string)args["out"], sheet.EncodeToPNG());
    }
    result = new {
        image = show.Length > 0 ? (string)args["out"] : "晃动时没有穿模，不用处理", columns = show.Select((x, i) => (rough.n > 0 && i == show.Length - 1 ? "修改后最明显的位置：" : "") + a.moves[x.p]).ToArray(), changed = $"{changed}/{n} 个顶点" + (firm > 0 ? $"，另有 {firm} 个独立的部分本来就不跟着晃动，保持不变" : ""), bones = Enumerable.Range(0, map.Length).Where(i => sways[i]).GroupBy(i => map[i]).Select(g => string.Join("、", g.Select(i => bodyNow[i].name)) + " → " + a.part.bones[g.Key].name).ToArray(), rest = $"静止时的形状最多相差 {shift:0.00} 毫米", mismatch = $"{off} 个顶点的权重和计算结果不同", masks = keepW ? new[] { "保留服装里已有的组件和遮罩" } : masks.Keys.ToArray(),
        shapes = moved.Select(x => raw.GetBlendShapeName(x.mine)).ToArray(), skipped = odd.ToArray(),
        left = a.moves.Select((m, p) => (m, x: before[p], y: after[p])).GroupBy(x => x.m).Where(g => g.Max(x => Mathf.Max(x.x, x.y)) > 1000).Select(g => $"{g.Key} {g.Max(x => x.x)} → {g.Max(x => x.y)}").ToArray(), pressed
    };
});
if (flag("dry")) return new { written = false, result };
// 先写遮罩和服装 prefab，再写形象 prefab
if (!keepW) {
    var at = "Assets"; foreach (var x in dest.Split('/').Skip(1)) { if (!AssetDatabase.IsValidFolder(at + "/" + x)) AssetDatabase.CreateFolder(at, x); at += "/" + x; }
    foreach (var x in masks) {
        var file = $"{dest}/{x.Key}.png"; var t = new Texture2D(size, size, TextureFormat.RGB24, false); t.SetPixels32(x.Value); System.IO.File.WriteAllBytes(file, t.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(file); var import = (TextureImporter)AssetImporter.GetAtPath(file); import.sRGBTexture = false; import.mipmapEnabled = false; import.filterMode = FilterMode.Point; import.isReadable = true; import.maxTextureSize = size; import.textureCompression = TextureImporterCompression.Uncompressed; import.SaveAndReimport();
    }
}
Func<string, Texture2D> saved = x => AssetDatabase.LoadAssetAtPath<Texture2D>($"{dest}/{x}.png") ?? throw new Exception($"找不到遮罩 {x}，加上 replace=true 重新生成");
Action<string, string, Action<GameObject>> edit = (file, old, change) => {
    var root2 = PrefabUtility.LoadPrefabContents(file); try { var last = root2.transform.Find(old); if (last) UnityEngine.Object.DestroyImmediate(last.gameObject); change(root2); PrefabUtility.SaveAsPrefabAsset(root2, file); } finally { PrefabUtility.UnloadPrefabContents(root2); }
};
if (!keepW) edit(prefab, nameW, g => addWeights(g, g.transform.Find(on).GetComponent<SkinnedMeshRenderer>(), saved));
edit(path, nameS, g => addShapes(g, partOf(g), saved));
return new { written = true, outfit = keepW ? "没有修改" : prefab, avatar = path, folder = dest, result };
