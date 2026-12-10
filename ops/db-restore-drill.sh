#!/usr/bin/env bash
# 将恢复演练交给与备份共用的 Python 入口，使两者读取同一套配置。
set -euo pipefail
exec python3 "$(dirname "$0")/postgres.py" restore-drill "$@"
