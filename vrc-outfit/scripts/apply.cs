// 按 spec 给服装 prefab 添加适配组件和菜单。默认只添加；fit 里写了 "replace": true 时，会把已有的形态键设置改成 spec 里的值。
// 参数: spec = spec JSON 文件的绝对路径; dry = true 时只检查不写入
var spec = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText((string)args["spec"]));
var dry = args["dry"] != null && (bool)args["dry"];
var path = (string)spec["prefab"];
var baseRoot = AssetDatabase.LoadAssetAtPath<GameObject>((string)spec["base"]);
if (!baseRoot) throw new Exception("找不到 base: " + spec["base"]);
if (!AssetDatabase.LoadAssetAtPath<GameObject>(path)) throw new Exception("找不到 prefab: " + path);
var log = new List<string>(); var errors = new List<string>();
var root = PrefabUtility.LoadPrefabContents(path);
try {
    // spec 里的路径都相对于 avatar 根物体；服装自己的部件写成 <服装名>/<部件>，with 里的发型写成 <发型名>/<部件>
    var with = (spec["with"] ?? new Newtonsoft.Json.Linq.JArray()).Select(x => AssetDatabase.LoadAssetAtPath<GameObject>((string)x) ?? throw new Exception("找不到 prefab: " + x)).ToArray();
    Func<string, Transform> find = p => p == root.name ? root.transform : p.StartsWith(root.name + "/") ? root.transform.Find(p.Substring(root.name.Length + 1)) : with.Where(w => p.StartsWith(w.name + "/")).Select(w => w.transform.Find(p.Substring(w.name.Length + 1))).FirstOrDefault(t => t) ?? baseRoot.transform.Find(p);
    // 服装自己的部件同时记录物体本身，之后重命名服装时引用不会失效；素体部件不在这个 prefab 里，只能记录路径
    var target = typeof(nadena.dev.modular_avatar.core.AvatarObjectReference).GetField("targetObject", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    Func<string, nadena.dev.modular_avatar.core.AvatarObjectReference> reference = p => {
        var r = new nadena.dev.modular_avatar.core.AvatarObjectReference { referencePath = p };
        if (p.StartsWith(root.name + "/")) target.SetValue(r, find(p).gameObject);
        return r;
    };
    Action<GameObject, IEnumerable<string>> hide = (go, targets) => {
        var own = go.GetComponents<nadena.dev.modular_avatar.core.ModularAvatarObjectToggle>().FirstOrDefault(PrefabUtility.IsAddedComponentOverride);
        var all = go.GetComponents<nadena.dev.modular_avatar.core.ModularAvatarObjectToggle>().SelectMany(c => c.Objects).Select(o => o.Object?.referencePath).ToList();
        foreach (var t in targets) {
            if (!find(t)) { errors.Add($"{go.name}: 找不到要隐藏的物体 {t}"); continue; }
            if (all.Contains(t)) { log.Add($"保留 {go.name}: 已经处理了 {t}"); continue; }
            if (!own) own = go.AddComponent<nadena.dev.modular_avatar.core.ModularAvatarObjectToggle>();
            own.Objects.Add(new nadena.dev.modular_avatar.core.ToggledObject { Object = reference(t), Active = false });
            log.Add($"添加 {go.name}: 隐藏 {t}");
        }
    };
    foreach (var f in spec["fit"] ?? new Newtonsoft.Json.Linq.JArray()) {
        var on = (string)f["on"] == "" ? root.transform : root.transform.Find((string)f["on"]);   // 空字符串表示服装根物体
        if (!on) { errors.Add("找不到部件 " + f["on"]); continue; }
        if (f["hide"] != null) hide(on.gameObject, f["hide"].Select(x => (string)x));
        foreach (var pair in (f["shapes"] as Newtonsoft.Json.Linq.JObject)?.Properties() ?? Enumerable.Empty<Newtonsoft.Json.Linq.JProperty>()) {
            // 写法 "Body_base.Foot_heels": 100；值为 "delete" 时删除对应网格
            var dot = pair.Name.IndexOf('.'); var mesh = pair.Name.Substring(0, dot); var shape = pair.Name.Substring(dot + 1);
            var smr = find(mesh)?.GetComponent<SkinnedMeshRenderer>();
            if (!smr || smr.sharedMesh.GetBlendShapeIndex(shape) < 0) { errors.Add($"{on.name}: 找不到形态键 {pair.Name}"); continue; }
            var comps = on.GetComponents<nadena.dev.modular_avatar.core.ModularAvatarShapeChanger>();
            var type = pair.Value.Type == Newtonsoft.Json.Linq.JTokenType.String ? nadena.dev.modular_avatar.core.ShapeChangeType.Delete : nadena.dev.modular_avatar.core.ShapeChangeType.Set;
            var value = type == nadena.dev.modular_avatar.core.ShapeChangeType.Delete ? 100 : (float)pair.Value;
            var had = comps.SelectMany(c => c.Shapes.Select(x => (c, x))).Where(y => y.x.Object?.referencePath == mesh && y.x.ShapeName == shape).ToArray();
            if (had.Length > 0) {
                var text = string.Join("、", had.Select(y => y.x.ChangeType == nadena.dev.modular_avatar.core.ShapeChangeType.Delete ? "delete" : y.x.Value.ToString()));
                if (had.All(y => y.x.ChangeType == type && (type == nadena.dev.modular_avatar.core.ShapeChangeType.Delete || y.x.Value == value))) log.Add($"保留 {on.name}: {pair.Name} 已经是 {text}");
                else if (f["replace"] == null || !(bool)f["replace"]) log.Add($"保留 {on.name}: {pair.Name} 已有的值是 {text}，和 spec 不同");
                else { foreach (var (c, x) in had) { x.ChangeType = type; x.Value = value; EditorUtility.SetDirty(c); PrefabUtility.RecordPrefabInstancePropertyModifications(c); } log.Add($"修改 {on.name}: {pair.Name} 从 {text} 改为 {pair.Value}"); }
                continue;
            }
            var own = comps.FirstOrDefault(PrefabUtility.IsAddedComponentOverride) ?? on.gameObject.AddComponent<nadena.dev.modular_avatar.core.ModularAvatarShapeChanger>();
            own.Shapes.Add(new nadena.dev.modular_avatar.core.ChangedShape { Object = reference(mesh), ShapeName = shape, Value = value, ChangeType = type });
            log.Add($"添加 {on.name}: {pair.Name} {pair.Value}");
        }
        foreach (var s in f["sync"] ?? new Newtonsoft.Json.Linq.JArray()) {
            // 写法 "Body_base.Breast_big" 或 "Body_base.Breast_big>服装上的形态键名"
            var text = (string)s; var arrow = text.IndexOf('>'); var from = arrow < 0 ? text : text.Substring(0, arrow); var local = arrow < 0 ? "" : text.Substring(arrow + 1);
            var dot = from.IndexOf('.'); var mesh = from.Substring(0, dot); var shape = from.Substring(dot + 1);
            var a = find(mesh)?.GetComponent<SkinnedMeshRenderer>(); var b = on.GetComponent<SkinnedMeshRenderer>();
            if (!a || a.sharedMesh.GetBlendShapeIndex(shape) < 0) { errors.Add($"{on.name}: 找不到形态键 {from}"); continue; }
            if (!b || b.sharedMesh.GetBlendShapeIndex(local == "" ? shape : local) < 0) { errors.Add($"{on.name}: 服装上没有形态键 {(local == "" ? shape : local)}"); continue; }
            var sync = on.GetComponent<nadena.dev.modular_avatar.core.ModularAvatarBlendshapeSync>() ?? on.gameObject.AddComponent<nadena.dev.modular_avatar.core.ModularAvatarBlendshapeSync>();
            if (sync.Bindings.Any(x => x.ReferenceMesh?.referencePath == mesh && x.Blendshape == shape)) { log.Add($"保留 {on.name}: 已同步 {from}"); continue; }
            sync.Bindings.Add(new nadena.dev.modular_avatar.core.BlendshapeBinding { ReferenceMesh = reference(mesh), Blendshape = shape, LocalBlendshape = local });
            log.Add($"添加 {on.name}: 同步 {text}");
        }
    }
    // 第一人称能看到的头发和头饰：在骨骼上挂 Visible Head Accessory
    // 骨骼在 PhysBone 链条的中间时，Visible Head Accessory 不会生效。返回这条链的根骨骼，不在中间时返回 null
    var bones = root.GetComponentsInChildren<VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBone>(true).Select(b => (b, r: b.rootTransform ? b.rootTransform : b.transform)).ToArray();
    Func<Transform, Transform> chain = t => bones.Where(x => t != x.r && t.IsChildOf(x.r) && !x.b.ignoreTransforms.Any(i => i && t.IsChildOf(i))).Select(x => x.r).FirstOrDefault();
    foreach (var v in spec["visible"] ?? new Newtonsoft.Json.Linq.JArray()) {
        var t = root.transform.Find((string)v);
        if ((string)v == "" || !t) { errors.Add("找不到骨骼 " + v); continue; }
        var had = t.GetComponentInParent<nadena.dev.modular_avatar.core.ModularAvatarVisibleHeadAccessory>(true); var at = had ? had.transform : t; var start = chain(at);
        if (start) { errors.Add($"{at.name} 在 PhysBone 链条的中间，第一人称可见不会生效，改写链条的根骨骼 {AnimationUtility.CalculateTransformPath(start, root.transform)}，或者手动使用 VRC Head Chop" + (had ? "。先移除已有的 Visible Head Accessory" : "")); continue; }
        if (had) { log.Add("保留 " + t.name + ": 已经在第一人称可见"); continue; }
        t.gameObject.AddComponent<nadena.dev.modular_avatar.core.ModularAvatarVisibleHeadAccessory>(); log.Add("添加 " + t.name + ": 第一人称可见");
    }
    // 没有骨骼绑定的配件：保持现在的位置，跟随人形骨骼
    foreach (var pair in (spec["attach"] as Newtonsoft.Json.Linq.JObject)?.Properties() ?? Enumerable.Empty<Newtonsoft.Json.Linq.JProperty>()) {
        var t = root.transform.Find(pair.Name);
        if (pair.Name == "" || !t) { errors.Add("找不到部件 " + pair.Name); continue; }
        if (!Enum.TryParse<HumanBodyBones>((string)pair.Value, out var b)) { errors.Add($"{pair.Name}: 没有名为 {pair.Value} 的人形骨骼"); continue; }
        if (t.GetComponent<nadena.dev.modular_avatar.core.ModularAvatarBoneProxy>()) { log.Add("保留 " + pair.Name + ": 已有 Bone Proxy"); continue; }
        var proxy = t.gameObject.AddComponent<nadena.dev.modular_avatar.core.ModularAvatarBoneProxy>();
        proxy.boneReference = b; proxy.subPath = ""; proxy.attachmentMode = nadena.dev.modular_avatar.core.BoneProxyAttachmentMode.AsChildKeepWorldPose; log.Add($"添加 {pair.Name}: 跟随 {b}");
    }
    foreach (var o in spec["off"] ?? new Newtonsoft.Json.Linq.JArray()) {
        var part = root.transform.Find((string)o);
        if ((string)o == "" || !part) { errors.Add("找不到部件 " + o); continue; }
        if (!part.gameObject.activeSelf) { log.Add("保留 " + o + ": 已经关闭"); continue; }
        part.gameObject.SetActive(false); log.Add("添加 " + o + ": 设为关闭");
    }
    var menu = spec["menu"];
    if (menu != null) {
        Func<Transform, string, bool, GameObject> item = (parent, name, sub) => {
            var old = parent.Find(name);
            if (old && old.GetComponent<nadena.dev.modular_avatar.core.ModularAvatarMenuItem>()) { log.Add("保留菜单 " + name); return old.gameObject; }
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            var mi = go.AddComponent<nadena.dev.modular_avatar.core.ModularAvatarMenuItem>();
            mi.Control = new VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu.Control();
            mi.PortableControl.Type = sub ? nadena.dev.modular_avatar.core.PortableControlType.SubMenu : nadena.dev.modular_avatar.core.PortableControlType.Toggle;
            mi.PortableControl.Value = 1; mi.PortableControl.Parameter = ""; mi.label = "";
            mi.isSynced = true; mi.isSaved = true; mi.isDefault = false; mi.automaticValue = true;
            mi.MenuSource = nadena.dev.modular_avatar.core.SubmenuSource.Children;
            log.Add((sub ? "添加子菜单 " : "添加开关 ") + name);
            return go;
        };
        Transform holder;
        if (menu["into"] != null) {
            // 目标必须是「子项来自子物体」的子菜单，否则开关不会出现在游戏里
            holder = root.transform.Find((string)menu["into"]);
            var hm = holder ? holder.GetComponent<nadena.dev.modular_avatar.core.ModularAvatarMenuItem>() : null;
            if (!hm || hm.PortableControl.Type != nadena.dev.modular_avatar.core.PortableControlType.SubMenu || hm.MenuSource != nadena.dev.modular_avatar.core.SubmenuSource.Children) {
                errors.Add($"「{menu["into"]}」不是可以插入的子菜单"); holder = null;
            }
        } else {
            var top = item(root.transform, (string)menu["name"], true);
            if (!top.GetComponent<nadena.dev.modular_avatar.core.ModularAvatarMenuInstaller>()) top.AddComponent<nadena.dev.modular_avatar.core.ModularAvatarMenuInstaller>();
            holder = top.transform;
        }
        if (holder) foreach (var t in menu["toggles"]) hide(item(holder, (string)t["name"], false), t["hide"].Select(x => (string)x));
    }
    if (errors.Count > 0) throw new Exception("没有写入任何内容:\n" + string.Join("\n", errors));
    var changed = log.Any(x => x.StartsWith("添加") || x.StartsWith("修改"));
    if (!dry && changed) PrefabUtility.SaveAsPrefabAsset(root, path);
    return new { written = !dry && changed, log };
} finally { PrefabUtility.UnloadPrefabContents(root); }
