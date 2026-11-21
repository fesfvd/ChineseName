#!/usr/bin/env bash
# 长局采样循环：每 300 秒采一次快照 + 刷新汇总。只读取证。
# 会话内后台运行；会话结束进程随之终止。
cd "$(dirname "$0")/../.." || exit 1
while true; do
  python Tools/scripts/longrun-sample.py save2 >> _tmp/longrun/tick.log 2>&1
  python Tools/scripts/longrun-report.py --out _tmp/longrun >> _tmp/longrun/tick.log 2>&1
  sleep 300
done
