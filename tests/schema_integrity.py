# 主动改变夹具中的数据库结构，验证完整性检查能够识别漂移。
"""Local, disposable test fixtures only: read-only refusal on constraint/index drift."""
import hashlib
from contextlib import closing
import os
import pathlib
import secrets
import sqlite3
import subprocess
import tempfile

import migrations as db


def digest(file):
    """读取完整文件并计算 SHA-256，用于比较拒绝操作前后的内容。

    Args:
        file: 待读取的文件路径。

    Returns:
        十六进制摘要字符串。
    """
    return hashlib.sha256(file.read_bytes()).hexdigest()


def refuse(cwd, expected, unchanged):
    """在指定工作目录触发维护操作，断言命令拒绝执行且快照保持一致。

    Args:
        cwd: 含有测试配置的工作目录。
        expected: 拒绝执行时诊断输出应包含的文字。
        unchanged: 获取当前数据或结构快照的无参函数。

    Raises:
        AssertionError: 命令未拒绝操作、诊断不符或执行后快照发生变化。
    """
    before = unchanged()
    p = db.plan(cwd, code=2)
    assert not p["safeToApply"] and p["pending"] == 0, p
    assert any(expected in e for e in p["errors"]), p
    applied = db.invoke(cwd, "schema-apply", code=2)
    assert expected in applied.stderr and "Applied migration" not in applied.stdout, applied
    startup = db.invoke(cwd, code=2)
    assert expected in startup.stderr, startup
    assert unchanged() == before, f"Inspection or refusal modified database: {expected}"


def sqlite_suite(root):
    """构造多种 SQLite 结构异常，检查维护命令诊断以及拒绝后的文件完整性。

    Args:
        root: 创建本次测试数据的工作目录。
    """
    clean = root / "clean"
    clean.mkdir()
    db.cfg_for(clean)
    db.invoke(clean, "schema-apply")
    db.invoke(clean, "bootstrap", "alpha", "Alpha", "owner@example.test", stdin="Fixture-Only!23587\n")
    assert db.plan(clean)["safeToApply"]

    def fixture(label):
        """为单项结构完整性场景创建独立的 SQLite 配置和数据文件。

        Args:
            label: 标识当前数据库变体的目录名。

        Returns:
            测试工作目录与源数据库文件路径。
        """
        cwd = root / label
        cwd.mkdir()
        db.cfg_for(cwd)
        with closing(sqlite3.connect(clean / "source.sqlite3")) as src, closing(sqlite3.connect(cwd / "source.sqlite3")) as dest:
            src.backup(dest)
        return cwd, cwd / "source.sqlite3"

    for label, sql, expected in [
        ("missing-index", "DROP INDEX delivery_dispatch_due", "mismatched index delivery_dispatch_due"),
        ("index-order", "DROP INDEX auth_sessions_account; CREATE INDEX auth_sessions_account ON auth_sessions(version,u,expires_at,last_seen_at)", "mismatched index auth_sessions_account"),
        ("index-sort", "DROP INDEX job_runs_history; CREATE INDEX job_runs_history ON job_runs(t,job,created,id)", "mismatched index job_runs_history"),
        ("partial-predicate", "DROP INDEX menu_nodes_one_route; CREATE UNIQUE INDEX menu_nodes_one_route ON menu_nodes(t,route_key) WHERE kind='menu' AND visible=1", "mismatched index menu_nodes_one_route"),
        ("weakened-unique-index", "DROP INDEX delivery_request_key; CREATE INDEX delivery_request_key ON delivery_batches(tenant,submission_key)", "mismatched index delivery_request_key"),
    ]:
        cwd, f = fixture(label)
        with closing(sqlite3.connect(f)) as c, c:
            c.executescript(sql)
        refuse(cwd, expected, lambda: digest(f))

    for label, table, needle, replacement, expected in [
        ("foreign-key", "member_roles", "REFERENCES roles(t,id) ON DELETE CASCADE", "REFERENCES roles(t,id) ON DELETE RESTRICT", "foreign key on member_roles(t,r)"),
        ("default", "platform_tenants", "DEFAULT 1", "DEFAULT 0", "default on platform_tenants.enabled"),
    ]:
        cwd, f = fixture(label)
        # Edit the DDL stored in this disposable copy only. Reopening sees
        # intact rows/keys/columns with a single relational rule changed.
        with closing(sqlite3.connect(f)) as c, c:
            schema, = c.execute("SELECT sql FROM sqlite_master WHERE name=?", (table,)).fetchone()
            assert needle in schema
            c.execute("PRAGMA writable_schema=ON")
            c.execute("UPDATE sqlite_master SET sql=? WHERE type='table' AND name=?", (schema.replace(needle,replacement),table))
            c.execute("PRAGMA writable_schema=OFF")
        refuse(cwd, expected, lambda: digest(f))
    print("PASS SQLite: missing index, changed order/sort/filter/uniqueness, foreign key and default; unchanged files on refusal.")


