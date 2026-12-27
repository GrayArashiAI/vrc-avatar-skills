// 用 SDK 面板上传一个形象，并管理蓝图 ID（blueprintId）。
// 参数: step = open | start | state | close | ids
//   open   avatar = 形象 prefab 的路径。放进临时场景，打开 SDK 面板并选中，不会上传
//   start  avatar 同上。点击「Build & Publish」开始上传
//   state  查看进度、缺少的信息和 VRChat 上的版本
//   close  确认蓝图 ID 已经写回 prefab，然后关闭并删除临时场景
//   ids    folder = Avatars 文件夹。列出全部蓝图 ID，把只存在于场景里的 ID 写回 prefab
//          加上 online = true 时显示 VRChat 上的名字、版本和更新时间
//          加上 avatar 和 id = avtr_… 时写入指定的 ID，id = clear 时清空，原来的 ID 会显示在结果里
// SDK 构建前会保存形象所在的场景，没有保存过的场景会弹出保存窗口，所以临时场景也要有文件
const string TempScene = "Assets/vrc-publish-temp.unity";
const System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
string Arg(string k) => args.ContainsKey(k) ? (string)args[k] : "";
var step = Arg("step"); var avatar = Arg("avatar");
if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) throw new Exception("Unity 正在 play 或编译，请稍后再运行");

