// 把形象加入 Continuous Avatar Uploader 的清单，打开上传窗口并检查状态，传入 start=true 时开始上传。
// 参数: list = 清单的路径（不存在时新建）, add = 用 | 分隔的形象 prefab 路径，窗口里只列出它们，省略时列出整个清单, open = false 时不打开窗口, start = true 时开始上传
var list = (string)args["list"]; var add = args.ContainsKey("add") ? ((string)args["add"]).Split('|').Select(x => x.Trim()).Where(x => x != "").ToArray() : new string[0];
var picked = add.Select(p => (path: p, desc: AssetDatabase.LoadAssetAtPath<GameObject>(p)?.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>())).ToArray();
var lost = picked.Where(x => !x.desc).Select(x => x.path).ToArray();
if (lost.Length > 0) throw new Exception("找不到，或者不是形象: " + string.Join(", ", lost));
var group = AssetDatabase.LoadAssetAtPath<Anatawa12.ContinuousAvatarUploader.Editor.AvatarUploadSettingGroup>(list);
if (!group) {
    if (System.IO.File.Exists(list)) throw new Exception("这个文件不是上传清单: " + list);
    if (add.Length == 0) throw new Exception("找不到清单: " + list);
    group = ScriptableObject.CreateInstance<Anatawa12.ContinuousAvatarUploader.Editor.AvatarUploadSettingGroup>();
    AssetDatabase.CreateAsset(group, list);
}
var log = new List<string>();
foreach (var x in picked) {
    if (group.avatars.Any(a => a && a.avatarDescriptor.TryResolve() == x.desc)) { log.Add("已经在清单里: " + x.desc.name); continue; }
    var s = ScriptableObject.CreateInstance<Anatawa12.ContinuousAvatarUploader.Editor.AvatarUploadSetting>();
    s.avatarDescriptor = new Anatawa12.ContinuousAvatarUploader.Editor.MaySceneReference(x.desc); s.name = s.avatarName = x.desc.name; s.windows.enabled = true;
    AssetDatabase.AddObjectToAsset(s, group); group.avatars = group.avatars.Append(s).ToArray(); log.Add("已加入: " + s.name);
}
EditorUtility.SetDirty(group); AssetDatabase.SaveAssetIfDirty(group);
var show = picked.Length == 0 ? new UnityEngine.Object[] { group } : group.avatars.Where(a => a && picked.Any(x => x.desc == a.avatarDescriptor.TryResolve())).Cast<UnityEngine.Object>().ToArray();
var ready = new List<string>();
var start = args.ContainsKey("start") && ((string)args["start"]).ToLower() == "true";
if (start || !args.ContainsKey("open") || ((string)args["open"]).ToLower() != "false") {
    const System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
    VRC.SDK3A.Editor.IVRCSdkAvatarBuilderApi b = null;
    if (!VRCSdkControlPanel.window) { VRC.SDKBase.Editor.VRCSettings.ActiveWindowPanel = 1; EditorApplication.ExecuteMenuItem("VRChat SDK/Show Control Panel"); }
    for (var i = 0; i < 300 && !VRCSdkControlPanel.TryGetBuilder(out b); i++) await McpSnippet.Frames(1);
    var w = Anatawa12.ContinuousAvatarUploader.Editor.ContinuousAvatarUploader.OpenWindow();
    var so = new SerializedObject(w); var p = so.FindProperty("settingsOrGroups"); p.arraySize = show.Length; for (var i = 0; i < show.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = show[i]; so.ApplyModifiedProperties(); w.Repaint();
    var words = new Dictionary<string, string> { ["Uploading"] = "正在上传，请等待结束", ["NoDescriptors"] = "列表是空的", ["AnyNull"] = "列表里有空的条目", ["PlayMode"] = "Unity 正在 play，请先停止", ["NoCredentials"] = "SDK 面板尚未就绪", ["ControlPanelClosed"] = "SDK 面板没有打开", ["NoAvatarBuilder"] = "SDK 面板没有准备好", ["PlayModeSettingsNotGood"] = "拍摄缩略图的设置和 Enter Play Mode 设置冲突", ["UnsupportedPlatformSelected"] = "选择了没有安装的平台", ["NoPlatformsSelected"] = "没有选择平台" };
    var check = w.GetType().GetMethod("CheckUpload", bf);
    var state = check?.Invoke(w, null)?.ToString() ?? "无法检查，请查看窗口里的提示";
    for (var i = 0; i < 60 && state == "NoCredentials"; i++) { await System.Threading.Tasks.Task.Delay(50); state = check?.Invoke(w, null)?.ToString() ?? state; }
    ready.AddRange(state == "Ok" ? new[] { "可以上传" } : state.Split(',').Select(x => x.Trim()).Select(x => "不能上传：" + (words.ContainsKey(x) ? words[x] : x)));
    if (w.GetType().GetField("temporarySettings", bf)?.GetValue(w) is System.Collections.ICollection t && t.Count > 0) ready.Add($"注意：窗口的「Drag & Drop Upload」里还有 {t.Count} 个形象，也会一起上传");
    for (var i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++) { var s = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i); if (s.isDirty) ready.Add($"注意：场景「{(s.path == "" ? "没有保存过的场景" : s.path)}」有未保存的改动，开始上传时会直接保存"); }
    Debug.Log("[vrc-upload] 等待上传 " + System.IO.Path.GetDirectoryName(Application.dataPath)); // upload.py wait 从这一行开始读取
    if (start) {
        if (state != "Ok") throw new Exception("现在不能上传：" + string.Join("；", ready));
        var m = w.GetType().GetMethod("StartUpload", bf, null, System.Type.EmptyTypes, null);
        if (m == null) throw new Exception("找不到 StartUpload 方法");
        var done = false; object ok = null; Exception err = null;
        EditorApplication.CallbackFunction run = null; run = () => { EditorApplication.update -= run; try { ok = m.Invoke(w, null); } catch (Exception e) { err = e.InnerException ?? e; } finally { done = true; } }; EditorApplication.update += run;
        for (var i = 0; i < 60 && !done; i++) await System.Threading.Tasks.Task.Delay(50);
        if (err != null) throw err;
        if (!done || !true.Equals(ok)) throw new Exception("没有开始上传，请查看上传窗口里的提示");
    }
}
return new { list, started = start, ready, window = show.Select(o => o.name).ToArray(), avatars = group.avatars.Where(a => a).Select(a => a.avatarName + (a.windows.enabled ? "" : "（PC 版没有启用）")).ToArray(), log };
