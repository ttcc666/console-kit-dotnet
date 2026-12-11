"""验证带有自定义菜单、已删除入口及既有角色的 v34 数据库升级。"""
import json
from contextlib import closing
import os
from pathlib import Path
import secrets
import sqlite3
import subprocess
import tempfile

from migrations import cfg_for, invoke, plan


def verify_upgrade(folder, execute, read, cascade=False):
    invoke(folder, "schema-apply")
    invoke(folder, "bootstrap", "alpha", "Alpha", "owner@example.test", stdin="Migration-Pass!23\n")
    post_v34 = [m for m in plan(folder)["migrations"] if m["version"] >= 35]
    tables = [t for m in reversed(post_v34) for t in reversed(m["targetTables"])]
    suffix = " CASCADE" if cascade else ""
    drops = "\n        ".join(f"DROP TABLE IF EXISTS {t}{suffix};" for t in tables)
    # Each caller owns a newly created test database. Restore its menu tables
    # to the v34 layout while retaining the actual earlier schema and ledger.
    execute(f"""
        {drops}
        DELETE FROM consolekit_schema_history WHERE version >= 35;
        DELETE FROM menu_nodes WHERE kind='button';
        UPDATE menu_nodes SET label='Custom config', label_key=NULL, visible=0, sort_order=789
          WHERE t='alpha' AND route_key='config';
        DELETE FROM menu_nodes WHERE t='alpha' AND route_key='dictionary';
        INSERT INTO roles(t,id,name,grants) VALUES ('alpha','123456789','Legacy reader','["config:read"]');
    """)
    select_menu = "SELECT id, parent_id, label, visible, sort_order FROM menu_nodes WHERE t='alpha' AND kind='menu' AND route_key='config'"
    before = read(select_menu)
    assert len(before) == 1 and before[0][2:] == ["Custom config", "0", "789"]
    assert plan(folder)["pending"] == len(post_v34)
    invoke(folder, "schema-apply")
    assert read(select_menu) == before
    assert not read("SELECT id FROM menu_nodes WHERE t='alpha' AND route_key='dictionary'")
    assert read("SELECT state FROM menu_template_bindings WHERE scope='alpha' AND local_id='" + before[0][0] + "'") == [["overridden"]]
    assert read("SELECT b.state FROM menu_template_bindings b JOIN menu_template_nodes n ON n.id=b.template_id WHERE b.scope='alpha' AND n.kind='menu' AND n.route_key='dictionary'") == [["deleted"]]
    selected = read("SELECT node_id FROM role_menu_nodes WHERE t='alpha' AND r='123456789' ORDER BY node_id")
    assert [before[0][0]] in selected
    residual = json.loads(read("SELECT grants FROM roles WHERE t='alpha' AND id='123456789'")[0][0])
    assert all(":write" not in grant for grant in residual)
    # Simulate the process exiting after the backfill commits and before the
    # migration runner records the completed version.
    execute("DELETE FROM consolekit_schema_history WHERE version >= 36")
    invoke(folder, "schema-apply")
    assert plan(folder)["pending"] == 0 and read(select_menu) == before
    assert read("SELECT node_id FROM role_menu_nodes WHERE t='alpha' AND r='123456789' ORDER BY node_id") == selected


def sqlite_upgrade(folder):
    cfg_for(folder)
    with closing(sqlite3.connect(folder / "source.sqlite3")) as db:
        verify_upgrade(folder, db.executescript, lambda sql: [
            [str(value) for value in row] for row in db.execute(sql)
        ])
    print("PASS SQLite v34 menu and role upgrade")


def postgres_upgrade(folder, connection):
    if os.environ.get("CONSOLEKIT_TEST_ALLOW_DATABASE_CREATION") != "1":
        raise ValueError("Enable creation of an isolated regression database.")
    database = "consolekit_menu_" + secrets.token_hex(8)
    subprocess.run(["createdb", "--no-password", database], check=True)
    try:
        cfg_for(folder, connection.rstrip(";") + ";Database=" + database)
        command = ["psql", "--no-password", "-XAt", "-F", "\t", "-v", "ON_ERROR_STOP=1", "-d", database, "-c"]

        def query(sql):
            return subprocess.run(command + [sql], capture_output=True, check=True, text=True).stdout.splitlines()

        verify_upgrade(folder, query, lambda sql: [line.split("\t") for line in query(sql)], cascade=True)
    finally:
        subprocess.run(["dropdb", "--no-password", database], check=True)
    print("PASS PostgreSQL v34 menu and role upgrade")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as work:
        sqlite_upgrade(Path(work))
        if source := os.environ.get("CONSOLEKIT_TEST_POSTGRES"):
            postgres_upgrade(Path(work), source)