IEnumerable<UnityEngine.SceneManagement.Scene> Scenes() { for (var i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++) { var s = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i); if (s.isLoaded && !s.path.StartsWith("Packages/")) yield return s; } }
UnityEngine.SceneManagement.Scene Temp() => Scenes().FirstOrDefault(s => s.path == TempScene);
GameObject Placed() { var s = Temp(); return s.IsValid() ? s.GetRootGameObjects().FirstOrDefault(g => g.GetComponent<VRC.SDKBase.VRC_AvatarDescriptor>()) : null; }
VRC.Core.PipelineManager Load(string p) { var g = AssetDatabase.LoadAssetAtPath<GameObject>(p); var pm = g ? g.GetComponent<VRC.Core.PipelineManager>() : null; if (!pm) throw new Exception("找不到，或者不是形象: " + p); return pm; }
void Write(string p, string id) {
    var pm = Load(p); var so = new SerializedObject(pm); so.FindProperty("blueprintId").stringValue = id; so.ApplyModifiedPropertiesWithoutUndo();
    PrefabUtility.SavePrefabAsset(pm.gameObject); if (Load(p).blueprintId != id) throw new Exception("蓝图 ID 没有写入: " + p);
}
string[] Users(string id, string except) => AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).Where(p => p != except && System.IO.File.ReadAllText(p).Contains(id)).ToArray();
// 把实例上的 ID 写回 prefab。两边都有并且不同时不覆盖，由用户决定
string WriteBack(VRC.Core.PipelineManager pm) {
    var src = PrefabUtility.GetCorrespondingObjectFromSource(pm); var live = pm.blueprintId ?? "";
    if (!src) return live == "" ? "" : $"需要处理：场景里的 {pm.name} 不是 prefab，ID 只保存在场景里（{live}）";
    var p = AssetDatabase.GetAssetPath(src); var saved = src.blueprintId ?? "";
    if (live == saved) return live == "" ? "" : $"一致：{pm.name}";
    if (live == "") return $"需要处理：场景里的 {pm.name} 去掉了 ID，prefab 里是 {saved}";
    if (saved != "") return $"需要处理：{pm.name} 有两个 ID，场景里是 {live}，prefab 里是 {saved}";
    if (p.Contains("/Base/") || src.name.EndsWith("_Base")) return $"需要处理：{pm.name} 直接使用了 Base，ID 不能写进 Base（{live}）";
    var others = Users(live, p); if (others.Length > 0) return $"需要处理：{pm.name} 的 ID 已经用于 {string.Join(", ", others)}";
    Write(p, live); return $"已写回：{p}（{live}）";
}
VRC.SDK3A.Editor.IVRCSdkAvatarBuilderApi Builder() { VRC.SDK3A.Editor.IVRCSdkAvatarBuilderApi b; return VRCSdkControlPanel.window && VRCSdkControlPanel.TryGetBuilder(out b) ? b : null; }
void OnUpdate(Action fn) { EditorApplication.CallbackFunction cb = null; cb = () => { EditorApplication.update -= cb; fn(); }; EditorApplication.update += cb; }
UnityEngine.UIElements.Button ConfirmButton() {
    var root = VRCSdkControlPanel.window ? VRCSdkControlPanel.window.rootVisualElement : null; if (root == null) return null;
    foreach (var l in UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Label>(root).ToList()) {
        if (l.text != "Copyright ownership agreement") continue;
        UnityEngine.UIElements.Button btn = null;
        for (var p = l.parent; p != null && p != root; p = p.parent) {
            if (p.ClassListContains("d-none")) { btn = null; break; }
            if (btn == null) btn = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(p, "modal-action-button") ?? UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Button>(p).ToList().FirstOrDefault(x => x.text == "OK");
        }
        if (btn != null) return btn;
    }
    return null;
}
void Press(UnityEngine.UIElements.Button btn) {
    if (btn == null || btn.panel == null) return;
    var m = btn.clickable?.GetType().GetMethod("Invoke", bf, null, new[] { typeof(UnityEngine.UIElements.EventBase) }, null);
    if (m != null) { m.Invoke(btn.clickable, new object[] { null }); return; }
    using (var e = UnityEngine.UIElements.NavigationSubmitEvent.GetPooled(UnityEngine.EventModifiers.None)) { e.target = btn; btn.SendEvent(e); }
}
async System.Threading.Tasks.Task<bool> Confirm() {
    var btn = ConfirmButton(); if (btn == null) return false;
    var done = false; OnUpdate(() => { try { Press(btn); } finally { done = true; } });
    for (var i = 0; i < 40 && !done; i++) await System.Threading.Tasks.Task.Delay(50);
    return true;
}
T Find<T>(string name) where T : UnityEngine.UIElements.VisualElement => UnityEngine.UIElements.UQueryExtensions.Q<T>(VRCSdkControlPanel.window.rootVisualElement, name);
object Field(object b, string name) { var f = b.GetType().GetField(name, bf); return f == null ? null : f.GetValue(f.IsStatic ? null : b); }
bool Busy(VRC.SDK3A.Editor.IVRCSdkAvatarBuilderApi b) => b != null && (b.BuildState.ToString() == "Building" || b.UploadState.ToString() == "Uploading" || Pending(b));
// 等待中的上传（开始后尚未进入构建阶段）。面板读取信息时也会暂时不可用，所以 UiEnabled 不能用来判断
bool Pending(object b) => (Field(b, "OnSdkUploadSuccess") as Delegate)?.GetInvocationList().Any(d => d.Method.DeclaringType == b.GetType()) ?? false;
async System.Threading.Tasks.Task<object> State() {
    var b = Builder(); var go = Placed(); if (b == null) return new { panel = "SDK 面板没有打开，或者尚未就绪" };
    await Confirm();
    var id = go ? go.GetComponent<VRC.Core.PipelineManager>()?.blueprintId ?? "" : ""; var button = Find<UnityEngine.UIElements.Button>("main-action-button"); var wait = new List<string>();
    var texts = UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.TextElement>(VRCSdkControlPanel.window.rootVisualElement).ToList().Where(t => t.worldBound.height > 0).ToList();
    if (!VRC.Core.APIUser.IsLoggedIn) wait.Add("用户登录 SDK 面板");
    if (go && id == "" && string.IsNullOrWhiteSpace(Find<UnityEngine.UIElements.TextField>("content-name")?.value)) wait.Add("用户填写名字（首次上传）");
    if (go && id == "" && string.IsNullOrEmpty(Field(b, "_newThumbnailImagePath") as string)) wait.Add("用户选择缩略图（首次上传）");
    object online = null; if (id != "" && !Busy(b)) try { var a = await VRC.SDKBase.Editor.Api.VRCApi.GetAvatar(id, true); online = new { a.Name, a.Version, updated = a.UpdatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"), a.ReleaseStatus }; } catch (Exception e) { online = "读取失败：" + e.Message; }
    return new { selected = Field(b, "_selectedAvatar") is UnityEngine.Object sel && sel ? sel.name : null, blueprintId = !go ? "没有打开要上传的形象" : id == "" ? "空（首次上传）" : id, busy = Busy(b), result = SessionState.GetString("vrc-publish", "还没有结果"), build = b.BuildState.ToString(), upload = b.UploadState.ToString(), progress = texts.Where(t => t.name == "progress-text").Select(t => t.text).FirstOrDefault(), button = button == null ? null : button.text + (button.enabledInHierarchy ? "" : "（不可用）"), wait, online };
}

if (step == "open") {
    SessionState.EraseString("vrc-publish"); var asset = Load(avatar); if (Busy(Builder())) throw new Exception("SDK 正在构建或上传");
    var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene(); var temp = Temp();
    if (temp.IsValid()) { var old = Placed(); if (old) { var r = WriteBack(old.GetComponent<VRC.Core.PipelineManager>()); if (r.StartsWith("需要处理")) throw new Exception(r); UnityEngine.Object.DestroyImmediate(old); } }
    else {
        if (Scenes().Any(s => s.path == "")) throw new Exception("有一个没有保存过的场景，请用户先保存或关闭");
        temp = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Additive);
        UnityEngine.SceneManagement.SceneManager.SetActiveScene(active);
    }
    var go = (GameObject)PrefabUtility.InstantiatePrefab(asset.gameObject, temp); go.transform.position = new Vector3(3, 0, 0);
    if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(temp, TempScene)) throw new Exception("临时场景没有保存成功: " + TempScene);
    VRC.SDKBase.Editor.VRCSettings.ActiveWindowPanel = 1; EditorApplication.ExecuteMenuItem("VRChat SDK/Show Control Panel");
    // 面板已经打开并停在其他页签时，只改设置不会切换页签。进入 play 时 SDK 也会切到账号页
    if (VRCSdkControlPanel.window && Field(VRCSdkControlPanel.window, "_builderPanel") is UnityEngine.UIElements.VisualElement panel && panel.childCount == 0) typeof(VRCSdkControlPanel).GetMethod("RenderTabs", bf).Invoke(VRCSdkControlPanel.window, null);
    for (var i = 0; i < 300 && Builder() == null; i++) await McpSnippet.Frames(1);
    var b = Builder(); if (b == null) return new { panel = "SDK 面板没有准备好，请检查面板状态后重新运行 open" };
    // Unity 刚启动时，面板会自动登录，需要等几秒
    for (var i = 0; i < 100 && !VRC.Core.APIUser.IsLoggedIn; i++) await System.Threading.Tasks.Task.Delay(100);
    if (!VRC.Core.APIUser.IsLoggedIn) return new { panel = "还没有登录，请用户在 SDK 面板登录，然后重新运行 open" };
    // 等面板的列表里出现这个形象再选中。列表里还有已经销毁的形象时，选中会出错
    var want = go.GetComponent<VRC.SDKBase.VRC_AvatarDescriptor>();
    bool Listed() => Field(b, "_avatarSelector") is object x && Field(x, "_popupField") is UnityEngine.UIElements.PopupField<VRC.SDKBase.VRC_AvatarDescriptor> p && p.choices.Contains(want);
    for (var i = 0; i < 300 && !Listed(); i++) await McpSnippet.Frames(1);
    VRC.SDK3A.Editor.VRCSdkControlPanelAvatarBuilder.SelectAvatar(want); Selection.activeGameObject = go;
    // 上传成功后立即写回 ID，不依赖之后有没有运行 close。日志里的这一行供 upload.py 识别
    var root = System.IO.Path.GetDirectoryName(Application.dataPath);
    void Note(string text) => SessionState.SetString("vrc-publish", $"{DateTime.Now:HH:mm:ss} {text}");
    b.OnSdkUploadSuccess += (_, id) => { if (!go) return; var r = WriteBack(go.GetComponent<VRC.Core.PipelineManager>()); Note("上传成功。蓝图 ID " + r); Debug.Log($"[vrc-upload] 上传成功 {id} {root}\n{r}"); };
    b.OnSdkUploadError += (_, e) => { if (go) Note("上传失败：" + e); }; b.OnSdkBuildError += (_, e) => { if (go) Note("构建失败：" + e); };
    for (var i = 0; i < 300 && !(Find<UnityEngine.UIElements.TextField>("content-name")?.enabledInHierarchy ?? false); i++) await McpSnippet.Frames(1);
    return await State();
}
if (step == "start") {
    var b = Builder(); var go = Placed(); var button = b == null ? null : Find<UnityEngine.UIElements.Button>("main-action-button");
    if (!go || AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(go)) != avatar || Field(b, "_selectedAvatar") as UnityEngine.Component is var sel && (!sel || sel.gameObject != go)) throw new Exception("SDK 面板选中的不是 " + avatar + "，请先运行 open");
    if (Busy(b) || !button.enabledInHierarchy || !button.text.EndsWith("Build & Publish")) throw new Exception("现在不能上传：" + button.text);
    SessionState.EraseString("vrc-publish");
    // 在 update 回调里执行，使用 Unity 自己的异步环境，本脚本结束后上传仍会继续。delayCall 在 Unity 处于后台时不执行
    OnUpdate(() => b.GetType().GetMethod("OnMainActionClicked", bf).Invoke(b, null));
    var seen = false; var confirmed = false;
    for (var i = 0; i < 1200 && b.BuildState.ToString() != "Building" && b.UploadState.ToString() != "Uploading"; i++) {
        if (await Confirm()) { seen = true; confirmed = true; }
        if (Busy(b)) seen = true; else if (seen) break;
        await System.Threading.Tasks.Task.Delay(50);
    }
    if (!confirmed && b.BuildState.ToString() != "Building" && b.UploadState.ToString() != "Uploading" && Busy(b)) throw new Exception("等待确认按钮超时");
    return await State();
}
if (step == "state") return await State();
if (step == "close") {
    if (Busy(Builder())) throw new Exception("SDK 正在构建或上传"); var temp = Temp(); if (!temp.IsValid()) return "没有临时场景";
    var go = Placed(); var r = go ? WriteBack(go.GetComponent<VRC.Core.PipelineManager>()) : ""; if (r.StartsWith("需要处理")) throw new Exception(r);
    UnityEditor.SceneManagement.EditorSceneManager.CloseScene(temp, true); AssetDatabase.DeleteAsset(TempScene); return new { closed = true, blueprint = r, scenes = Scenes().Select(s => s.path + (s.isDirty ? "（有没保存的改动）" : "")).ToArray() };
}
if (step == "ids") {
    var log = new List<string>(); var set = Arg("id");
    if (set != "") {
        if (set != "clear" && !System.Text.RegularExpressions.Regex.IsMatch(set, "^avtr_[0-9a-f-]{36}$")) throw new Exception("ID 的格式不对: " + set);
        if (set != "clear" && (avatar.Contains("/Base/") || avatar.EndsWith("_Base.prefab"))) throw new Exception("不能把 ID 写进 Base: " + avatar);
        var old = Load(avatar).blueprintId; if (set != "clear") {
            var used = Users(set, avatar); if (used.Length > 0) throw new Exception("这个 ID 已经用于 " + string.Join(", ", used));
            VRC.SDKBase.Editor.Api.VRCAvatar a; try { a = await VRC.SDKBase.Editor.Api.VRCApi.GetAvatar(set, true); } catch (Exception) { throw new Exception("VRChat 上找不到这个 ID: " + set); } if (a.AuthorId != VRC.Core.APIUser.CurrentUser?.id) throw new Exception("这个 ID 无法写入当前形象"); log.Add("VRChat 上的名字：" + a.Name);
        }
        Write(avatar, set == "clear" ? "" : set); log.Add($"{avatar}：{(old == "" ? "空" : old)} → {(set == "clear" ? "空" : set)}");
    }
    foreach (var s in Scenes()) foreach (var pm in s.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<VRC.Core.PipelineManager>(true))) { var r = WriteBack(pm); if (r != "" && !r.StartsWith("一致")) log.Add(r); }
    var folder = Arg("folder"); if (folder == "") folder = System.IO.Path.GetDirectoryName(avatar)?.Replace('\\', '/'); if (string.IsNullOrEmpty(folder)) throw new Exception("请传入 folder");
    var all = AssetDatabase.FindAssets("t:Prefab", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath).Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p).GetComponent<VRC.Core.PipelineManager>()).Where(x => x).ToArray();
    foreach (var g in all.Where(x => !string.IsNullOrEmpty(x.blueprintId)).GroupBy(x => x.blueprintId).Where(g => g.Count() > 1)) log.Add($"需要处理：{string.Join("、", g.Select(x => x.name))} 使用同一个 ID，会互相覆盖（{g.Key}）");
    var lines = all.Select(x => x.name + "：" + (string.IsNullOrEmpty(x.blueprintId) ? "空（还没有上传过）" : x.blueprintId)).ToArray();
    if (Arg("online").ToLower() == "true") for (var i = 0; i < all.Length; i++) if (!string.IsNullOrEmpty(all[i].blueprintId)) try { var a = await VRC.SDKBase.Editor.Api.VRCApi.GetAvatar(all[i].blueprintId, true); lines[i] += $"，「{a.Name}」第 {a.Version} 版，更新于 {a.UpdatedAt.ToLocalTime():yyyy-MM-dd HH:mm}"; } catch (Exception e) { lines[i] += "，读取失败：" + e.Message; }
    return new { avatars = lines, log };
}
throw new Exception("step 要写 open、start、state、close 或 ids");