def postgres_suite(root):
    """在配置了测试连接时制造 PostgreSQL 结构异常，并比较拒绝操作前后的快照。

    Args:
        root: 创建本次测试数据的工作目录。
    """
    if not db.POSTGRES:
        return
    assert os.environ.get("CONSOLEKIT_TEST_ALLOW_DATABASE_CREATION") == "1"
    name = "consolekit_integrity_" + secrets.token_hex(6)
    subprocess.run(["createdb", "--no-password", "--maintenance-db=postgres", name], check=True)
    env = {**os.environ, "PGDATABASE": name}
    def run(sql):
        """使用 psql 在测试库执行 SQL，配置遇错立即退出。

        Args:
            sql: 交由 psql 执行的查询或修改语句。

        Returns:
            psql 输出的文本。
        """
        return subprocess.run(["psql", "--no-password", "-XAtq", "-v", "ON_ERROR_STOP=1", "-c", sql],
                              text=True,capture_output=True,env=env,check=True).stdout
    def snapshot():
        """查询迁移历史与数据库结构，生成可在命令执行前后比较的快照。

        Returns:
            查询结果文本。
        """
        return run("""
            SELECT string_agg(version||':'||checksum||':'||applied_at,',' ORDER BY version) FROM consolekit_schema_history;
            SELECT relname||':'||pg_get_indexdef(oid) FROM pg_class WHERE relkind='i' AND relnamespace=current_schema()::regnamespace ORDER BY relname;
            SELECT conname||':'||pg_get_constraintdef(oid) FROM pg_constraint WHERE connamespace=current_schema()::regnamespace ORDER BY conname;
            SELECT table_name||':'||column_name||':'||column_default FROM information_schema.columns
                WHERE table_schema=current_schema() AND column_default IS NOT NULL ORDER BY 1;
            SELECT id||':'||email FROM accounts ORDER BY id;
        """)
    try:
        root.mkdir()
        db.cfg_for(root, db.POSTGRES.rstrip(";")+";Database="+name)
        db.invoke(root, "schema-apply")
        db.invoke(root, "bootstrap", "alpha", "Alpha", "owner@example.test", stdin="Fixture-Only!23587\n")
        assert db.plan(root)["safeToApply"]
        for damage, repair, expect in [
            ("ALTER TABLE member_roles DROP CONSTRAINT member_roles_t_r_fkey",
             "ALTER TABLE member_roles ADD CONSTRAINT member_roles_t_r_fkey FOREIGN KEY(t,r) REFERENCES roles(t,id) ON DELETE CASCADE",
             "foreign key on member_roles(t,r)"),
            ("ALTER TABLE members ALTER COLUMN active SET DEFAULT 0",
             "ALTER TABLE members ALTER COLUMN active SET DEFAULT 1", "default on members.active"),
            ("ALTER TABLE positions DROP CONSTRAINT positions_t_code_key",
             "ALTER TABLE positions ADD CONSTRAINT positions_t_code_key UNIQUE(t,code)", "unique key on positions(t,code)"),
            ("DROP INDEX accounts_email_casefold; CREATE UNIQUE INDEX accounts_email_casefold ON accounts(upper(email))",
             "DROP INDEX accounts_email_casefold; CREATE UNIQUE INDEX accounts_email_casefold ON accounts(lower(email))",
             "mismatched index accounts_email_casefold"),
            ("DROP INDEX menu_nodes_one_route; CREATE UNIQUE INDEX menu_nodes_one_route ON menu_nodes(t,route_key) WHERE kind='menu' AND visible=1",
             "DROP INDEX menu_nodes_one_route; CREATE UNIQUE INDEX menu_nodes_one_route ON menu_nodes(t,route_key) WHERE kind='menu'",
             "mismatched index menu_nodes_one_route"),
        ]:
            run(damage)
            refuse(root, expect, snapshot)
            run(repair)
            assert db.plan(root)["safeToApply"]
        print("PASS PostgreSQL: missing FK/unique, changed default/expression/predicate; unchanged schema, ledger and data on refusal.")
    finally:
        subprocess.run(["dropdb", "--no-password", "--maintenance-db=postgres", "--if-exists", name], check=True)


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as d:
        temp = pathlib.Path(d)
        sqlite_suite(temp)
        postgres_suite(temp / "postgres")
