#!/usr/bin/env python3
"""上传前检查和变更记录。不使用 git，不修改工程里的任何文件。

  upload.py status <工程>                       哪些形象需要重新上传，以及改了什么
  upload.py check  <工程> [形象 ...] [--all]     模拟构建并截图；不指定形象时只检查需要重新上传的
  upload.py wait   <工程>                       等待 Continuous Avatar Uploader 上传结束，在后台运行
  upload.py save   <工程> [--uploaded 形象 ...] [--note 文字 ...]   上传后保存快照，写变更记录

记录保存在 <工程的上级目录>/_Backup/<工程名>/：变更记录.md、快照/<时间>/、state.json
上级目录可以用本机配置的 records 修改。自有目录无法自动识别时，在子命令之前加 --own 文件夹名
"""
import argparse, collections, hashlib, json, os, re, shutil, subprocess, sys, tempfile, time
from concurrent.futures import ThreadPoolExecutor

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import changes  # noqa: E402
from audit import config, find_own, guid_index, in_layer, read, rel  # noqa: E402

FOLLOW = (".prefab", ".mat", ".asset", ".controller", ".overrideController", ".anim")
SKIP = (".unity", ".cs", ".asmdef", ".dll", ".shader", ".hlsl", ".cginc", ".md", ".txt")
LOG_DIR = os.path.join(os.environ.get("LOCALAPPDATA", ""), "Unity", "Editor")


class Project:
    def __init__(self, path, own=None):
        self.root = os.path.abspath(path)
        self.name = os.path.basename(self.root)
        self.own = "Assets/" + find_own(self.root, own)
        self.home = os.path.join(config().get("records") or os.path.join(os.path.dirname(self.root), "_Backup"), self.name)
        self.state_file = os.path.join(self.home, "state.json")
        self.state = json.loads(read(self.state_file)) if os.path.exists(self.state_file) else {"avatars": {}, "logs": {}}
        self.hashes = self.state.setdefault("hashes", {})
        self.guids = guid_index(self.root)
        self.keys = {p: g for g, p in self.guids.items()}
        self.refs = {}
        self.avatars = {}
        for p in self.guids.values():
            if p.startswith(self.own + "/") and p.endswith(".prefab"):
                ids = re.findall(r"avtr_[0-9a-f-]{36}", read(self.abs(p)))
                if ids or in_layer(p, "avatar"):
                    self.avatars[p] = ids[0] if ids else ""

    def abs(self, p):
        return os.path.join(self.root, p)

    def short(self, p):
        return p.replace(self.own + "/", "")

    def digest(self, p):
        try:
            st = os.stat(self.abs(p))
        except OSError:
            return ""
        c = self.hashes.get(p)
        if not c or c[0] != st.st_size or c[1] != st.st_mtime_ns:
            c = self.hashes[p] = [st.st_size, st.st_mtime_ns, changes.digest(self.abs(p))]
        return c[2]

    def deps(self, avatar):
        """形象用到的所有资产：自有的全部计入，原文件只跟踪 Assets/ 里的内容。"""
        seen, todo = set(), [avatar]
        while todo:
            p = todo.pop()
            if p in seen or not p.startswith("Assets/") or p.endswith(SKIP):
                continue
            seen.add(p)
            if p.endswith(FOLLOW):
                if p not in self.refs:
                    self.refs[p] = {self.guids[g] for g in set(re.findall(r"guid: (\w{32})", read(self.abs(p)))) if g in self.guids}
                todo += self.refs[p]
        # 自有贴图的导入设置也会影响上传结果
        seen |= {p + ".meta" for p in seen if p.startswith(self.own) and p.lower().endswith((".png", ".psd", ".tga", ".jpg"))}
        return seen

    def current(self):
        """{形象: {资产的 GUID: [路径, 内容指纹]}}。用 GUID 作为键，移动或改名不会被当成改动。"""
        deps = {a: self.deps(a) for a in self.avatars}
        every = sorted(set().union(*deps.values())) if deps else []
        with ThreadPoolExecutor(8) as ex:
            table = dict(zip(every, ex.map(self.digest, every)))
        key = lambda p: self.keys[p[:-5]] + ".meta" if p.endswith(".meta") else self.keys[p]
        return {a: {key(p): [p, table[p]] for p in d} for a, d in deps.items()}

    def packages(self):
        try:
            lock = json.loads(read(self.abs("Packages/vpm-manifest.json"))).get("locked", {})
        except (OSError, ValueError):
            return {}
        return {k: v.get("version", "") for k, v in lock.items()}

    def write_state(self):
        os.makedirs(self.home, exist_ok=True)
        with open(self.state_file + ".tmp", "w", encoding="utf-8") as f:
            json.dump(self.state, f, ensure_ascii=False)
        os.replace(self.state_file + ".tmp", self.state_file)


