// 换几个姿势，并让身体随物理晃动，检查身体有没有穿出衣服。穿模时列出可以用删除来解决的部位。不向工程写入文件。
// 参数: path、add、press 与 preview 相同, out = PNG 的绝对路径。图中洋红色是穿出衣服的位置。手脚和四肢有穿模时另外生成 <out>_close.png，放大最明显的几处
object result = null;
stage(() => {
    var go = place(); var eye = eyeHeight(go);
    var head = bone(go, HumanBodyBones.Head); if (!head) throw new Exception("需要 Humanoid 骨骼");
    var skins = bodies(go);
    var bodyShapes = skins.ToDictionary(s => s, s => s.sharedMesh); var ownBones = skins.ToDictionary(s => s, s => s.bones);
    // 部件已经用 Shape Changer 收缩的身体部位
    var shrunk = go.GetComponentsInChildren<nadena.dev.modular_avatar.core.ModularAvatarShapeChanger>(true).SelectMany(c => c.Shapes.Where(x => x.ChangeType == nadena.dev.modular_avatar.core.ShapeChangeType.Set && x.Value > 50).Select(x => (on: c.transform, mesh: x.Object?.referencePath, shape: x.ShapeName))).ToArray();
    bake(go);
    foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.forceMatrixRecalculationPerRender = true;   // 同一帧里要换几次姿势
    skins = skins.Where(s => s && s.enabled && s.gameObject.activeInHierarchy).OrderByDescending(s => s.sharedMesh.vertexCount).ToList();
    var skinMain = skins.ToDictionary(s => s, main);
    var bodyBones = new HashSet<Transform>(skins.SelectMany(s => skinMain[s]).Where(b => b));
    var (moves, posed, still, strike, region) = motion(go, bodyBones);
    // 裙摆等由 PhysBone 控制的部分在这里不会动，检查时忽略
    var swing = new HashSet<Transform>(physBones(go).Where(t => !bodyBones.Contains(t)));
    var alive = skins.ToDictionary(s => s, s => new HashSet<int>(s.sharedMesh.triangles));   // 没有三角形使用的顶点已经被删除
    var physics = scene.GetPhysicsScene();
    var cloth = new List<(SkinnedMeshRenderer smr, int[] tris, MeshCollider col, Mesh mesh, bool sheer)>();
    foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>()) {
        if (!s.enabled || !s.sharedMesh || skins.Contains(s) || s.sharedMesh.vertexCount == 0 || s.bones.Length == 0) continue;
        if (s.transform.parent == go.transform) continue;
        var m = main(s); if (m.Length == 0) continue; var tris = new List<int>(); var sheer = false;
        for (var k = 0; k < s.sharedMesh.subMeshCount; k++) {
            var t = s.sharedMesh.GetTriangles(k); var see = solid(s, k);   // 透明的地方遮不住身体，镂空的地方会透出皮肤
            for (var i = 0; i < t.Length; i += 3) { var b = m[t[i]]; if (!b || swing.Contains(b) || b.IsChildOf(head) || see[i / 3].most < .9f) continue; sheer |= see[i / 3].least < .9f; tris.Add(t[i]); tris.Add(t[i + 1]); tris.Add(t[i + 2]); }
        }
        if (tris.Count == 0) continue;
        var holder = EditorUtility.CreateGameObjectWithHideFlags(s.name, HideFlags.HideAndDontSave, typeof(MeshCollider)); SceneManager.MoveGameObjectToScene(holder, scene);
        var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; trash.Add(mesh);
        cloth.Add((s, tris.ToArray(), holder.GetComponent<MeshCollider>(), mesh, sheer));
    }
    var temp = new Mesh(); trash.Add(temp);
    // 蒙皮之后的世界坐标
    Func<SkinnedMeshRenderer, (Vector3[] v, Vector3[] n)> world = s => { s.BakeMesh(temp, true); var m = s.transform.localToWorldMatrix; return (temp.vertices.Select(m.MultiplyPoint3x4).ToArray(), temp.normals.Select(x => m.MultiplyVector(x).normalized).ToArray()); };
    // 收缩形态键：被移动的顶点大多朝身体内部移动。Shape Changer 默认删除含有移动超过 1 厘米的顶点的三角形，verts 是会消失的顶点
    var shrink = new List<(SkinnedMeshRenderer skin, string name, HashSet<int> verts)>();
    foreach (var s in skins) {
        var m = s.sharedMesh; var d = new Vector3[m.vertexCount]; var n = m.normals; var t = m.triangles;
        for (var k = 0; k < m.blendShapeCount; k++) {
            m.GetBlendShapeFrameVertices(k, m.GetBlendShapeFrameCount(k) - 1, d, null, null);
            var hit = Enumerable.Range(0, d.Length).Where(i => d[i].sqrMagnitude > 1e-4f).ToArray();
            if (hit.Length < 20 || hit.Length > d.Length * .5f || hit.Count(i => Vector3.Dot(d[i], n[i]) < 0) < hit.Length * .65f || hit.Count(alive[s].Contains) < hit.Length * .5f) continue;
            var inside = new HashSet<int>(hit); var left = new HashSet<int>(); for (var i = 0; i < t.Length; i += 3) if (!inside.Contains(t[i]) && !inside.Contains(t[i + 1]) && !inside.Contains(t[i + 2])) { left.Add(t[i]); left.Add(t[i + 1]); left.Add(t[i + 2]); }
            shrink.Add((s, m.GetBlendShapeName(k), new HashSet<int>(alive[s].Where(i => !left.Contains(i)))));
        }
    }

    // 原始姿势下，被删除的身体外面必须有衣服，否则会露出空洞。这里要算上裙摆，所以另外做一份完整的衣服
    var holes = new List<string>();
    {
        strike(0); var shells = new List<GameObject>();
        foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>().Where(s => s.enabled && s.sharedMesh && s.sharedMesh.vertexCount > 0 && s.transform.parent != go.transform)) {
            var t = Enumerable.Range(0, s.sharedMesh.subMeshCount).SelectMany(k => { var x = s.sharedMesh.GetTriangles(k); var see = solid(s, k); return x.Where((_, i) => see[i / 3].least >= .9f); }).ToArray(); if (t.Length == 0) continue;
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, vertices = world(s).v, triangles = t }; trash.Add(m);
            var shell = EditorUtility.CreateGameObjectWithHideFlags("shell", HideFlags.HideAndDontSave, typeof(MeshCollider)); SceneManager.MoveGameObjectToScene(shell, scene); shell.GetComponent<MeshCollider>().sharedMesh = m; shells.Add(shell);
        }
        Physics.SyncTransforms(); Func<Vector3, float, Vector3Int> cell = (v, o) => Vector3Int.RoundToInt(v * 2000 + Vector3.one * o);
        foreach (var s in skins) {
            // 用删除之前的网格重新蒙皮，和现在的网格比较位置，找出被删除的顶点
            var full = new GameObject("full").AddComponent<SkinnedMeshRenderer>(); SceneManager.MoveGameObjectToScene(full.gameObject, scene); full.transform.SetPositionAndRotation(s.transform.position, s.transform.rotation); full.sharedMesh = bodyShapes[s]; full.bones = ownBones[s]; full.rootBone = s.rootBone;
            for (var k = 0; k < full.sharedMesh.blendShapeCount; k++) { var j = s.sharedMesh.GetBlendShapeIndex(full.sharedMesh.GetBlendShapeName(k)); if (j >= 0) full.SetBlendShapeWeight(k, s.GetBlendShapeWeight(j)); }
            var now = world(s).v; var keep = new HashSet<Vector3Int>(alive[s].SelectMany(i => new[] { cell(now[i], 0), cell(now[i], .5f) })); var (v, n) = world(full); var fullMain = main(full);
            var lost = Enumerable.Range(0, v.Length).Where(i => !keep.Contains(cell(v[i], 0)) && !keep.Contains(cell(v[i], .5f))).ToArray();
            foreach (var g in lost.Where(i => !physics.Raycast(v[i] + n[i] * .15f, -n[i], out _, .18f)).GroupBy(i => region(fullMain[i])).Where(g => g.Count() >= 25)) holes.Add($"{g.Key}: 身体已删除，外面没有衣服，{g.Count()} 个顶点");
            // 再从各个角度看，被删除的地方有没有从开口、裙子下面露出来。按三角形的中心找出被删除的三角形
            var ft = full.sharedMesh.triangles; var nt = s.sharedMesh.triangles;
            Func<Vector3[], int[], int, float, Vector3Int> mid = (p, t, i, o) => Vector3Int.RoundToInt((p[t[i]] + p[t[i + 1]] + p[t[i + 2]]) / 3 * 5000 + Vector3.one * o);
            var rest = new HashSet<Vector3Int>(); for (var i = 0; i < nt.Length; i += 3) { rest.Add(mid(now, nt, i, 0)); rest.Add(mid(now, nt, i, .5f)); }
            var cut = Enumerable.Range(0, ft.Length / 3).Where(i => !rest.Contains(mid(v, ft, i * 3, 0)) && !rest.Contains(mid(v, ft, i * 3, .5f))).ToArray();
            if (cut.Length > 0) {
                // 只看外面有衣服盖着的部位。衣服按别的脚型制作时，原来的脚会伸到袜子外面，不是空洞
                var clad = Enumerable.Range(0, v.Length).Select(i => physics.Raycast(v[i] + n[i] * .15f, -n[i], out _, .15f)).ToArray();
                full.forceMatrixRecalculationPerRender = true; var lostSet = new HashSet<int>(cut.Where(i => clad[ft[i * 3]] && clad[ft[i * 3 + 1]] && clad[ft[i * 3 + 2]]));
                var worst = new Dictionary<(string where, bool below), (int n, int p)>();   // 只检查这几个姿势，所以裙摆等会摆动的布料也算遮挡
                scan(go, full, null, new HashSet<Transform>(), strike, Enumerable.Range(0, posed), cut, cut, (p, dir, hits) => {
                    foreach (var g in hits.Where(x => x.Key > 0 && x.Key < lining && lostSet.Contains(x.Key - 1)).GroupBy(x => region(fullMain[ft[(x.Key - 1) * 3]]))) {
                        var sum = g.Sum(x => x.Value); var key = (g.Key, dir.y < -.5f); if (!worst.TryGetValue(key, out var best) || sum > best.n) worst[key] = (sum, p);
                    }
                });
                foreach (var x in worst.Where(x => x.Value.n > 40)) holes.Add($"{x.Key.where}: {(x.Key.below ? "从正下方" : "从上面或侧面")}能看到身体被删除后的空洞，单个镜头里最多 {x.Value.n} 平方毫米（{moves[x.Value.p]}）");
            }
            UnityEngine.Object.DestroyImmediate(full.gameObject);
        }
        foreach (var x in shells) UnityEngine.Object.DestroyImmediate(x);
    }

    int w = 420, h = 700; rt = new RenderTexture(w, h, 24) { antiAliasing = 4 }; var sheet = new Texture2D(w * posed, h * 2, TextureFormat.RGB24, false); trash.Add(sheet);
    var paint = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave }; trash.Add(paint); paint.SetInt("_Cull", 0); paint.SetInt("_ZWrite", 1); paint.SetInt("_ZTest", 4);
    var mark = EditorUtility.CreateGameObjectWithHideFlags("mark", HideFlags.HideAndDontSave, typeof(MeshFilter), typeof(MeshRenderer)); SceneManager.MoveGameObjectToScene(mark, scene); mark.GetComponent<MeshRenderer>().sharedMaterial = paint;
    // 身体的碰撞体放在 Ignore Raycast 层，只用于判断衣服在身体的哪一侧
    var flesh = skins.ToDictionary(s => s, s => { var o = EditorUtility.CreateGameObjectWithHideFlags("flesh", HideFlags.HideAndDontSave, typeof(MeshCollider)); SceneManager.MoveGameObjectToScene(o, scene); o.layer = 2; return o.GetComponent<MeshCollider>(); });
    var fleshMesh = skins.ToDictionary(s => s, s => { var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; trash.Add(m); return m; });
    var poke = new List<(int p, string pose, string where, Collider part, float depth, SkinnedMeshRenderer skin, int i, Vector3 at, Vector3 normal)>(); var marks = new List<Mesh>(); var under = skins.ToDictionary(s => s, s => new bool[skinMain[s].Length]); var hurt = skins.ToDictionary(s => s, s => new HashSet<int>());
    var last = new Dictionary<Collider, Vector3[]>(); var torso = skins.ToDictionary(s => s, s => skinMain[s].Select(b => new[] { "Hips", "Spine", "Chest", "UpperChest" }.Contains(region(b))).ToArray());
    for (var p = 0; p < moves.Length; p++) {
        guard(); var title = moves[p]; strike(p);
        foreach (var c in cloth) {
            var shape = world(c.smr).v; if (last.TryGetValue(c.col, out var same) && !shape.Where((x, i) => (x - same[i]).sqrMagnitude > 1e-9f).Any()) continue; last[c.col] = shape;   // 没有动的衣服不用重建碰撞体
            c.col.sharedMesh = null; c.mesh.Clear(); c.mesh.vertices = shape; c.mesh.triangles = c.tris; c.col.sharedMesh = c.mesh;
        }
        Physics.SyncTransforms();
        var hips = bone(go, HumanBodyBones.Hips).position; var look = new Vector3(hips.x, hips.y - eye * .04f, hips.z); var size = eye * 1.6f;
        var eyes = Enumerable.Range(0, 24).Select(k => { var y = .85f - (k + .5f) * 1.7f / 24; var a = k * 2.39996f; return look + new Vector3(Mathf.Cos(a) * Mathf.Sqrt(1 - y * y), y, Mathf.Sin(a) * Mathf.Sqrt(1 - y * y)) * eye * 3; }).ToArray();
        var mv = new List<Vector3>(); var mt = new List<int>(); var baked = skins.ToDictionary(s => s, world);
        foreach (var s in skins) {
            var (v, n) = baked[s]; var bad = new bool[v.Length];
            var fm = fleshMesh[s]; flesh[s].sharedMesh = null; fm.Clear(); fm.vertices = v; fm.triangles = s.sharedMesh.triangles; flesh[s].sharedMesh = fm;
            for (var i = 0; i < v.Length; i++) {
                if (!alive[s].Contains(i) || (p > 0 && !under[s][i])) continue;   // 换姿势后只看原本在衣服里面的皮肤
                // 皮肤外侧 3 厘米内没有衣服，内侧 1 厘米内却有衣服的外表面，说明皮肤穿出来了。躯干换姿势后衣服可能陷得更深，放宽到 2.5 厘米；胸口中间这类离衣服较远的皮肤，8 厘米内有衣服就算在衣服里面
                if (physics.Raycast(v[i] + n[i] * .03f, -n[i], out var hit, .03f)) { under[s][i] = true; continue; }
                if (p == 0 && torso[s][i] && physics.Raycast(v[i] + n[i] * .08f, -n[i], out _, .08f)) under[s][i] = true;
                if (!physics.Raycast(v[i], -n[i], out hit, p > 0 && torso[s][i] ? .025f : .01f) || hit.distance < .001f) continue;
                if (flesh[s].Raycast(new Ray(hit.point, n[i]), out _, hit.distance - .001f)) continue;   // 衣服在身体另一侧，例如脚趾下面的鞋底
                bad[i] = under[s][i] = true; if (p >= still && hurt[s].Contains(i)) continue; var o = v[i] + n[i] * .001f;
                if (eyes.Count(e => Vector3.Dot(e - o, n[i]) > 0 && !physics.Raycast(e, (o - e).normalized, Vector3.Distance(e, o) - .001f) && !flesh[s].Raycast(new Ray(o, (e - o).normalized), out _, eye * 3)) > 1) {
                    hurt[s].Add(i); poke.Add((p, title, region(skinMain[s][i]) + (s == skins[0] ? "" : " 的 " + s.name), hit.collider, hit.distance, s, i, v[i], n[i]));
                }
            }
            var t = s.sharedMesh.triangles;
            for (var i = 0; i < t.Length; i += 3) if (bad[t[i]] || bad[t[i + 1]] || bad[t[i + 2]]) for (var k = 0; k < 3; k++) { mt.Add(mv.Count); mv.Add(v[t[i + k]] + n[t[i + k]] * .0006f); }
        }
        var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; trash.Add(mesh); mesh.SetVertices(mv); mesh.SetColors(mv.Select(_ => new Color(1, 0, 1)).ToList());
        mesh.SetTriangles(mt, 0); marks.Add(mesh); if (p >= posed) continue; mark.GetComponent<MeshFilter>().sharedMesh = mesh;
        aim(look, size, 30); snap(sheet, p * w, h); aim(look, size, 210); snap(sheet, p * w, 0);
    }
    sheet.Apply(); System.IO.File.WriteAllBytes((string)args["out"], sheet.EncodeToPNG());
    var groups = poke.GroupBy(x => (x.where, x.part)).Where(g => g.GroupBy(x => x.p).Max(x => x.Count()) > 2).OrderByDescending(g => g.Count()).ToArray();
    // 手脚和四肢在主图里太小，放大最明显的几处，上排是实际的样子，下排标出穿出的位置。躯干和大腿只看主图
    var limbs = groups.Where(g => new[] { "Foot", "Toes", "LowerLeg", "Hand", "Arm" }.Any(g.Key.where.Contains)).Take(4).ToArray();
    var close = limbs.Length == 0 ? null : System.IO.Path.ChangeExtension((string)args["out"], null) + "_close.png";
    if (close != null) {
        const int cell = 480; var top = limbs; UnityEngine.Object.DestroyImmediate(rt); rt = new RenderTexture(cell, cell, 24) { antiAliasing = 4 }; var zoom = new Texture2D(cell * top.Length, cell * 2, TextureFormat.RGB24, false); trash.Add(zoom);
        for (var k = 0; k < top.Length; k++) {
            var worst = top[k].GroupBy(x => x.p).OrderByDescending(x => x.Count()).First().ToArray(); strike(worst[0].p); mark.GetComponent<MeshFilter>().sharedMesh = marks[worst[0].p];
            // 左右两侧都有时只看较多的一侧
            var one = worst.GroupBy(x => x.at.x < 0).OrderByDescending(x => x.Count()).First().ToArray(); var b = new Bounds(one[0].at, Vector3.zero); foreach (var x in one) b.Encapsulate(x.at); var dir = one.Aggregate(Vector3.zero, (a, x) => a + x.normal); if (dir.magnitude < one.Length * .2f) dir = one[0].normal;
            var size = Mathf.Max(b.size.magnitude * 1.6f, eye * .12f); cam.transform.position = b.center + dir.normalized * (size / 2 / Mathf.Tan(cam.fieldOfView / 2 * Mathf.Deg2Rad)); cam.transform.LookAt(b.center);
            mark.SetActive(false); snap(zoom, k * cell, cell); mark.SetActive(true); snap(zoom, k * cell, 0);
        }
        zoom.Apply(); System.IO.File.WriteAllBytes(close, zoom.EncodeToPNG());
    }
    // 先看形态键：能解决穿模，并且删除后从外面看不到空洞。没有合适的形态键时才建议用遮罩
    var canDelete = new List<object>(); var useMask = new List<object>();
    foreach (var g in groups.GroupBy(g => (g.Key.part, g.First().skin))) {
        var (part, skin) = g.Key; var c = cloth.First(x => x.col == part); var path = AnimationUtility.CalculateTransformPath(c.smr.transform, go.transform); var bad = new HashSet<int>(g.SelectMany(x => x).Select(x => x.i));
        // 部件已经收缩了这个部位，剩下的一小块仍然穿出来时，把收缩改成删除
        var again = shrunk.Where(x => x.on && c.smr.transform.IsChildOf(x.on) && x.mesh == skin.name && shrink.Any(k => k.skin == skin && k.name == x.shape && k.verts.Count(bad.Contains) > 2)).GroupBy(x => x.on).ToArray();
        foreach (var x in again) canDelete.Add(new { by = AnimationUtility.CalculateTransformPath(x.Key, go.transform), alreadyShrunk = true, shapes = x.Select(y => y.mesh + "." + y.shape).Distinct().ToArray() });
        if (again.Length > 0) continue;
        var tris = skin.sharedMesh.triangles; var seen = exposed(go, skin, c.smr, swing, strike, still); var open = seen.Where(x => x.Value > 20).Select(x => x.Key).ToArray(); Func<HashSet<int>, int, bool> within = (set, t) => set.Contains(tris[t * 3]) && set.Contains(tris[t * 3 + 1]) && set.Contains(tris[t * 3 + 2]);
        // 开口边缘允许露出不超过 1% 的三角形
        var ok = shrink.Where(k => k.skin == skin && k.verts.Count(bad.Contains) > 2 && open.Count(t => within(k.verts, t)) <= Enumerable.Range(0, tris.Length / 3).Count(t => within(k.verts, t)) * .01f).ToList();
        // 只留能解决问题的最小范围
        ok.RemoveAll(k => ok.Any(o => o.name != k.name && o.verts.Count < k.verts.Count && !k.verts.Where(bad.Contains).Except(o.verts).Any()));
        ok.RemoveAll(k => ok.Any(o => o.name != k.name && o.verts.Count > k.verts.Count && k.verts.IsSubsetOf(o.verts)));
        if (ok.Count > 0) { canDelete.Add(new { by = path, cutout = c.sheer, shapes = ok.Select(k => skin.name + "." + k.name).ToArray() }); continue; }
        var show = new HashSet<int>(open.SelectMany(t => new[] { tris[t * 3], tris[t * 3 + 1], tris[t * 3 + 2] })); var fix = bad.Where(i => !show.Contains(i)).ToArray();
        if (fix.Length > 2) useMask.Add(new { by = path, cutout = c.sheer, region = string.Join(",", fix.GroupBy(i => region(skinMain[skin][i])).Where(x => x.Count() > 2).Select(x => x.Key)), solves = $"{fix.Length}/{bad.Count}" });
    }
    result = new {
        image = (string)args["out"], close, pressed, holes,
        poke = groups.Select(g => $"{g.Key.where} 穿出 {g.Key.part.name}，最深 {g.Max(x => x.depth) * 1000:0} mm，看得见的顶点数: " + string.Join("、", g.GroupBy(x => x.pose).Select(x => $"{x.Key} {x.Count()}"))).ToArray(),
        canDelete, useMask
    };
});
return result;
