// 把 fileID 换成物体名、组件名和形态键名，供 upload.py 显示变化。只读。
// 参数: file = JSON 文件路径，内容为 ["guid|fileID|属性路径", ...]
var keys = Newtonsoft.Json.JsonConvert.DeserializeObject<string[]>(System.IO.File.ReadAllText((string)args["file"]));
var res = new Dictionary<string, object>();
foreach (var g in keys.Select(k => k.Split(new[] { '|' }, 3)).GroupBy(k => k[0])) {
    var want = g.ToLookup(k => k[1]); var path = AssetDatabase.GUIDToAssetPath(g.Key);
    if (string.IsNullOrEmpty(path)) continue;
    foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path)) {
        if (!o || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out _, out long id)) continue;
        foreach (var k in want[id.ToString()]) {
            string shape = null; var m = System.Text.RegularExpressions.Regex.Match(k[2], @"^m_BlendShapeWeights\.Array\.data\[(\d+)\]$");
            if (m.Success && o is SkinnedMeshRenderer s && s.sharedMesh) { var i = int.Parse(m.Groups[1].Value); if (i < s.sharedMesh.blendShapeCount) shape = s.sharedMesh.GetBlendShapeName(i); }
            res[string.Join("|", k)] = new { obj = o.name, type = o.GetType().Name.Replace("ModularAvatar", "MA "), shape };
        }
    }
}
return res;
