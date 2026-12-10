# 通过两个租户的真实请求验证组织、岗位和角色的授权边界。
"""Loopback HTTP assertions for organization, positions, member scope and menu trees."""
from test_appsettings import run_app, start_app
import json
import os
import pathlib
import socket
import subprocess
import tempfile
import time
import urllib.error

from invites import APP, DOTNET, PASSWORD, ROOT, Browser, token_of


def grant_role(owner, tenant, row, roles, department, positions=(), *, status=200):
    """更新租户成员的启用状态、部门、角色和岗位，并验证预期 HTTP 状态。

    Args:
        owner: 已登录的租户所有者客户端。
        tenant: 目标租户的标识。
        row: 要更新的成员记录标识。
        roles: 分配给成员的角色标识列表。
        department: 分配给成员的部门标识。
        positions: 要分配的岗位标识集合。
        status: 操作预期的 HTTP 响应码。

    Returns:
        成员更新接口的响应值。
    """
    return owner.send(f"/api/t/{tenant}/members/{row}", "PUT",
                      {"active": True, "department": department, "roleIds": roles,
                       "positionIds": list(positions)}, status)


def invite(owner, base, email):
    """邀请新成员并完成接受流程，建立该成员的浏览器会话。

    Args:
        owner: 已登录的租户所有者客户端。
        base: 测试服务的基础 URL。
        email: 参与测试的账号邮箱。

    Returns:
        受邀成员的浏览器客户端。
    """
    pending = token_of(owner.send("/api/t/alpha/invite", "POST", {"email": email}))
    user = Browser(base)
    user.refresh()
    user.send("/api/invite/accept", "POST", {"token": pending, "password": PASSWORD})
    user.refresh()
    return user


