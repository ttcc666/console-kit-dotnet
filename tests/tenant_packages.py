# 验证租户套餐在入驻、直接创建、变更套餐时与绑定关系、菜单树及接口权限的联动。
"""End-to-end verification of tenant package selection, binding, and menu/API enforcement."""
import json
import pathlib
import shutil
import socket
import subprocess
import tempfile
import time
import urllib.error

from invites import APP, DOTNET, PASSWORD, ROOT, Browser, token_of
from tenant_lifecycle import mfa


def verify(base):
    """覆盖禁用套餐拦截、入驻/直接创建自动绑定套餐、菜单与按钮/API上限裁剪、切换套餐即时生效。"""
    platform = Browser(base)
    platform.owner_session("platform@example.test")
    existing = Browser(base)
    existing.owner_session("existing@example.test")

    template = platform.send("/api/platform/tenant-menu-template")["items"]
    by_key = {n["componentKey"]: n for n in template if n["kind"] == "menu" and n.get("componentKey")}
    buttons = [n for n in template if n["kind"] == "button"]

    # 选取 overview、menus、roles、members、dictionary（仅保留 dictionary 的 create 按钮），排除 jobs。
    selected_menus = [by_key[k]["id"] for k in ("overview", "menus", "roles", "members", "dictionary")]
    dict_create_btn = next(
        b["id"] for b in buttons if b["parentId"] == by_key["dictionary"]["id"] and b["actionKey"] == "create"
    )
    selected_ids = selected_menus + [dict_create_btn]

    pkg_id = platform.send(
        "/api/platform/tenant-packages",
        "POST",
        {
            "code": "001",
            "name": "测试租户套餐",
            "description": "仅含数据字典新增",
            "maxMembers": 3,
            "menuNodeIds": selected_ids,
            "enabled": True,
        },
        201,
    )["id"]
    platform.send(
        "/api/platform/tenant-packages",
        "POST",
        {
            "code": "disabled_pkg",
            "name": "停用套餐",
            "maxMembers": 2,
            "menuNodeIds": selected_menus,
            "enabled": False,
        },
        201,
    )

    # 1. 停用套餐不能用于发起入驻或直接创建
    platform.send(
        "/api/platform/tenants/onboarding",
        "POST",
        {"slug": "badpkg1", "name": "Bad1", "ownerEmail": "bad1@example.test", "plan": "disabled_pkg"},
        400,
    )
    platform.send(
        "/api/platform/tenants",
        "POST",
        {"slug": "badpkg2", "name": "Bad2", "ownerEmail": "existing@example.test", "plan": "disabled_pkg"},
        400,
    )

    # 2. 通过发起入驻选择套餐 001（不传 maxMembers 时自动继承套餐成员上限 3）
    created = platform.send(
        "/api/platform/tenants/onboarding",
        "POST",
        {"slug": "pkgtenant1", "name": "套餐入驻企业", "ownerEmail": "owner1@example.test", "plan": "001"},
        201,
    )
    token = token_of(created)
    owner1 = Browser(base)
    owner1.refresh()
    owner1.send("/api/tenant-onboarding/claim", "POST", {"token": token, "password": PASSWORD})
    owner1.refresh()
    mfa(owner1)
    owner1.send("/api/tenant-onboarding/complete", "POST", {"token": token})

    lifecycle1 = platform.send("/api/platform/tenants/pkgtenant1/lifecycle")
    assert lifecycle1["plan"] == "001" and lifecycle1["maxMembers"] == 3, lifecycle1
    pkgs = platform.send("/api/platform/tenant-packages")["items"]
    pkg001 = next(p for p in pkgs if p["id"] == pkg_id)
    assert "pkgtenant1" in pkg001["tenantIds"], pkg001

    # 3. 验证套餐菜单裁剪与操作权限上限（即便是租户所有者也受套餐上限约束）
    t1 = "/api/t/pkgtenant1"
    tree1 = owner1.send(t1 + "/menu-tree")
    menu_keys = {n["componentKey"] for n in tree1["accessibleItems"] if n["kind"] == "menu"}
    assert "dictionary" in menu_keys and "jobs" not in menu_keys, menu_keys

    manage1 = owner1.send(t1 + "/menu-tree?manage=true")
    managed_keys = {n["componentKey"] for n in manage1["items"] if n["kind"] == "menu"}
    assert "jobs" not in managed_keys
    assert "jobs" not in {r["key"] for r in manage1["routes"]}
    dict_menu_local = next(n["id"] for n in manage1["items"] if n["kind"] == "menu" and n["componentKey"] == "dictionary")
    dict_buttons_local = {n["actionKey"] for n in manage1["items"] if n["kind"] == "button" and n["parentId"] == dict_menu_local}
    assert dict_buttons_local == {"create"}, dict_buttons_local

    ctx1 = owner1.send(t1 + "/context")
    assert "jobs" not in {m["key"] for m in ctx1["modules"]}, ctx1["modules"]

    # 允许的字典查询与新增放行，未勾选的字典编辑按钮与定时任务模块被拦截
    owner1.send(t1 + "/dictionary")
    dict_id = owner1.send(t1 + "/dictionary", "POST", {"name": "k1", "group": "states", "label": "选项一", "active": True})["id"]
    owner1.send(t1 + "/dictionary/" + dict_id, "PUT", {"name": "k1", "group": "states", "label": "选项二", "active": True, "editVersion": 1}, 403)
    owner1.send(t1 + "/jobs", expected=403)
    owner1.send(t1 + "/menu-tree/new", "PUT", {"kind": "menu", "componentKey": "jobs", "routePath": "custom-jobs", "label": "绕过任务"}, 403)

    # 4. 通过直接创建选择套餐 001，并切换为 standard 验证即时解绑放开
    platform.send(
        "/api/platform/tenants",
        "POST",
        {"slug": "pkgtenant2", "name": "套餐直建企业", "ownerEmail": "existing@example.test", "plan": "001"},
        201,
    )
    lifecycle2 = platform.send("/api/platform/tenants/pkgtenant2/lifecycle")
    assert lifecycle2["plan"] == "001" and lifecycle2["maxMembers"] == 3, lifecycle2
    existing.send("/api/t/pkgtenant2/jobs", expected=403)

    platform.send("/api/platform/tenants/pkgtenant2/plan", "PUT", {"plan": "standard", "maxMembers": None, "expiresAt": None})
    existing.send("/api/t/pkgtenant2/jobs", expected=200)
    pkgs_after = platform.send("/api/platform/tenant-packages")["items"]
    pkg001_after = next(p for p in pkgs_after if p["id"] == pkg_id)
    assert "pkgtenant2" not in pkg001_after["tenantIds"], pkg001_after

    # 5. 验证编辑套餐时的成员上限同步策略：未勾选同步时保留租户原值，勾选同步时统一推送到已绑定租户
    platform.send(
        "/api/platform/tenant-packages/" + pkg_id,
        "PUT",
        {"code": "001", "name": "测试租户套餐", "maxMembers": 5, "menuNodeIds": selected_ids, "enabled": True},
        204,
    )
    assert platform.send("/api/platform/tenants/pkgtenant1/lifecycle")["maxMembers"] == 3
    platform.send(
        "/api/platform/tenant-packages/" + pkg_id,
        "PUT",
        {
            "code": "001v2",
            "name": "测试租户套餐",
            "maxMembers": 6,
            "menuNodeIds": selected_ids,
            "enabled": True,
            "syncBoundMaxMembers": True,
        },
        204,
    )
    synced = platform.send("/api/platform/tenants/pkgtenant1/lifecycle")
    assert synced["plan"] == "001v2" and synced["maxMembers"] == 6, synced

    # 验证轻量全量拉取接口返回启用套餐与全部租户
    all_enabled_pkgs = platform.send("/api/platform/tenant-packages/all?enabledOnly=true")["items"]
    assert [p["code"] for p in all_enabled_pkgs] == ["001v2"], all_enabled_pkgs
    all_tenants = platform.send("/api/platform/tenants/all")["items"]
    assert {"pkgtenant1", "pkgtenant2"} <= {t["id"] for t in all_tenants}, all_tenants

    print("PASS: tenant package selection, binding, menu/API ceiling enforcement, and plan switching")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as directory:
        work = pathlib.Path(directory)
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            base = "http://127.0.0.1:" + str(listener.getsockname()[1])
        shutil.copyfile(ROOT / "appsettings.json", work / "appsettings.json")
        (work / "wwwroot").mkdir()
        (work / "appsettings.Local.json").write_text(
            json.dumps(
                {
                    "Hosting": {"Environment": "Development"},
                    "Kestrel": {"Endpoints": {"Http": {"Url": base}}},
                    "Console": {"Db": str(work / "data.sqlite3"), "KeyDirectory": str(work / "keys"), "JobsEnabled": False},
                }
            ),
            encoding="utf-8",
        )
        for slug, email in (("platform", "platform@example.test"), ("existing", "existing@example.test")):
            subprocess.run(
                [DOTNET, str(APP), "bootstrap", slug, slug, email],
                cwd=work,
                input=PASSWORD + "\n",
                text=True,
                check=True,
            )
        subprocess.run([DOTNET, str(APP), "platform-admin", "platform@example.test"], cwd=work, check=True)
        with open(work / "log", "w+") as log, subprocess.Popen([DOTNET, str(APP)], cwd=work, stdout=log, stderr=log) as server:
            try:
                for _ in range(100):
                    try:
                        if Browser(base).send("/healthz")["status"] == "ok":
                            break
                    except (OSError, AssertionError, urllib.error.URLError):
                        time.sleep(0.1)
                else:
                    raise RuntimeError("server failed to start")
                verify(base)
            except BaseException:
                log.seek(0)
                print(log.read()[-6000:])
                raise
            finally:
                server.terminate()
                try:
                    server.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    server.kill()
                    server.wait()