def unity(project, script, **kw):
    """在已打开的 Unity 里执行脚本，返回 (结果, 错误信息)。"""
    cmd = ["isuzu-unity-cli", "call", "execute_code", "--project", project.name, "--file", os.path.join(HERE, script)]
    for k, v in kw.items():
        cmd += [f"--args.{k}", str(v).replace("\\", "/")]
    try:
        r = subprocess.run(cmd, capture_output=True, encoding="utf-8", errors="replace", timeout=300)
    except (OSError, subprocess.TimeoutExpired) as e:
        return None, str(e)
    for line in r.stdout.splitlines():
        if line.startswith("{"):
            try:
                return json.loads(line)["returnValue"], None
            except (ValueError, KeyError):
                pass
    return None, (r.stdout + r.stderr).strip()[:1500]


def describe(pr, items):
    """items = [(资产, 旧文件, 新文件)]，返回 {资产: [变化]}。"""
    def run(names, need):
        return {p: changes.compare(read(a), read(b), p, pr.guids, need, names) if p.endswith(changes.TEXT) else ["内容有变化"] for p, a, b in items}

    need = set()
    out = run({}, need)
    if need:
        with tempfile.NamedTemporaryFile("w", suffix=".json", delete=False, encoding="utf-8") as f:
            json.dump(["|".join(x or "" for x in k) for k in need], f, ensure_ascii=False)
        names, err = unity(pr, "names.cs", file=f.name)
        os.unlink(f.name)
        if names:
            out = run(names, set())
        elif err:
            print("（Unity 没有打开或正忙，下面的部分对象没有名字）\n")
    return out


def record(pr, a):
    """形象上次上传时的记录。prefab 改名之后按上传 ID 查找。"""
    known = pr.state["avatars"]
    return known.get(a) or next((r for r in known.values() if pr.avatars[a] and r["id"] == pr.avatars[a]), None)


def pending(pr, now):
    """返回 (需要重新上传 {形象: [变化的 GUID]}, 最新 [形象], 没有记录 [形象])。"""
    stale, fresh, unknown = {}, [], []
    for a, cur in now.items():
        rec = record(pr, a)
        if not rec:
            unknown.append(a)
            continue
        old = rec["deps"]
        diff = [k for k in old.keys() | cur.keys() if old.get(k, [0, 0])[1] != cur.get(k, [0, 0])[1]]
        if diff:
            stale[a] = diff
        else:
            fresh.append(a)
    return stale, fresh, unknown


def label(p):
    return os.path.splitext(os.path.basename(p))[0]


