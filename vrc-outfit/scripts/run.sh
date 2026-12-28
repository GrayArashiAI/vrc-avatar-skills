#!/usr/bin/env bash
# 在已打开的 Unity 里执行脚本，只显示返回值。先找同目录的脚本，再找 vrc-setup 和 vrc-upload 的脚本。
# 用法: run.sh <import|base|publish|uploader|cover|thumbnail|inspect|create|apply|icons|compose|preview|fit|weights|cut> 参数=值 ...
# 同时打开了多个 Unity 时，用环境变量指定工程: UNITY_PROJECT=<工程名> run.sh ...
dir=$(cd "$(dirname "$0")" && pwd)
name=$1; shift
opts=(); [ -n "$UNITY_PROJECT" ] && opts+=(--project "$UNITY_PROJECT")
for kv in "$@"; do opts+=("--args.${kv%%=*}" "${kv#*=}"); done
for d in "$dir" "$dir/../../vrc-setup/scripts" "$dir/../../vrc-upload/scripts"; do file=$d/$name.cs; [ -f "$file" ] && break; done
[ -f "$file" ] || { echo "没有这个脚本: $name"; exit 2; }
if grep -q '^stage(\|^// 需要 stage.cs' "$file"; then
  body=$file; file=$(mktemp --suffix=.cs); trap 'rm -f "$file"' EXIT
  cat "$dir/stage.cs" "$body" > "$file"
fi
out=$(isuzu-unity-cli call execute_code --file "$(cygpath -m "$file" 2>/dev/null || echo "$file")" "${opts[@]}" 2>&1); code=$?
printf '%s' "$out" | PYTHONUTF8=1 python -c '
import json, sys
text = sys.stdin.read()
for line in text.splitlines():
    if line.startswith("{"):
        try: print(json.dumps(json.loads(line)["returnValue"], ensure_ascii=False, indent=1)); break
        except (ValueError, KeyError): pass
else: print(text)
'
exit $code
