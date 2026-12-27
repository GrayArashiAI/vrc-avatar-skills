"""合成封面和对比图，使用 Edge 或 Chrome 渲染，不需要安装其他软件，也不需要打开 Unity。

用法:
  python cover.py make <主题.json> [...]            合成 1200×900 的封面，可以同时写多个主题
  python cover.py sheet <输出.png> <图片或文件夹> [...]   拼成对比图。写成 编号=图片 时显示编号，
                                                   写成 编号=图片@x,y,宽,高 时只放大这一部分
  python cover.py icons <输出.png>                  显示全部图标的名字和颜色的用途
选项: --cols 每行几张，--width 每张的宽度，--rows 每页几行（默认 4），超过一页时输出 _2.png、_3.png
主题的写法见 cover.md。
"""
import argparse, json, os, re, shutil, struct, subprocess, sys, tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

for s in (sys.stdout, sys.stderr):
    s.reconfigure(encoding="utf-8")
HTML = Path(__file__).with_name("cover.html").read_text(encoding="utf-8")
FIELDS = {"image", "out", "title", "tag", "colors", "pattern", "icons", "person", "font", "size", "titleWidth"}
COLORS = {"bg", "disc", "ring", "ink", "accent"}


def png_size(path):
    head = Path(path).read_bytes()[:24]
    if head[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError(f"不是 PNG 图片: {path}")
    return struct.unpack(">II", head[16:24])


def browser():
    roots = [os.environ.get(k) for k in ("ProgramFiles(x86)", "ProgramFiles", "LOCALAPPDATA")]
    for exe in ("Microsoft/Edge/Application/msedge.exe", "Google/Chrome/Application/chrome.exe"):
        for r in filter(None, roots):
            if (Path(r) / exe).exists():
                return str(Path(r) / exe)
    return shutil.which("msedge") or shutil.which("chrome") or sys.exit("找不到 Edge 或 Chrome")


def render(data, out, w, h):
    """每次使用单独的浏览器目录，否则同时运行时会有图片没有生成。"""
    out = Path(out).resolve()
    out.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="vrc-cover-", ignore_cleanup_errors=True) as tmp:
        page, shot = Path(tmp) / "page.html", Path(tmp) / "shot.png"
        text = json.dumps(data, ensure_ascii=False).replace("</", "<\\/")
        page.write_text(HTML.replace("const DATA=null;", f"const DATA={text};"), encoding="utf-8")
        r = subprocess.run([browser(), "--headless", "--disable-gpu", "--hide-scrollbars", "--allow-file-access-from-files", "--no-first-run",
                            "--force-device-scale-factor=1", "--enable-logging=stderr", f"--user-data-dir={Path(tmp) / 'profile'}", f"--window-size={w},{h}",
                            "--virtual-time-budget=6000", f"--screenshot={shot}", page.as_uri()], capture_output=True, timeout=90)
        log = r.stderr.decode("utf-8", "replace")
        if m := re.search(r'COVER-ERROR (.*?)", source', log):
            raise ValueError(m[1])
        ok = re.search(r'COVER-OK (.*?)", source', log)
        if not ok or not shot.exists() or png_size(shot) != (w, h):
            raise ValueError("浏览器没有生成图片: " + log[-600:])
        shutil.copyfile(shot, out)
    return f"{out.as_posix()} {w}×{h} {ok[1]}".strip()


def make(path):
    path = Path(path).resolve()
    t = json.loads(path.read_text(encoding="utf-8-sig"))
    if bad := set(t) - FIELDS:
        raise ValueError(f"{path.name} 有不认识的字段: {', '.join(sorted(bad))}")
    if lost := [k for k in ("image", "out", "title", "colors", "pattern") if not t.get(k)] + sorted(COLORS - set(t.get("colors", {}))):
        raise ValueError(f"{path.name} 缺少: {', '.join(lost)}")
    image = path.parent / t["image"]
    w, h = png_size(image)
    t.update(mode="cover", image=image.as_uri(), ratio=h / w, title=[t["title"]] if isinstance(t["title"], str) else t["title"])
    t.setdefault("icons", [])
    t.setdefault("titleWidth", 480)
    return render(t, path.parent / t["out"], 1200, 900)


def sheet(out, sources, cols, rows, width):
    items = []
    for s in sources:
        label, box = "", None
        if not Path(s).exists():   # 路径本身也可能带有 = 和 @
            label, p = s.split("=", 1) if "=" in s else ("", s)
            if m := re.fullmatch(r"(.+)@([\d.]+(?:,[\d.]+){3})", p):
                p, box = m[1], m[2]
        else:
            p = s
        for f in sorted(Path(p).glob("*.png")) if Path(p).is_dir() else [Path(p)]:
            w, h = size = png_size(f)
            items.append({"label": label or f.stem.split("_")[0], "image": f.resolve().as_uri(), "size": size, "box": [float(x) for x in box.split(",")] if box else [0, 0, w, h]})
    if not items:
        raise ValueError("没有图片")
    x, y, w, h = items[0]["box"]
    height, page, out = round(width * h / w), cols * rows, Path(out)
    jobs = []
    for k in range(0, len(items), page):
        part = items[k:k + page]
        c = min(cols, len(part))
        data = {"mode": "sheet", "cols": c, "width": width, "height": height, "items": part}
        jobs.append((data, out if k == 0 else out.with_stem(f"{out.stem}_{k // page + 1}"), c * width, -(-len(part) // c) * height))
    return jobs


def main():
    a = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    a.add_argument("command", choices=["make", "sheet", "icons"])
    a.add_argument("paths", nargs="+")
    a.add_argument("--cols", type=int, default=5)
    a.add_argument("--rows", type=int, default=4)
    a.add_argument("--width", type=int, default=400)
    o = a.parse_intermixed_args()
    try:
        if o.command == "make":
            jobs = [(make, p) for p in o.paths]
        elif o.command == "sheet":
            jobs = [(render, *j) for j in sheet(o.paths[0], o.paths[1:], o.cols, o.rows, o.width)]
        else:
            jobs = [(render, {"mode": "list", "w": 1600, "h": 860}, o.paths[0], 1600, 860)]
    except (ValueError, OSError) as e:
        sys.exit(f"失败: {e}")
    failed = False
    with ThreadPoolExecutor(4) as pool:
        for r in [pool.submit(*j) for j in jobs]:
            try:
                print(r.result())
            except (ValueError, OSError, subprocess.TimeoutExpired) as e:
                failed = True
                print(f"失败: {e}", file=sys.stderr)
    sys.exit(failed)


if __name__ == "__main__":
    main()