def status(pr, now, limit=12):
    stale, fresh, unknown = pending(pr, now)
    users = collections.defaultdict(list)
    for a, ks in stale.items():
        for k in ks:
            users[k].append(a)
    items, detail, shop, files = [], {}, 0, collections.defaultdict(list)
    for k, who in users.items():
        rec = record(pr, who[0])
        old, cur = rec["deps"].get(k), now[who[0]].get(k)
        path = (cur or old)[0]
        users[k] = (path, who)
        if old and cur:
            before = os.path.join(pr.home, "快照", rec["snapshot"], old[0])
            if os.path.exists(before):
                items.append((path, before, pr.abs(path)))
            else:
                detail[path] = ["内容有变化，旧版本的快照已不存在" if path.startswith(pr.own) else "原文件有变化"]
        elif path.startswith(pr.own):  # 同一个文件夹里增减的文件合并显示，导入设置不单独列出
            if not path.endswith(".meta"):
                files[(os.path.dirname(path), tuple(who), "新使用" if cur else "不再使用")].append(label(path))
        else:  # 增减的原文件只统计数量，避免淹没真正的改动
            shop += 1
    detail |= describe(pr, items)
    if stale:
        print("需要重新上传：")
        for a in stale:
            print(f"- {label(a)}（上次记录 {record(pr, a)['time']}）")
        print("\n与上次上传时相比的变化：")
        everyone = lambda who: "全部形象" if len(who) == len(now) - len(unknown) and len(who) > 1 else "、".join(map(label, who))
        for p, who in sorted(users.values()):
            if p not in detail:
                continue
            who = everyone(who)
            print(f"\n{pr.short(p)}  → {who}")
            d = detail[p] or ["只有自动写入的变化"]
            for x in d[:limit]:
                print("  - " + x[:240])
            if len(d) > limit:
                print(f"  - 另有 {len(d) - limit} 处，对比文件查看")
        if files:
            print("\n增减的文件：")
        for (folder, who, word), names in sorted(files.items()):
            print(f"- {word} {pr.short(folder)}/ 里的 " + "、".join(sorted(names)[:6]) + (f" 等 {len(names)} 个" if len(names) > 6 else "") + f"  → {everyone(who)}")
        if shop:
            print(f"\n另外，使用的原文件增减 {shop} 个")
    if fresh:
        print("\n和线上一致：" + "、".join(map(label, fresh)))
    if unknown:
        print("\n没有上传记录：" + "、".join(map(label, unknown)))
    old, cur = pr.state.get("packages", {}), pr.packages()
    up = [f"{k.split('.')[-1]} {old.get(k, '新增')} → {cur.get(k, '移除')}" for k in sorted(old.keys() | cur.keys()) if old.get(k) != cur.get(k)] if old else []
    if up:
        print("\n工具包版本变化（不会单独要求重新上传）：" + "，".join(up))
    return stale


OPENED = "\n[vrc-upload] 等待上传"  # uploader.cs 打开上传窗口时写进日志，后面是工程路径


