// 截图：正面、背面、上半身、脚部斜前方、脚部侧面。不向工程写入文件。
// 参数: path = 形象或 Base 的路径, out = PNG 的绝对路径
//       add = 可选，临时加上的 prefab，用 | 分隔; press = 可选，视为已按下的开关名，用 | 分隔
//       raw = true 时在第二排加上编辑时的衣服，用来比较颜色。编辑时衣服还没有和身体对齐，所以这一排不显示素体
//       each = 可选，用 | 分隔的 prefab，每一列分别加上其中一个，用来比较发型等候选。这时只拍正面、头部和背面
object result = null;
stage(() => {
    var raw = flag("raw"); var each = list("each"); if (raw && each.Length > 0) throw new Exception("raw 和 each 不能同时使用");
    int w = each.Length > 0 ? 360 : 480, h = each.Length > 0 ? 600 : 800; rt = new RenderTexture(w, h, 24) { antiAliasing = 4 }; Texture2D sheet = null;
    Func<float, (float y, float size, float yaw, float z)[]> shots = eye => new[] { (eye * .56f, eye * 1.35f, 0f, 0f), (eye * .56f, eye * 1.35f, 180f, 0f), (eye * .82f, eye * .62f, 25f, 0f), (eye * .16f, eye * .42f, 35f, 0f), (eye * .1f, eye * .44f, 90f, eye * .04f) };
    Action<(float y, float size, float yaw, float z), int, int> shoot = (s, x, y) => { aim(new Vector3(0, s.y, s.z), s.size, s.yaw); snap(sheet, x, y); };
    if (each.Length > 0) {
        sheet = new Texture2D(w * each.Length, h * 3, TextureFormat.RGB24, false); trash.Add(sheet);
        for (var i = 0; i < each.Length; i++) {
            extra.Clear(); extra.Add(each[i]); var one = place(); var eye = eyeHeight(one); var s = shots(eye); bake(one);
            shoot(s[0], i * w, h * 2); var head = bone(one, HumanBodyBones.Head); shoot(((head ? head.position.y : eye * .92f) + eye * .08f, eye * .5f, 25f, 0f), i * w, h); shoot(s[1], i * w, 0); UnityEngine.Object.DestroyImmediate(one);
        }
        sheet.Apply(); System.IO.File.WriteAllBytes((string)args["out"], sheet.EncodeToPNG());
        result = new { image = (string)args["out"], columns = each.Select(System.IO.Path.GetFileNameWithoutExtension).ToArray() }; return;
    }
    var go = place(); var all = shots(eyeHeight(go)); sheet = new Texture2D(w * 5, raw ? h * 2 : h, TextureFormat.RGB24, false); trash.Add(sheet);
    Action<int> row = y => { for (var i = 0; i < all.Length; i++) shoot(all[i], i * w, y); };
    if (raw) {
        // 用单独的实例：同一帧里渲染过的网格，构建之后不会刷新形态键。素体的网格是根物体的直接子物体
        var edit = UnityEngine.Object.Instantiate(go); SceneManager.MoveGameObjectToScene(edit, scene); go.SetActive(false);
        foreach (Transform t in edit.transform) { var r = t.GetComponent<Renderer>(); if (r) r.enabled = false; }
        row(0); UnityEngine.Object.DestroyImmediate(edit); go.SetActive(true);
    }
    bake(go); row(raw ? h : 0);
    sheet.Apply(); System.IO.File.WriteAllBytes((string)args["out"], sheet.EncodeToPNG());
    // 素体自己的部件里被隐藏的，例如内衣、头发和头饰
    result = new { image = (string)args["out"], pressed, hidden = go.transform.Cast<Transform>().Select(t => t.GetComponent<Renderer>()).Where(r => r && (!r.gameObject.activeInHierarchy || !r.enabled)).Select(r => r.name).ToArray() };
});
return result;
