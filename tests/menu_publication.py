# 通过公开 HTTP 入口验证模板发布、租户覆盖和失效预览。
import api_contract
from invites import Browser


def verify(url):
    admin, other = Browser(url), Browser(url)
    admin.owner_session("owner@example.test")
    other.owner_session("other@example.test")
    draft = "/api/platform/tenant-menu-template"
    alpha = "/api/t/alpha/menu-tree"
    beta = "/api/t/beta/menu-tree"
    other.send(draft, expected=403)

    def items(browser, endpoint):
        return browser.send(endpoint + "?manage=true")["items"]

    def matching(browser, endpoint, path):
        return next(row for row in items(browser, endpoint) if row.get("routePath") == path)

    def edit(browser, endpoint, node, **values):
        return browser.send(endpoint + "/" + node["id"], "PUT", {
            **node, "roleIds": None, "expectedVersion": node["version"], **values,
        })

    def publish():
        preview = admin.send(draft + "/preview")
        assert all(not t["conflicts"] for t in preview["tenants"]), preview
        return admin.send(draft + "/publish", "POST", {"version": preview["version"]})

    original = matching(admin, draft, "dictionary")
    beta_node = matching(other, beta, "dictionary")
    edit(other, beta, beta_node, label="本租户字典")
    stale = admin.send(draft + "/preview")
    edit(admin, draft, original, label="统一字典")
    admin.send(draft + "/publish", "POST", {"version": stale["version"]}, expected=409)
    alias = admin.send(draft + "/new", "PUT", {
        "kind": "menu", "label": "参考字典", "componentKey": "dictionary",
        "routePath": "data/reference", "visible": False, "enabled": True,
    })
    assert all(r.get("routePath") != "data/reference" for r in items(admin, alpha))
    publish()
    assert matching(admin, alpha, "dictionary")["label"] == "统一字典"
    assert matching(other, beta, "dictionary")["label"] == "本租户字典"
    tree = admin.send(alpha)
    assert not any(r.get("routePath") == "data/reference" for r in tree["items"])
    assert any(r.get("routePath") == "data/reference" for r in tree["accessibleItems"])
    beta_alias = matching(other, beta, "data/reference")
    other.send(beta + "/" + beta_alias["id"] + "?expectedVersion=" + str(beta_alias["version"]), "DELETE", expected=204)
    edit(admin, draft, alias, enabled=False)
    publish()
    assert not any(r.get("routePath") == "data/reference" for r in admin.send(alpha)["accessibleItems"])
    assert not any(r.get("routePath") == "data/reference" for r in items(other, beta))

    # A template edit must never orphan a tenant-created descendant.
    directory = admin.send(draft + "/new", "PUT", {"kind": "directory", "label": "分析目录"})
    publish()
    beta_dir = next(n for n in items(other, beta) if n["label"] == "分析目录")
    local_child = other.send(beta + "/new", "PUT", {
        "kind": "directory", "label": "本地子目录", "parentId": beta_dir["id"],
    })
    admin.send(draft + "/" + directory["id"] + "?expectedVersion=1", "DELETE", expected=204)
    conflict = admin.send(draft + "/preview")
    assert next(t for t in conflict["tenants"] if t["tenant"] == "beta")["conflicts"]
    admin.send(draft + "/publish", "POST", {"version": conflict["version"]}, expected=409)
    assert any(n["label"] == "分析目录" for n in items(admin, alpha))
    edit(other, beta, local_child, parentId=None)
    publish()
    assert not any(n["label"] == "分析目录" for n in items(admin, alpha))
    assert any(n["id"] == local_child["id"] for n in items(other, beta))


if __name__ == "__main__":
    with api_contract.instance(seed=True) as url:
        verify(url)
    print("Tenant template publication passed.")