def uploads_in_log(pr, batch_only=False):
    """从 Unity 日志里找出还没有记录的上传。batch_only 时只看最近一次打开上传窗口之后的内容。

    返回 (已确认 {形象: 之后又保存过的自有文件}, 只看到构建 {同上}, 失败 [名字], 处理到的位置)
    """
    ok, built, failed, marks = {}, {}, [], {}
    by_id = {i: a for a, i in pr.avatars.items() if i}
    for name in ("Editor.log",) if batch_only else ("Editor-prev.log", "Editor.log"):
        path = os.path.join(LOG_DIR, name)
        if not os.path.exists(path):
            continue
        with open(path, "rb") as f:
            data = f.read()
        text = data.decode("utf-8", "replace")
        m = re.search(r"Successfully changed project path to: (.*)", text[:20000])
        same = lambda p: os.path.normcase(os.path.abspath(p.strip())) == os.path.normcase(pr.root)
        mine = bool(m) and same(m[1])  # 同时打开过多个工程时，日志开头可能是另一个工程，这时只读取 publish.cs 写的记录
        key = hashlib.sha1(data[:4096]).hexdigest()
        start = max(text.rfind(OPENED), 0) if batch_only else pr.state["logs"].get(key, 0)
        marks[key] = len(text)
        cur, batch, saved = None, None, []
        pat = re.compile(
            r"^Bundle Name: prefab-id-v1_(avtr_[0-9a-f-]{36})|^\[CAU Orchestrator\] (Uploading avatar \d+/\d+ .*|Avatar \d+/\d+ uploaded)"
            r"|^Start importing (Assets/.*?) using Guid|^(Got ApiErrorException|[\w.]*Exception: .*)"
            r"|^\[vrc-upload\] 上传成功 (avtr_[0-9a-f-]{36}) (.*)|^\[vrc-upload\] 等待上传 (.*)", re.M)
        broken = False
        for m in pat.finditer(text, start):
            if m[7]:
                mine = same(m[7])
            elif m[5]:
                if m[5] in by_id and same(m[6]):
                    ok[by_id[m[5]]] = m.end()
            elif not mine:
                continue
            elif m[1]:
                cur = by_id.get(m[1])
                if cur and not batch:
                    built[cur] = m.end()
            elif m[2] and m[2].startswith("Uploading"):
                batch, cur, broken = m[2].split(": ", 1)[-1].strip(), None, False
            elif m[2]:
                if cur and not broken:
                    ok[cur] = m.end()
                elif batch:
                    failed.append(batch)
                batch = None
            elif m[3]:
                if m[3].startswith(pr.own + "/") and not m[3].endswith(".unity"):
                    saved.append((m.end(), m[3]))
            elif batch:  # 只有来自上传工具的异常才算失败，每条日志以 (Filename: 结尾
                end = text.find("\n(Filename:", m.end())
                broken |= m[4].startswith("Got Api") or "ContinuousAvatarUploader" in text[m.end():min(end if end > 0 else m.end(), m.end() + 20000)]
        for table in (ok, built):
            for a, pos in table.items():
                if isinstance(pos, int):
                    table[a] = sorted({p for at, p in saved if at > pos and p in pr.deps(a)})
    built = {a: v for a, v in built.items() if a not in ok}
    return ok, built, failed, marks


def wait(pr):
    """从 uploader.cs 打开窗口时写的记录开始读取日志，等到这一批上传结束。"""
    path, start, shown = os.path.join(LOG_DIR, "Editor.log"), None, 0
    while True:
        with open(path, "rb") as f:
            if start is None or os.path.getsize(path) < start:
                at = f.read().rfind(OPENED.encode())
                if at < 0:
                    sys.exit("请先用 uploader.cs 打开上传窗口。")
                start, shown = at, 0
            f.seek(start)
            text = f.read().decode("utf-8", "replace")
        steps = re.findall(r"^\[CAU Orchestrator\] Uploading avatar (\d+/\d+) .*?: (.*)", text, re.M)
        for n, name in steps[shown:]:
            print(f"{time.strftime('%H:%M:%S')} {n} {name.strip()}", flush=True)
        shown = len(steps)
        if re.search(r"^\[CAU Orchestrator\] (Uploading finished for|Upload cancelled|.*Upload finished: )", text, re.M):
            break
        time.sleep(5)
    # 全部成功结束时会弹出「Finished Uploading Avatars!」，等待弹窗出现后自动点 OK
    if not re.search(r"^\[CAU Orchestrator\] .*Upload finished: ", text, re.M):
        for _ in range(60):
            try:
                r = subprocess.run(
                    ["isuzu-unity-cli", "call", "editor_dialog_list", "--project", pr.name],
                    capture_output=True, encoding="utf-8", errors="replace", timeout=15,
                )
            except (OSError, subprocess.TimeoutExpired):
                break
            if "Finished Uploading Avatars!" in r.stdout:
                try:
                    subprocess.run(
                        ["isuzu-unity-cli", "call", "editor_dialog_press", "--project", pr.name, "--button", "OK", "--confirm", "true"],
                        capture_output=True, encoding="utf-8", errors="replace", timeout=15,
                    )
                except (OSError, subprocess.TimeoutExpired):
                    pass
                for _ in range(20):
                    with open(path, "rb") as f:
                        f.seek(start)
                        if re.search(r"^\[CAU Orchestrator\] .*Upload finished: ", f.read().decode("utf-8", "replace"), re.M):
                            break
                    time.sleep(0.5)
                break
            with open(path, "rb") as f:
                f.seek(start)
                if re.search(r"^\[CAU Orchestrator\] .*Upload finished: ", f.read().decode("utf-8", "replace"), re.M):
                    break
            time.sleep(1)
    ok, _, failed, _ = uploads_in_log(pr, batch_only=True)
    print("成功：" + ("、".join(map(label, ok)) or "没有"))
    if failed:
        print("失败：" + "、".join(dict.fromkeys(failed)) + "。原因显示在上传窗口下方")
    sys.exit(1 if failed or not ok else 0)


