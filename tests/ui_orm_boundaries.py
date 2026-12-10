# 扫描业务层的数据库访问与前端控件使用，检查是否绕过项目已有边界。
"""Prevent custom application controls or SQL strings from creeping back into business layers."""
from pathlib import Path
import re

ROOT=Path(__file__).resolve().parents[1]
fail=[]
native_controls=re.compile(r"<(?:button|input|select|textarea|label|details|summary|table|tr|th|td)\b")
for file in sorted((ROOT/"Web/src").rglob("*.tsx")):
    if "ui" in file.parts:
        continue
    for hit in native_controls.finditer(file.read_text()):
        fail.append(f"{file.relative_to(ROOT)}: native application control {hit.group()}")
# Legacy DDL is deliberately limited to Init/CreateIndexes. Report DML at the call site, not the ORM-generated SQL.
dml=re.compile(r'\b(?:Rows|Run)\s*\([^"]{0,140}("(?:\x22\x22)?\s*(?:SELECT|INSERT|UPDATE|DELETE|WITH)\b)',re.I)
for area in ("Modules","Hosting"):
    for file in sorted((ROOT/"Server"/area).rglob("*.cs")):
        if any(p in ("bin", "obj") for p in file.parts):
            continue
        source=file.read_text()
        for hit in dml.finditer(source):
            fail.append(f"{file.relative_to(ROOT)}:{source.count(chr(10),0,hit.start())+1} direct runtime SQL")
        for hit in re.finditer(r'\.Ado\.(?:SqlQuery(?:Async)?|SqlQuerySingle(?:Async)?|ExecuteCommand|GetScalar)\s*\(',source):
            fail.append(f"{file.relative_to(ROOT)}:{source.count(chr(10),0,hit.start())+1} ORM bypass")
if fail:
    raise SystemExit("\n".join(fail))
print("PASS: application controls are component-based; no direct raw SQL calls in business layers.")
