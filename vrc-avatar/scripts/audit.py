#!/usr/bin/env python3
"""离线检查 VRChat 改模工程。只读，不需要打开 Unity。

用法: python audit.py [工程目录] [--own 自有目录名] [--tree]
  --own   Assets/ 下存放自有资产的文件夹；写在本机配置里或能自动识别时可以省略
  --tree  额外打印每个形象、服装和发型的来源、组件和菜单

输出分为三级：
  错误  很可能需要修
  确认  可能是有意为之，需要用户判断
  信息  仅供参考
"""
import argparse, collections, glob, io, json, os, re, sys
from concurrent.futures import ThreadPoolExecutor

sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding="utf-8")
sys.stderr.reconfigure(encoding="utf-8")
TEXT_EXT = (".prefab", ".unity", ".mat", ".controller", ".asset", ".anim", ".overrideController")
# 每一层的文件夹名，后面的是旧结构使用的名字
LAYERS = {"avatar": ("Avatars", "Upload"), "outfit": ("Outfits", "Costume"), "hair": ("Hair", "HairStyle")}
OPTIMIZERS = ("TraceAndOptimize", "d4rkAvatarOptimizer", "TextureCompressor")
LOCAL = os.environ.get("VRC_SKILL_HOME") or os.path.join(os.path.expanduser("~"), ".vrc-skills")


def read(path):
    with open(path, encoding="utf-8", errors="replace") as f:
        return f.read()


def config():
    """本机配置，不存在时返回空字典。"""
    path = os.path.join(LOCAL, "config.json")
    return json.loads(read(path)) if os.path.exists(path) else {}


def in_layer(path, layer):
    return any(f"/{n}/" in path for n in LAYERS[layer])


def find_own(root, name=None):
    """返回自有目录名：依次使用参数、本机配置、自动识别（含有形象文件夹或 *_Base.prefab）。"""
    assets = os.path.join(root, "Assets")
    if not os.path.isdir(assets):
        sys.exit("找不到 Assets，请传入 Unity 工程目录: " + root)
    for n in [name] if name else config().get("own", []):
        if os.path.isdir(os.path.join(assets, n)):
            return n
    hits = []
    for d in sorted(os.listdir(assets)):
        p = glob.escape(os.path.join(assets, d))
        if any(glob.glob(os.path.join(p, x)) for x in ("*/Avatars", "*/Base/*_Base.prefab", "Upload", "*/Upload", "*/Prefab/*_Base.prefab")):
            hits.append(d)
    if len(hits) == 1 and not name:
        return hits[0]
    sys.exit("无法确定自有目录，请用 --own 指定 Assets/ 下的文件夹名。" + (" 候选: " + ", ".join(hits) if hits else ""))


def unquote(s):
    s = s.strip()
    if len(s) > 1 and s[0] == s[-1] == '"':
        try:
            return s[1:-1].encode("ascii", "backslashreplace").decode("unicode_escape")
        except UnicodeDecodeError:
            return s[1:-1]
    return s


def rel(path, root):
    return os.path.relpath(path, root).replace("\\", "/")


def guid_index(root):
    metas = []
    for base in ("Assets", "Packages", "Library/PackageCache"):
        for d, _, fs in os.walk(os.path.join(root, base)):
            metas += [os.path.join(d, f) for f in fs if f.endswith(".meta")]

    def one(p):
        try:
            with open(p, encoding="utf-8", errors="replace") as f:
                m = re.search(r"^guid: (\w+)", f.read(400), re.M)
            return (m.group(1), rel(p[:-5], root)) if m else None
        except OSError:
            return None

    with ThreadPoolExecutor(16) as ex:
        return dict(x for x in ex.map(one, metas, chunksize=256) if x)