def snapshot(pr, now):
    """按原目录结构复制自有目录和用到的原材质；没有变化的文件与上一份快照共用磁盘空间。"""
    base = os.path.join(pr.home, "快照")
    prev = sorted(os.listdir(base))[-1:] if os.path.isdir(base) else []
    stamp = time.strftime("%Y-%m-%d_%H%M%S")
    files = [rel(os.path.join(d, f), pr.root) for d, _, fs in os.walk(pr.abs(pr.own)) for f in fs]
    files += sorted({p for d in now.values() for p, _ in d.values() if p.endswith(".mat") and not p.startswith(pr.own)})
    if os.path.exists(pr.abs("Packages/vpm-manifest.json")):
        files.append("Packages/vpm-manifest.json")
    dest = os.path.join(base, stamp)
    for d in {os.path.dirname(f) for f in files}:
        os.makedirs(os.path.join(dest, d), exist_ok=True)

    def one(f):
        src, dst = pr.abs(f), os.path.join(dest, f)
        if prev:
            old = os.path.join(base, prev[0], f)
            try:
                a, b = os.stat(src), os.stat(old)
                if a.st_size == b.st_size and a.st_mtime_ns == b.st_mtime_ns:
                    os.link(old, dst)
                    return 0
            except OSError:
                pass
        shutil.copy2(src, dst)
        return os.path.getsize(dst)

    with ThreadPoolExecutor(8) as ex:
        size = sum(ex.map(one, files))
    return stamp, len(files), size


def find(pr, names):
    out = []
    for n in names:
        hit = [a for a in pr.avatars if label(a) == n or a == n]
        if len(hit) != 1:
            sys.exit(f"找不到形象: {n}\n可选: " + "、".join(map(label, pr.avatars)))
        out += hit
    return out


def save(pr, now, args):
    ok, built, failed, marks = uploads_in_log(pr)
    named = find(pr, args.uploaded)
    done = list(dict.fromkeys([*ok, *named]))
    ask = [a for a in built if a not in done]
    if failed:
        print("上传失败，没有记录：" + "、".join(dict.fromkeys(failed)))
    if ask:
        print("日志里只有构建记录，无法确认是否上传成功：" + "、".join(map(label, ask)))
        print("用 publish.cs 的 step=ids online=true 查看线上的更新时间，确认已经上传后用 --uploaded 指定。这次没有保存任何内容。" if not args.skip else "按 --skip 忽略。")
        if not args.skip:
            sys.exit(2)
    if not done:
        sys.exit("日志里没有新的上传。用户确认上传过时，用 --uploaded 指定形象。")
    for a in done:
        again = [p for p in (ok | built).get(a, []) if a in pr.state["avatars"] or p != a]  # 首次上传会写回 ID，不算改动
        if again:
            print(f"注意：{label(a)} 上传之后又保存过 {', '.join(map(pr.short, again))}，线上可能不包含这些改动")
    if args.dry:
        print("将要记录的上传：" + "、".join(map(label, done)))
        return
    stamp, count, size = snapshot(pr, now)
    when = time.strftime("%Y-%m-%d %H:%M")
    for a in done:
        for old in [k for k, r in pr.state["avatars"].items() if pr.avatars[a] and r["id"] == pr.avatars[a]]:
            del pr.state["avatars"][old]  # 移动或改名之前的记录
        pr.state["avatars"][a] = {"id": pr.avatars[a], "time": when, "snapshot": stamp, "deps": now[a]}
    old, cur = pr.state.get("packages", {}), pr.packages()
    pack = [f"{k.split('.')[-1]} {old.get(k, '新增')} → {cur.get(k, '移除')}" for k in sorted(old.keys() | cur.keys()) if old.get(k) != cur.get(k)] if old else []
    pr.state["packages"], pr.state["logs"] = cur, pr.state["logs"] | marks
    entry = f"## {when}\n\n上传：{'、'.join(map(label, done))}\n\n"
    entry += "".join(f"- {n}\n" for n in args.note)
    if pack:
        entry += f"- 工具包：{'，'.join(pack)}\n"
    entry += f"\n快照：`快照/{stamp}`\n"
    log = os.path.join(pr.home, "变更记录.md")
    head = f"# {pr.name} 变更记录\n\n"
    body = read(log)[len(head):] if os.path.exists(log) else ""
    with open(log, "w", encoding="utf-8", newline="\n") as f:
        f.write(head + entry + ("\n" + body if body else ""))
    pr.write_state()
    print(f"已记录 {len(done)} 个形象；快照 {count} 个文件，新增占用 {size / 1048576:.1f} MB\n{log}\n\n{entry}")


