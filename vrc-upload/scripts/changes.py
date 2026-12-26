"""比较同一个 Unity 资产的两个版本，输出用户能看懂的变化。由 upload.py 调用。

忽略插件版本号、包围盒等 Unity 或插件自动写入的内容。
"""
import collections, hashlib, os, re, sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "vrc-avatar", "scripts"))
from audit import read, unquote  # noqa: E402

TEXT = (".prefab", ".mat", ".asset", ".controller", ".overrideController", ".anim", ".mask", ".playable", ".json", ".meta")
AUTO = r"_modularAvatarVersionTag\.|m_AABB\.|_lilToonVersion|(?:^|\.)Version\.(?:Major|Minor|Patch)$|m_LocalEulerAnglesHint|m_RootOrder|m_DirtyAABB|(?:cached|latestValid)ExecutionGroupIndex"
MOD = re.compile(
    r"    - target: (\{[^}]*\})\r?\n      propertyPath: (.*)\r?\n      value:((?:.|\n)*?)\n      objectReference: (\{[^}]*\})\r?\n?")
REF = re.compile(r"\{fileID: (-?\d+)(?:,\s*guid: (\w+))?")
DOC = re.compile(r"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n(.*?)(?=^--- !u!|\Z)", re.M | re.S)


def normalize(text):
    """去掉自动写入的内容，用来判断文件是否真的改过。"""
    text = MOD.sub(lambda m: "" if re.search(AUTO, unquote(m[2])) else m[0], text)
    text = re.sub(r"^\s*_modularAvatarVersionTag:.*\n(?:\s+(?:MinimumVersion|UpdatedAtVersion):.*\n)*", "", text, flags=re.M)
    return re.sub(r"^\s*(?:- _lilToonVersion|m_LocalEulerAnglesHint|serializedVersion|timeCreated|m_BuildTextureStacks):.*\n", "", text, flags=re.M)


def digest(path):
    if path.endswith(TEXT):
        return hashlib.sha1(normalize(read(path)).encode("utf-8")).hexdigest()
    h = hashlib.sha1()
    with open(path, "rb") as f:
        while b := f.read(1 << 20):
            h.update(b)
    return h.hexdigest()


def flatten(body):
    """把一个组件的 YAML 展开成 {属性路径: 值}。"""
    out, stack, count = {}, [(-1, "")], collections.Counter()
    for line in body.splitlines()[1:]:
        if not line.strip():
            continue
        ind = len(line) - len(line.lstrip())
        s = line.strip()
        item = s.startswith("- ") or s == "-"
        while len(stack) > 1 and (stack[-1][0] > ind or stack[-1][0] == ind and not (item and stack[-1][1][-1:] != "]")):
            stack.pop()
        base = stack[-1][1]
        if item:
            base = f"{base}[{count[base]}]"
            count[stack[-1][1]] += 1
            s, ind = s[2:].strip(), ind + 2
            stack.append((ind - 1, base))
        m = None if s.startswith(("{", '"', "'")) else re.match(r"([\w .<>-]+?):(?: (.*))?$", s)
        if not m:
            if item or not out:
                out[base] = s
            else:  # 折行的长文本
                out[next(reversed(out))] += " " + s
        else:
            key = f"{base}.{m[1]}" if base else m[1]
            if m[2] is None:
                stack.append((ind, key))
            out[key] = m[2] or ""
    return {k: v for k, v in out.items() if not re.search(AUTO, k)}


