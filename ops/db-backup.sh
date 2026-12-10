#!/usr/bin/env bash
# 将调用方参数原样交给 PostgreSQL 备份命令，并沿用其退出状态。
set -euo pipefail
exec python3 "$(dirname "$0")/postgres.py" backup "$@"
