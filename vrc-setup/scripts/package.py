#!/usr/bin/env python3
"""导入之前检查买来的素材。只读，不需要打开 Unity，也不解压到工程里。

用法: python package.py <zip / unitypackage / 文件夹> [工程] [--extract 目录] [--all]
  工程        和工程里已有的文件比较，并检查缺少的依赖
  --extract   把没有问题的 unitypackage 从 zip 里取出来，方便导入
  --all       列出全部 prefab，默认最多 15 个

[问题] 不要直接导入，先处理
[注意] 可以导入，但需要先告诉用户
"""
import argparse, collections, os, re, sys, tarfile, zipfile

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "vrc-avatar", "scripts"))
from audit import guid_index  # noqa: E402  导入时已把输出设为 UTF-8

CODE = (".cs", ".dll", ".asmdef", ".asmref", ".exe", ".bat", ".ps1")
TEXT = (".prefab", ".mat", ".asset", ".controller", ".overridecontroller", ".anim", ".unity")


def real_name(info):
    """没有 UTF-8 标记的 zip 用的是作者电脑的编码，多数是日文 Windows。"""
    if info.flag_bits & 0x800:
        return info.filename
    try:
        raw = info.filename.encode("cp437")
    except UnicodeEncodeError:
        return info.filename
    for enc in ("utf-8", "cp932", "gbk"):
        try:
            return raw.decode(enc)
        except UnicodeDecodeError:
            pass
    return info.filename


def sources(path):
    """依次返回 (显示的名字, 打开方法)，另外返回其他压缩包的名字。"""
    packs, nested = [], []

    def add(p, shown):
        low = p.lower()
        if low.endswith(".unitypackage"):
            packs.append((shown, lambda: open(p, "rb")))
        elif low.endswith(".zip"):
            z = zipfile.ZipFile(p)
            for i in z.infolist():
                n = real_name(i)
                if i.flag_bits & 1:
                    sys.exit(f"{shown} 有密码，请用户先解压")
                if n.lower().endswith(".unitypackage"):
                    packs.append((n, lambda z=z, i=i: z.open(i)))
                elif n.lower().endswith((".zip", ".rar", ".7z")):
                    nested.append(n)
        elif low.endswith((".rar", ".7z")):
            nested.append(shown)

    if os.path.isdir(path):
        for d, _, fs in os.walk(path):
            for f in sorted(fs):
                add(os.path.join(d, f), os.path.relpath(os.path.join(d, f), path).replace("\\", "/"))
    else:
        add(path, os.path.basename(path))
    return packs, nested


def load(stream):
    """读取一个 unitypackage，返回 ({GUID: 路径}, {GUID: 内容})。只保留文本资产的内容。"""
    paths, texts = {}, {}
    with tarfile.open(fileobj=stream, mode="r|gz") as t:
        for m in t:
            if not m.isfile():
                continue
            parts = [x for x in m.name.split("/") if x not in ("", ".")]
            if len(parts) != 2:
                continue
            guid, kind = parts
            if kind == "pathname":
                paths[guid] = t.extractfile(m).read().decode("utf-8", "replace").split("\n")[0].strip()
            elif kind == "asset" and m.size < 1 << 28:
                f = t.extractfile(m)
                head = f.read(5)
                if head == b"%YAML":
                    texts[guid] = f.read().decode("utf-8", "replace")
    return paths, texts


def shorten(names, n=5):
    names = sorted(names)
    return "、".join(names[:n]) + (f" 等 {len(names)} 个" if len(names) > n else "")