class Doc:
    """prefab / asset 文件拆分后的内容。"""

    def __init__(self, text, guids):
        self.mods, self.children, self.removed, self.comps, self.names, self.source = {}, {}, set(), {}, {}, {}
        docs = DOC.findall(text)
        for cls, fid, stripped, body in docs:
            if cls == "1" and not stripped and (m := re.search(r"^  m_Name: (.*)$", body, re.M)):
                self.names[fid] = unquote(m[1])
            elif cls == "1" and (m := re.search(r"m_CorrespondingSourceObject: (\{[^}]*\})", body)):
                self.source[fid] = REF.search(m[1]).groups()[::-1]
        for cls, fid, stripped, body in docs:
            if stripped:
                continue
            if cls == "1001":
                src = re.search(r"m_SourcePrefab: \{fileID: -?\d+, guid: (\w+)", body)
                self.children[fid] = (src[1] if src else "", "m_TransformParent: {fileID: 0}" in body)
                for t, prop, val, ref in MOD.findall(body):
                    t = REF.search(t)
                    if not re.search(AUTO, prop):
                        self.mods[(fid, t[2] or "", t[1], unquote(prop))] = (unquote(val), REF.search(ref).groups())
                cut = body.find("m_RemovedComponents")
                if cut >= 0:
                    end = body.find("m_AddedGameObjects", cut)
                    self.removed |= {(g or "", f) for f, g in REF.findall(body[cut:end if end > 0 else None])}
            elif cls != "1":
                go = re.search(r"m_GameObject: \{fileID: (-?\d+)", body)
                sc = re.search(r"m_Script: \{fileID: -?\d+, guid: (\w+)", body)
                kind = os.path.basename(guids.get(sc[1], "未知组件")).replace(".cs", "") if sc else body.split(":", 1)[0].strip()
                self.comps[fid] = ((self.names.get(go[1]) or self.source.get(go[1], "")) if go else "", kind.replace("ModularAvatar", "MA "), body)


LABEL = {"m_IsActive": "显示", "m_Enabled": "启用", "m_Name": "名字", "blueprintId": "上传 ID"}
MOVE = {"m_LocalPosition": "位置", "m_LocalRotation": "旋转", "m_LocalScale": "缩放", "m_ConstrainProportionsScale": ""}
IGNORE = re.compile(r"m_(?:ObjectHideFlags|CorrespondingSourceObject|PrefabInstance|PrefabAsset|EditorHideFlags|EditorClassIdentifier|GameObject|Script|Father|Children)")


def same(a, b):
    if a == b:
        return True
    try:
        return abs(float(a) - float(b)) < 1e-4
    except (TypeError, ValueError):
        return False