def run_tests(base):
    """构造多个租户成员和角色，检查组织目录的访问范围及成员授权行为。

    Args:
        base: 测试服务的基础 URL。
    """
    alpha, beta = Browser(base), Browser(base)
    alpha.owner_session("owner-alpha@example.test")
    beta.owner_session("owner-beta@example.test")
    a, b = "/api/t/alpha", "/api/t/beta"
    beta.send(a + "/directory/members", expected=404)
    beta.send(a + "/menu-tree?manage=true", expected=404)
    beta.send("/api/platform/users", expected=403)
    platform = alpha.send("/api/platform/users?q=owner-")["items"]
    assert {(x["email"], x["isPlatformAdmin"]) for x in platform} == {
        ("owner-alpha@example.test", True), ("owner-beta@example.test", False)}

    platform_menu = "/api/platform/menu-tree"
    beta.send(platform_menu + "?manage=true", expected=403)
    beta.send(platform_menu + "/new", "PUT", {"kind":"directory","label":"租户目录"}, expected=403)
    assert "users" not in {n["routeKey"] for n in beta.send(platform_menu)["items"]}
    folder = alpha.send(platform_menu + "/new", "PUT", {"kind":"directory","label":"公共目录","icon":"folder"})["id"]
    public_page = alpha.send(platform_menu + "/new", "PUT", {
        "kind":"menu", "routeKey":"profile", "routePath":"account/my-profile", "parentId":folder, "label":"我的资料"})
    public_tree = beta.send(platform_menu)["items"]
    assert any(n["parentId"] == folder and n["label"] == "我的资料" for n in public_tree)
    alpha.send(platform_menu + "/" + public_page["id"], "DELETE", expected=204)
    assert "profile" not in {n["routeKey"] for n in beta.send(platform_menu)["items"]}

    dept = alpha.send(a + "/departments", "POST", {"name": "总部门"})["id"]
    child = alpha.send(a + "/departments", "POST", {"name": "子部门", "parent": dept})["id"]
    outside = alpha.send(a + "/departments", "POST", {"name": "另一个部门"})["id"]
    foreign_dept = beta.send(b + "/departments", "POST", {"name": "另一个租户的部门"})["id"]
    org = alpha.send(a + "/org-tree")
    parent = next(d for d in org["items"] if d["id"] == dept)
    assert parent["children"][0]["id"] == child
    assert set(x["id"] for x in org["flatItems"]) == {dept, child, outside}
    alpha.send(a + "/departments/" + dept, "PUT", {"name": "总部门", "parent": child}, 400)
    alpha.send(a + "/departments/" + dept, "PUT", {"name": "总部门", "parent": foreign_dept}, 400)

    position = alpha.send(a + "/positions/new", "PUT",
                          {"name": "技术支持", "code": "SUPPORT", "description": "岗位是标签"})["id"]
    assert alpha.send(a + "/positions")["items"][0]["code"] == "support"
    b_position = beta.send(b + "/positions/new", "PUT", {"name": "另一租户岗位", "code": "foreign"})["id"]
    beta.send(b + "/positions/" + position, "DELETE", expected=404)

    actor_email = "scope.actor@example.test"
    child_email = "scope.child@example.test"
    outside_email = "scope.outside@example.test"
    actor = invite(alpha, base, actor_email)
    invite(alpha, base, child_email)
    invite(alpha, base, outside_email)
    members = {r["name"]: r["id"] for r in alpha.send(a + "/members")["items"]}
    actor.send(a + "/directory/members", expected=403)
    actor.send(a + "/positions", expected=403)

    role = alpha.send(a + "/roles", "POST", {
        "name": "子部门成员查看", "grants": ["directory:read", "config:read"], "dataScope": "subtree"
    })["id"]
    unrelated = alpha.send(a + "/roles", "POST", {
        "name": "只管理岗位", "grants": ["positions:read"], "dataScope": "all"
    })["id"]
    alpha.send(a + "/roles", "POST", {
        "name": "越界自定义部门", "grants": ["directory:read"], "dataScope": "custom", "dataDepartmentIds": [foreign_dept]
    }, 400)
    custom = alpha.send(a + "/roles", "POST", {
        "name": "查看另外租户内部门", "grants": ["directory:read"], "dataScope": "custom", "dataDepartmentIds": [outside]
    })["id"]
    grant_role(alpha, "alpha", members[actor_email], [role, unrelated], dept, [b_position], status=400)
    grant_role(alpha, "alpha", members[actor_email], [role, unrelated], dept, [position])
    grant_role(alpha, "alpha", members[child_email], [], child)
    grant_role(alpha, "alpha", members[outside_email], [], outside)
    member_view = next(r for r in alpha.send(a + "/members")["items"] if r["id"] == members[actor_email])
    assert [item["id"] for item in member_view["positions"]] == [position]
    alpha.send(a + "/positions/" + position, "DELETE", expected=409)
    assert set(alpha.send(a + "/context")["additionalPages"]) == {"templates", "localization", "transfers", "permissions"}
    assert set(actor.send(a + "/context")["additionalPages"]) == {"templates", "localization", "transfers"}
    actor.send(a + "/positions")
    actor.send(a + "/positions/new", "PUT", {"name": "不可越权新增", "code": "no"}, 403)
    actor.send(a + "/members", expected=403)
    actor.send(a + "/org-tree", expected=403)

    def names(client, query=""):
        """使用指定成员会话查询组织目录，收集当前查询所见成员的邮箱。

        Args:
            client: 携带当前用户 Cookie 的测试客户端。
            query: 附在成员目录路径后的查询串，包括问号。

        Returns:
            成员邮箱集合。
        """
        return {r["email"] for r in client.send(a + "/directory/members" + query)["items"]}

    assert names(actor) == {actor_email, child_email}
    assert names(actor, "?department=" + outside) == set()
    assert names(actor, "?q=CHILD") == {child_email}
    grant_role(alpha, "alpha", members[actor_email], [role, unrelated, custom], dept, [position])
    assert names(actor) == {actor_email, child_email, outside_email}
    alpha.send(a + "/roles/" + role, "PUT", {
        "name": "改成只看本人", "grants": ["directory:read", "config:read"], "dataScope": "own"
    })
    assert names(actor) == {actor_email, outside_email}
    role_change = next(r for r in alpha.send(a + "/audit/events?action=roles.update")["items"] if r["target"] == role)
    assert json.loads(role_change["before"])["dataScope"] == "subtree"
    assert json.loads(role_change["after"])["dataScope"] == "own"
    grant_role(alpha, "alpha", members[actor_email], [role, unrelated], dept)
    assert names(actor) == {actor_email}
    alpha.send(a + "/positions/" + position, "DELETE", expected=204)

    menu = a + "/menu-tree"
    directory = alpha.send(menu + "/new", "PUT", {"kind": "directory", "label": "系统工具"})["id"]
    config_node = next(n["id"] for n in alpha.send(menu + "?manage=true")["items"] if n["kind"] == "menu" and n["routeKey"] == "config")
    leaf = alpha.send(menu + "/" + config_node, "PUT", {
        "kind": "menu", "label": "租户配置", "parentId": directory, "routeKey": "config", "order": 10
    })["id"]
    button = alpha.send(menu + "/new", "PUT", {
        "kind": "button", "label": "写配置", "parentId": leaf, "permission": "config:write"
    })["id"]
    for payload in [
        {"kind": "menu", "label": "禁止外部路由", "routeKey": "https://example.test"},
        {"kind": "button", "label": "不是父模块权限", "parentId": leaf, "permission": "roles:write"},
        {"kind": "directory", "label": "非法父节点", "parentId": leaf},
        {"kind": "menu", "label": "保留管理入口", "parentId": directory, "routeKey": "menus"}
    ]:
        alpha.send(menu + "/new", "PUT", payload, 400)
    actor.send(menu + "?manage=true", expected=403)
    actor.send(menu + "/new", "PUT", {"kind": "directory", "label": "禁止新增"}, 403)
    beta.send(b + "/menu-tree/" + leaf, "DELETE", expected=404)
    managed = alpha.send(menu + "?manage=true")["items"]
    assert {directory, leaf, button} <= {n["id"] for n in managed}
    alias_payload = {"kind": "menu", "label": "配置快捷入口", "componentKey": "config", "routePath": "tools/config", "roleIds": [role]}
    alias = alpha.send(menu + "/new", "PUT", alias_payload)
    assert (alias["componentKey"], alias["routePath"], alias["version"]) == ("config", "tools/config", 1)
    alpha.send(menu + "/new", "PUT", alias_payload, 409)
    for invalid in ("/tools/config", "tools//config", "tools/../config", "tools%2Fconfig", "tools?config", "menus"):
        alpha.send(menu + "/new", "PUT", {**alias_payload, "routePath": invalid}, 400)
    alias_url = menu + "/" + alias["id"]
    hidden = alpha.send(alias_url, "PUT", {**alias_payload, "expectedVersion": 1, "visible": False})
    assert hidden["version"] == 2
    alpha.send(alias_url, "PUT", {**alias_payload, "expectedVersion": 1}, 409)
    alpha.send(alias_url + "?expectedVersion=1", "DELETE", expected=409)
    views = actor.send(menu)
    assert alias["id"] not in {n["id"] for n in views["items"]}
    assert alias["id"] in {n["id"] for n in views["accessibleItems"]}
    alpha.send(alias_url, "PUT", {**alias_payload, "expectedVersion": 2, "enabled": False})
    assert alias["id"] not in {n["id"] for n in actor.send(menu)["accessibleItems"]}
    alpha.send(alias_url + "?expectedVersion=3", "DELETE", expected=204)
    effective = {n["id"] for n in actor.send(menu)["items"]}
    assert {directory, leaf} <= effective and button not in effective
    alpha.send(menu + "/" + directory, "DELETE", expected=409)
    alpha.send(menu + "/" + directory, "PUT", {"kind": "directory", "label": "隐藏系统工具", "visible": False})
    assert leaf not in {n["id"] for n in actor.send(menu)["items"]}
    actor.send(a + "/config")
    actor.send(a + "/config", "POST", {"name": "禁止修改", "value": "true"}, 403)
    actual_preview = alpha.send(a + "/permissions/" + members[actor_email])["modules"]
    owner_preview = alpha.send(a + "/permissions/" + members["owner-alpha@example.test"])
    owner_writes = {row["key"]:row["write"] for row in owner_preview["modules"]}
    assert owner_writes["files"] and owner_writes["announcements"] and not owner_writes["audit"]
    assert owner_writes["files"] == owner_preview["dataScopes"]["files"]["write"]["allowed"]
    assert not any(row["write"] for row in actual_preview if row["key"] in ("files","announcements"))
    assert not next(n for n in actual_preview if n["key"] == "config")["menuVisible"]
    alpha.send(menu + "/" + button, "DELETE", expected=204)
    for child_node in alpha.send(menu + "?manage=true")["items"]:
        if child_node["parentId"] == leaf:
            alpha.send(menu + "/" + child_node["id"], "DELETE", expected=204)
    alpha.send(menu + "/" + leaf, "DELETE", expected=204)
    assert "config" not in {n["routeKey"] for n in alpha.send(menu + "?manage=true")["items"]}
    assert "config" in {n["routeKey"] for n in beta.send(b + "/menu-tree?manage=true")["items"]}
    page = {"kind": "menu", "label": "字典录入", "componentKey": "dictionary", "routePath": "tools/entries"}
    alpha.send(menu + "/new", "PUT", {**page, "newActions": [{"key": "create"}, {"key": "invalid"}]}, 400)
    assert page["routePath"] not in {n.get("routePath") for n in alpha.send(menu + "?manage=true")["items"]}
    saved = alpha.send(menu + "/new", "PUT", {**page, "roleIds": [role],
        "newActions": [{"key": "create", "roleIds": [role]}, {"key": "edit"}]})
    catalog = alpha.send(menu + "?manage=true")["items"]
    actions = {n["actionKey"]: n for n in catalog if n["parentId"] == saved["id"]}
    assert actions["create"]["roleIds"] == [role] and actions["edit"]["roleIds"] == []
    actor_items = {n["id"] for n in actor.send(menu)["accessibleItems"]}
    assert {saved["id"], actions["create"]["id"]} <= actor_items and actions["edit"]["id"] not in actor_items
    created = actor.send(a + "/dictionary", "POST", {"name": "entry", "group": "example", "label": "字典"})
    actor.send(a + "/dictionary/" + created["id"], "PUT", {"name": "禁止编辑", "value": "changed"}, 403)
    alpha.send(menu + "/" + actions["create"]["id"], "PUT", {**actions["create"], "roleIds": [],
        "expectedVersion": actions["create"]["version"]})
    actor.send(a + "/dictionary", "POST", {"name": "已撤销录入", "label": "字典", "value": "entry"}, 403)
    print("PASS: tenant/platform split, org hierarchy, position labels, scoped member SQL, role audit, menu/button grants and cross-tenant denial")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as d:
        folder = pathlib.Path(d)
        env = { "ASPNETCORE_ENVIRONMENT": "Development",
               "Console__Db": str(folder / "db.sqlite3"), "Console__KeyDirectory": str(folder / "keys"),
               "Console__JobsEnabled": "false"}
        env.pop("ConnectionStrings__Postgres", None)
        for tenant in ("alpha", "beta"):
            run_app([DOTNET, str(APP), "bootstrap", tenant, tenant, f"owner-{tenant}@example.test"],
                           cwd=ROOT, env=env, input=PASSWORD + "\n", text=True, check=True)
        run_app([DOTNET, str(APP), "platform-admin", "owner-alpha@example.test"],
                       cwd=ROOT, env=env, check=True)
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            url = "http://127.0.0.1:" + str(sock.getsockname()[1])
        with open(folder / "log", "w+") as log, start_app([DOTNET, str(APP)], cwd=ROOT,
                env={**env, "ASPNETCORE_URLS": url}, stdout=log, stderr=log) as server:
            try:
                for _ in range(80):
                    try:
                        if Browser(url).send("/healthz")["status"] == "ok":
                            break
                    except (OSError, AssertionError, urllib.error.URLError):
                        time.sleep(.1)
                else:
                    raise RuntimeError("server failed to start")
                run_tests(url)
            except BaseException:
                log.seek(0)
                print(log.read()[-7000:])
                raise
            finally:
                server.terminate()
                try:
                    server.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    server.kill()
                    server.wait()