def check(pr, now, args):
    if args.all:
        listed = set()
        for p in pr.guids.values():
            if p.startswith(pr.own) and p.endswith(".asset") and "avatarDescriptor:" in (t := read(pr.abs(p))):
                listed |= {pr.guids.get(g) for g in re.findall(r"asset: \{fileID: -?\d+, guid: (\w+)", t)}
        todo = [a for a in pr.avatars if a in listed] or list(pr.avatars)
    elif args.names:
        todo = find(pr, args.names)
    else:
        todo = list(pending(pr, now)[0])
        if not todo:
            print("没有需要重新上传的形象。要检查指定的形象时写上名字，检查清单里的全部形象用 --all。")
            return
    out = args.out or os.path.join(tempfile.gettempdir(), "vrc-upload", pr.name)
    os.makedirs(out, exist_ok=True)
    bad = 0
    for a in todo:
        r, err = unity(pr, "check.cs", path=a, out=os.path.join(out, label(a) + ".png"))
        if err:
            bad += 1
            print(f"\n{label(a)}：检查没有完成\n  {err}")
            continue
        bad += bool(r["problems"])
        print(f"\n{label(a)}：" + ("有问题" if r["problems"] else "没有发现问题") + f"（{r['seconds']} 秒）")
        for x in r["problems"]:
            print("  [问题] " + x)
        for x in r["notes"]:
            print("  " + x)
        print("  图片 " + r["image"])
    sys.exit(1 if bad else 0)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--own")
    sub = ap.add_subparsers(dest="cmd", required=True)
    s = sub.add_parser("status")
    s.add_argument("project")
    c = sub.add_parser("check")
    c.add_argument("project")
    c.add_argument("names", nargs="*")
    c.add_argument("--all", action="store_true")
    c.add_argument("--out")
    w = sub.add_parser("wait")
    w.add_argument("project")
    v = sub.add_parser("save")
    v.add_argument("project")
    v.add_argument("--uploaded", nargs="*", default=[], help="用户确认已上传的形象")
    v.add_argument("--note", nargs="*", default=[], help="写进变更记录的文字，每条一行")
    v.add_argument("--skip", action="store_true", help="忽略只有构建记录的形象")
    v.add_argument("--dry", action="store_true", help="只显示将要记录的上传")
    a = ap.parse_args()
    pr = Project(a.project, a.own)
    if a.cmd == "wait":
        return wait(pr)
    now = pr.current()
    {"status": lambda: status(pr, now), "check": lambda: check(pr, now, a), "save": lambda: save(pr, now, a)}[a.cmd]()


if __name__ == "__main__":
    main()