def compare(old, new, path, guids, need, names):
    """返回变化列表。need 收集需要 Unity 解析名字的对象，names 是解析结果。"""
    if not path.endswith(TEXT):
        return ["内容有变化"]
    if path.endswith(".mat"):
        return material(old, new, guids)
    if path.endswith(".meta"):
        a, b = flatten("x\n" + normalize(old)), flatten("x\n" + normalize(new))
        return ["导入设置: " + ", ".join(props(a, b, guids)[:6])]
    if not path.endswith((".prefab", ".asset")):
        return ["内容有变化"]

    a, b, out = Doc(old, guids), Doc(new, guids), []
    base = lambda g: os.path.splitext(os.path.basename(guids.get(g, "已不存在的文件")))[0]

    def value(v):
        text, (fid, guid) = v
        return base(guid) if guid else "本 prefab 内的对象" if fid not in ("0", None) else text or "空"

    def who(guid, fid, prop=""):
        need.add((guid, fid, prop))
        n = names.get(f"{guid}|{fid}|{prop}") or {}
        return n.get("obj") or f"{base(guid)} 里的某个对象", n.get("shape"), n.get("type", "")

    def owner(o):
        return who(*o)[0] if isinstance(o, tuple) else o or os.path.basename(path)

    for x, y, word in ((a, b, "移除"), (b, a, "加入")):
        for fid in x.children.keys() - y.children.keys():
            out.append(f"{word} prefab「{base(x.children[fid][0])}」")
    both = a.children.keys() & b.children.keys()
    for fid in both:
        if a.children[fid][0] != b.children[fid][0]:
            out.append(f"来源 prefab: {base(a.children[fid][0])} → {base(b.children[fid][0])}")
    moved, edits, icons = collections.defaultdict(set), collections.defaultdict(list), []
    for k in sorted(a.mods.keys() | b.mods.keys()):
        inst, guid, fid, prop = k
        if inst not in both:
            continue
        x, y = a.mods.get(k), b.mods.get(k)
        if x == y or x and y and x[1] == y[1] and same(x[0], y[0]):
            continue
        head = prop.split(".")[0]
        if head in MOVE:
            if MOVE[head]:
                moved[(guid, fid)].add(MOVE[head])
            continue
        obj, shape, _ = who(guid, fid, prop)
        if prop == "Control.icon":
            icons.append(obj)
            continue
        if m := re.fullmatch(r"m_Materials\.Array\.data\[(\d+)\]", prop):
            label = f"材质[{m[1]}]"
        elif m := re.fullmatch(r"m_BlendShapeWeights\.Array\.data\[(\d+)\]", prop):
            label = f"形态键 {shape or m[1]}"
        else:
            label = LABEL.get(prop, prop)
        edits[f"{label}: {value(x) if x else '原值'} → {value(y) if y else '原值'}"].append(obj)
    out += [f"{'、'.join(dict.fromkeys(o))} 的{k}" for k, o in edits.items()]
    for (guid, fid), kinds in moved.items():
        out.append(f"{who(guid, fid)[0]} 的{'、'.join(sorted(kinds))}有调整")
    for x, y, word in ((b, a, "移除"), (a, b, "恢复")):
        for guid, fid in sorted(x.removed - y.removed):
            obj, _, kind = who(guid, fid)
            out.append(f"{word} {obj}" + (f" 的 {kind}" if kind not in ("", "GameObject") else ""))
    for x, y, word in ((a, b, "移除"), (b, a, "添加")):
        lost = collections.Counter((owner(o), k) for f, (o, k, _) in x.comps.items() if f not in y.comps and k not in ("Transform", "RectTransform"))
        out += [f"{o} {word} {k}" + (f" ×{n}" if n > 1 else "") for (o, k), n in sorted(lost.items())]
        gone = [n for f, n in x.names.items() if f not in y.names]
        if gone:
            out.append(f"{word}物体: " + ", ".join(gone[:8]) + (f" 等 {len(gone)} 个" if len(gone) > 8 else ""))
    for f in a.names.keys() & b.names.keys():
        if a.names[f] != b.names[f]:
            out.append(f"改名: {a.names[f]} → {b.names[f]}")
    for f in a.comps.keys() & b.comps.keys():
        if a.comps[f][2] != b.comps[f][2]:
            p = props(flatten(a.comps[f][2]), flatten(b.comps[f][2]), guids)
            o, k, _ = b.comps[f]
            if rest := [x for x in p if not x.startswith("Control.icon ")]:
                out.append(f"{owner(o)} 的 {k}: " + ", ".join(rest[:4]) + (f" 等 {len(rest)} 处" if len(rest) > 4 else ""))
            if len(rest) < len(p):
                icons.append(owner(o))
    if icons:
        out.append("菜单图标: " + "、".join(dict.fromkeys(icons)))
    return out


def show(v, guids):
    if v is None:
        return "无"
    if m := REF.match(v):
        return os.path.basename(guids.get(m[2], "已不存在的文件")) if m[2] else "空" if m[1] == "0" else "本文件内的对象"
    return unquote(v) or "空"


def props(a, b, guids):
    out = []
    for k in list(dict.fromkeys([*a, *b])):
        x, y = a.get(k), b.get(k)
        if IGNORE.match(k) or same(x, y):
            continue
        head = k.split(".")[0]
        if head in MOVE:
            t = f"{MOVE[head]}有调整" if MOVE[head] else ""
        else:
            t = f"{k} {show(x, guids)} → {show(y, guids)}"
        if t and t not in out:
            out.append(t)
    return out


def material(old, new, guids):
    def parse(t):
        d = {k: "{" + r + "}" for k, r in re.findall(r"- (_\w+):\s*\n\s+m_Texture: \{([^}]*)\}", t)}
        d |= {k: v for k, v in re.findall(r"^    - (_\w+): (.+?)\r?$", t, re.M)}
        if m := re.search(r"m_Shader: (\{[^}]*\})", t):
            d["shader"] = m[1]
        return d

    a, b = parse(normalize(old)), parse(normalize(new))
    # lilToon 更新后会补上新属性，只统计数量
    added = [k for k in b if k not in a]
    out = props({k: v for k, v in a.items() if k in b}, {k: v for k, v in b.items() if k in a}, guids)
    if added:
        out.append(f"新增属性 {len(added)} 个（通常由 lilToon 更新写入）")
    return out