def inspect(name, opener, project, show_all):
    """检查一个包，返回 (是否有问题, 文件表)。"""
    with opener() as f:
        paths, texts = load(f)
    bad, warn, info = [], [], []
    files = {g: p for g, p in paths.items() if os.path.splitext(p)[1]}
    tops = collections.Counter("/".join(p.split("/")[:3]) if p.count("/") > 2 else os.path.dirname(p) for p in files.values())
    outside = [p for p in paths.values() if not p.startswith("Assets/") and p != "Assets" or ".." in p.split("/")]
    if outside:
        bad.append("会写到 Assets/ 以外的位置：" + shorten(outside))
    code = [p for p in files.values() if p.lower().endswith(CODE)]
    if code:
        warn.append("包含脚本，导入后会在 Unity 里自动运行，确认来源可信再导入：" + shorten(code))

    if project:
        have, root = project
        tools, same, moved = collections.Counter(), [], []
        for g, p in files.items():
            old = have.get(g)
            if not old:
                continue
            if old.startswith(("Packages/", "Library/PackageCache/")):
                tools[old.split("/")[2 if old.startswith("Library") else 1].split("@")[0]] += 1
            elif old == p:
                same.append(p)
            else:
                moved.append(f"{p} → {old}")
        if tools:
            bad.append("和已经安装的工具包重复，不要导入：" + "、".join(f"{k}（{n} 个文件）" for k, n in tools.most_common(3)))
        if same:
            warn.append(f"工程里已有其中 {len(same)} 个文件，导入会覆盖它们，手工修改会丢失")
        if moved:
            bad.append("会覆盖工程里其他位置的文件，因为 GUID 相同：" + shorten(moved, 3))
        taken = {p for p in files.values() if p not in same and have.get(None, {}).get(p)}
        if taken:
            warn.append("路径相同但内容来自别的素材，导入后会自动改名：" + shorten(taken, 3))
        scripts, shaders = collections.defaultdict(set), collections.defaultdict(set)
        for g, t in texts.items():
            if paths.get(g, "").lower().endswith(TEXT):
                for table, key in ((scripts, "m_Script"), (shaders, "m_Shader")):
                    for r in re.findall(key + r": \{fileID: -?\d+, guid: (\w{32})", t):
                        if r not in paths and r not in have and not r.startswith("0" * 16):
                            table[r].add(os.path.basename(paths[g]))
        for table, what in ((scripts, "脚本，对应的组件会失效"), (shaders, "着色器，材质会变成粉色")):
            if table:
                users = set().union(*table.values())
                warn.append(f"缺少{what}，用到的文件：" + shorten(users, 4))
    if any("_lilToonVersion" in t for t in texts.values()):
        info.append("材质使用 lilToon")
    prefabs = sorted(p for p in files.values() if p.endswith(".prefab"))
    print(f"\n## {name}\n{len(files)} 个文件，位于 " + "、".join(k for k, _ in tops.most_common(3)))
    for tag, group in (("问题", bad), ("注意", warn), ("信息", info)):
        for x in group:
            print(f"[{tag}] {x}")
    if prefabs:
        print("prefab：")
        for p in prefabs if show_all else prefabs[:15]:
            print("  " + p)
        if len(prefabs) > 15 and not show_all:
            print(f"  另有 {len(prefabs) - 15} 个，用 --all 查看")
    return bool(bad), files


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("source")
    ap.add_argument("project", nargs="?")
    ap.add_argument("--extract")
    ap.add_argument("--all", action="store_true")
    a = ap.parse_args()
    if not os.path.exists(a.source):
        sys.exit("找不到: " + a.source)
    project = None
    if a.project:
        if not os.path.isdir(os.path.join(a.project, "Assets")):
            sys.exit("这不是 Unity 工程: " + a.project)
        have = guid_index(os.path.abspath(a.project))
        project = ({**have, None: {p: g for g, p in have.items()}}, a.project)
    packs, nested = sources(a.source)
    if not packs:
        print("没有找到 unitypackage。" + ("里面还有压缩包，先解压：" + shorten(nested) if nested else "可能只包含贴图或 FBX，需要手工放进工程。"))
    problems = 0
    for name, opener in packs:
        bad, _ = inspect(name, opener, project, a.all)
        problems += bad
        if a.extract and not bad:
            os.makedirs(a.extract, exist_ok=True)
            out = os.path.join(a.extract, os.path.basename(name))
            with opener() as src, open(out, "wb") as dst:
                while chunk := src.read(1 << 20):
                    dst.write(chunk)
            print("已取出：" + os.path.abspath(out).replace("\\", "/"))
    if nested and packs:
        print("\n里面还有压缩包：" + shorten(nested))
    sys.exit(1 if problems else 0)


if __name__ == "__main__":
    main()