class Prefab:
    """一个 prefab 文件里和分层有关的信息。"""

    def __init__(self, path, root, guids):
        self.path, self.name = rel(path, root), os.path.splitext(os.path.basename(path))[0]
        self.text = read(path)
        self.source, self.children, self.comps, self.menus, self.toggles = None, [], [], [], []
        names = {}
        docs = re.findall(r"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n(.*?)(?=^--- !u!|\Z)", self.text, re.M | re.S)
        for cls, fid, stripped, body in docs:
            if cls == "1" and not stripped:
                m = re.search(r"^  m_Name: (.*)$", body, re.M)
                names[fid] = unquote(m.group(1)) if m else ""
        for cls, fid, stripped, body in docs:
            if cls == "1001":
                m = re.search(r"m_SourcePrefab: \{fileID: -?\d+, guid: (\w+)", body)
                src = guids.get(m.group(1), "缺失:" + m.group(1)) if m else "?"
                if re.search(r"m_TransformParent: \{fileID: 0\}", body):
                    self.source = src
                else:
                    self.children.append(src)
            elif cls == "114" and not stripped:
                m = re.search(r"m_Script: \{fileID: -?\d+, guid: (\w+)", body)
                comp = os.path.basename(guids.get(m.group(1), "?")).replace(".cs", "") if m else "?"
                go = re.search(r"m_GameObject: \{fileID: (-?\d+)", body)
                owner = names.get(go.group(1), "") if go else ""
                self.comps.append(comp)
                if comp == "ModularAvatarMenuItem":
                    kind = re.search(r"^ +type: (\d+)", body, re.M)
                    param = re.search(r"parameter:\s*\n\s+name: ?(.*)", body)
                    self.menus.append((owner, int(kind.group(1)) if kind else 0, unquote(param.group(1)) if param else ""))
        self.blueprint = [
            unquote(x) for x in re.findall(r"propertyPath: blueprintId\r?\n\s+value: ?(.*)", self.text)
        ] + [unquote(x) for x in re.findall(r"^  blueprintId: ?(.*)$", self.text, re.M)]
        self.blueprint = [x for x in self.blueprint if x]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("project", nargs="?", default=".")
    ap.add_argument("--own")
    ap.add_argument("--tree", action="store_true")
    a = ap.parse_args()
    root = os.path.abspath(a.project)
    assets, own = os.path.join(root, "Assets"), find_own(root, a.own)
    own_dir, own_rel = os.path.join(assets, own), "Assets/" + own
    guids = guid_index(root)
    found = collections.defaultdict(list)
    add = lambda lv, title, msg: found[(lv, title)].append(msg)

    files, refs, missing = [], collections.defaultdict(set), collections.defaultdict(list)
    for d, _, fs in os.walk(own_dir):
        files += [os.path.join(d, f) for f in fs if not f.endswith(".meta")]
    prefabs = {}
    for p in files:
        if not p.endswith(TEXT_EXT):
            continue
        r = rel(p, root)
        if p.endswith(".prefab"):
            prefabs[r] = Prefab(p, root, guids)
        text = prefabs[r].text if r in prefabs else read(p)
        for g in set(re.findall(r"guid: (\w{32})", text)):
            if g.startswith("0000000000000000"):
                continue
            if g in guids:
                refs[guids[g]].add(r)
            else:
                line = next(x.strip() for x in text.splitlines() if g in x)
                hint = "贴图" if "m_Texture" in line else "脚本" if "m_Script" in line else "引用"
                missing[(g, hint)].append(r)

    for (g, hint), users in missing.items():
        names = ", ".join(os.path.basename(u) for u in users)
        if hint == "贴图":
            add("信息", "材质引用的贴图不在工程里（多数是原材质自带的缺失）", f"{g[:8]}: {names}")
        else:
            add("错误" if hint == "脚本" else "确认", "引用的文件不在工程里", f"{hint} {g[:8]}: {names}")

    short = lambda p: p.replace(own_rel + "/", "")
    bases = [p for p in prefabs.values() if p.name.endswith("_Base")]
    uploads = [p for p in prefabs.values() if in_layer(p.path, "avatar")]
    costumes = [p for p in prefabs.values() if in_layer(p.path, "outfit")]
    hairs = [p for p in prefabs.values() if in_layer(p.path, "hair")]

    if not bases:
        add("信息", "没有 *_Base.prefab", "这个工程没有使用 vrc-avatar 的分层，下面的分层检查不适用")
    for b in bases:
        miss = [o for o in config().get("base_components", []) if o not in b.comps]
        if miss:
            add("确认", "Base 缺少本机配置里要求的组件", f"{short(b.path)}: {', '.join(miss)}")
        if b.blueprint:
            add("错误", "Base 上有 blueprintId", f"{short(b.path)}（所有形象都会继承它，可能互相覆盖上传）")

    base_paths = {b.path for b in bases}
    ids = collections.defaultdict(list)
    for u in uploads:
        if u.source not in base_paths:
            add("确认", "形象的父级不是 Base", f"{short(u.path)} <- {u.source}")
        c = [x for x in u.children if in_layer(x, "outfit") and x.startswith(own_rel)]
        h = [x for x in u.children if in_layer(x, "hair") and x.startswith(own_rel)]
        if not c:
            add("确认", "形象没有服装", short(u.path))
        if len(h) > 1:
            add("确认", "形象有多个发型", f"{short(u.path)}: {', '.join(map(os.path.basename, h))}")
        direct = [x for x in u.children if not x.startswith(own_rel)]
        if direct:
            add("确认", "形象里直接放了原 prefab", f"{short(u.path)}: {', '.join(direct)}")
        opt = [o for o in OPTIMIZERS if o in u.comps]
        if opt:
            add("确认", "形象上重复挂了优化组件", f"{short(u.path)}: {', '.join(opt)}")
        if not u.blueprint:
            add("信息", "形象还没有 blueprintId（首次上传后由 SDK 写入）", short(u.path))
        for i in u.blueprint:
            ids[i].append(short(u.path))
    for users in ids.values():
        if len(users) > 1:
            add("错误", "多个形象共用一个 blueprintId", ", ".join(users))
    saved = {u.path: u.blueprint[-1] if u.blueprint else "" for u in uploads}
    for p in sorted(x for x in guids.values() if x.startswith("Assets/") and x.endswith(".unity")):
        for body in read(os.path.join(root, p)).split("\n--- "):
            i = re.search(r"propertyPath: blueprintId\r?\n\s+value: ?(avtr_[\w-]+)", body)
            m = re.search(r"m_SourcePrefab: \{fileID: -?\d+, guid: (\w+)", body)
            u = guids.get(m.group(1)) if i and m else None
            if u in saved and not saved[u]:
                add("错误", "blueprintId 只保存在场景里，没有写回 prefab", f"{short(u)} <- {short(p)}: {i.group(1)}")
            elif u in saved and saved[u] != i.group(1):
                add("确认", "场景和 prefab 里的 blueprintId 不同", f"{short(u)} <- {short(p)}: {i.group(1)}")

    listed = set()
    for p in files:
        if p.endswith(".asset") and "avatarDescriptor:" in (t := read(p)):
            listed |= {guids.get(g) for g in re.findall(r"asset: \{fileID: -?\d+, guid: (\w+)", t)}
    if listed:
        for u in uploads:
            if u.path not in listed:
                add("信息", "不在 Uploader 清单里（可以是有意的）", short(u.path))

    outfit_names = {p.name for p in costumes + hairs}
    fixed = collections.defaultdict(list)
    for p in costumes + hairs:
        if (p.source or "").startswith("缺失"):
            add("错误", "原 prefab 丢失", f"{short(p.path)} <- {p.source}")
        if p.blueprint:
            add("错误", "服装或发型上有 blueprintId", short(p.path))
        for owner, kind, param in p.menus:
            if kind == 103 and owner != p.name and owner in outfit_names:
                add("错误", "菜单名是另一套服装的名字", f"{short(p.path)}: 菜单「{owner}」")
            if kind == 102 and param:
                fixed[param].append(p.name)
        used = {x for x in refs.get(p.path, ()) if x.endswith(".prefab")}
        if not used:
            add("信息", "没有被任何 prefab 使用", short(p.path))
    for param, who in fixed.items():
        if len(set(who)) > 1:
            add("信息", "多套服装共用手填参数（旧做法，新服装不要再用）", f"{param}: {', '.join(sorted(set(who)))}")

    skip = {own}
    for d in sorted(os.listdir(assets)):
        if os.path.isdir(os.path.join(assets, d)) and d not in skip:
            if not any(x.startswith(f"Assets/{d}/") for x in refs):
                add("信息", "没有被自有资产直接引用的第三方文件夹", d)

    print(f"工程: {root}\n自有目录: {own_rel}")
    print(f"Base {len(bases)}  形象 {len(uploads)}  服装 {len(costumes)}  发型 {len(hairs)}")
    if a.tree:
        for title, group in (("形象", uploads), ("服装", costumes), ("发型", hairs)):
            print(f"\n## {title}")
            for p in sorted(group, key=lambda x: x.path):
                print(f"- {short(p.path)} <- {short(p.source or '(非 variant)')}")
                for c in p.children:
                    print(f"    + {short(c)}")
                n = collections.Counter(c.replace("ModularAvatar", "") for c in p.comps)
                if n:
                    print("    " + ", ".join(f"{k}×{v}" for k, v in sorted(n.items())))
                if p.menus:
                    print("    菜单: " + ", ".join(o + (f"[{q}]" if q else "") for o, _, q in p.menus))
    for lv in ("错误", "确认", "信息"):
        for (l, title), msgs in found.items():
            if l == lv:
                print(f"\n[{lv}] {title}")
                for m in sorted(set(msgs)):
                    print("  - " + m)
    if not any(l == "错误" for l, _ in found):
        print("\n没有发现错误")


if __name__ == "__main__":
    main()
