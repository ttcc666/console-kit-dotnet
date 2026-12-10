# 同时核对导出的 OpenAPI 元数据和真实 HTTP 响应，防止文档与端点分歧。
"""Contract coverage and representative real HTTP responses, with a disposable SQLite fixture."""
import json
from pathlib import Path

from api_contract import instance
from invites import Browser

ROOT = Path(__file__).resolve().parents[1]
DOC = json.loads((ROOT / "Web/contracts/openapi.json").read_text(encoding="utf-8"))
SCHEMAS = DOC["components"]["schemas"]
METHODS = ("get", "put", "post", "delete", "patch", "head")


def validate(schema, value, where):
    """递归核对 JSON 值与 OpenAPI 模型，检查必填字段、数组元素和基本类型。

    Args:
        schema: 当前节点使用的 OpenAPI 模型。
        value: 需要核对类型与字段的 JSON 值。
        where: 用于标记校验失败位置的字段路径。

    Raises:
        AssertionError: 实际值的类型、字段或内容不符合相应模型约束。
    """
    if "$ref" in schema:
        validate(SCHEMAS[schema["$ref"].split("/")[-1]], value, where)
        return
    if value is None and schema.get("nullable"):
        return
    if "anyOf" in schema:
        for variant in schema["anyOf"]:
            try:
                validate(variant, value, where)
                return
            except AssertionError:
                pass
        assert False, (where, value, schema)
    kind = schema.get("type")
    if kind == "object":
        assert isinstance(value, dict), (where, type(value))
        assert set(schema.get("required", [])) <= value.keys(), (where, set(schema.get("required", [])) - value.keys())
        for property, child in schema.get("properties", {}).items():
            if property in value:
                validate(child, value[property], f"{where}.{property}")
        if isinstance(schema.get("additionalProperties"), dict):
            for property, item in value.items():
                if property not in schema.get("properties", {}):
                    validate(schema["additionalProperties"], item, f"{where}.{property}")
    if kind == "array":
        assert isinstance(value, list), (where, type(value))
        for index, item in enumerate(value):
            validate(schema.get("items", {}), item, f"{where}[{index}]")
    if kind in ("string", "integer", "number", "boolean"):
        accepted = {"string": (str,), "integer": (int,), "number": (int, float), "boolean": (bool,)}
        assert type(value) in accepted[kind], (where, kind, value)


def response(schema_path, method, status, result):
    """查找指定路由、方法和状态码的 JSON 响应模型，并校验实际响应。

    Args:
        schema_path: OpenAPI 文档中保留路径参数的路由模板。
        method: OpenAPI 操作的小写 HTTP 方法。
        status: 在 responses 中查找的 HTTP 状态码。
        result: 服务实际返回的 JSON 值。
    """
    schema = DOC["paths"][schema_path][method]["responses"][str(status)]["content"]["application/json"]["schema"]
    validate(schema, result, f"{method} {schema_path} {status}")


def ref_for(path, method):
    """读取指定操作的 JSON 请求体模型引用。

    Args:
        path: OpenAPI 文档中的路径模板。
        method: OpenAPI 操作的小写 HTTP 方法。

    Returns:
        OpenAPI 文档中的 $ref 字符串。
    """
    return DOC["paths"][path][method]["requestBody"]["content"]["application/json"]["schema"]["$ref"]


def verify_static():
    """核对操作标识唯一性、模块标签、安全请求头、错误响应及文件接口模型。"""
    ops = [(path, method, operation) for path, actions in DOC["paths"].items()
           for method, operation in actions.items() if method in METHODS]
    assert len(ops) >= 120
    assert len({operation["operationId"] for _, _, operation in ops}) == len(ops)
    assert {op["tags"][0] for _, _, op in ops} == {
        "Foundation", "Identity", "Tenancy", "Configuration", "Files", "Operations", "Realtime", "Integrations"
    }
    for path, method, operation in ops:
        assert any(status.startswith(("2", "3")) for status in operation["responses"]), (method, path)
        if method in ("post", "put", "patch", "delete") and path.startswith("/api/"):
            csrf = [p for p in operation.get("parameters", []) if p["name"] == "X-CSRF-TOKEN"]
            assert csrf and csrf[0]["required"]
        if path.startswith("/api/"):
            assert operation["responses"]["401"]["content"]["application/json"]["schema"]["$ref"].endswith("ResponseApiProblem")
        if "{id}" in path:
            ident = next(p for p in operation["parameters"] if p["name"] == "id")
            assert ident["schema"]["type"] == "string"
    assert ref_for("/api/security/verify", "post") != ref_for("/api/wechat/mini/login", "post")
    t = "/api/t/{tenant}"
    assert ref_for(t+"/config/{id}/history/{version}/rollback","post") != ref_for(t+"/templates/{id}/rollback","post")
    assert DOC["paths"][t+"/files"]["post"]["requestBody"]["content"]["multipart/form-data"]["schema"]["properties"]["file"]["format"] == "binary"
    preview = DOC["paths"][t+"/transfers/{provider}/preview"]["post"]["requestBody"]["content"]["multipart/form-data"]["schema"]
    assert preview["properties"]["literalQuotes"]["type"] == "string" and preview["required"] == ["file"]
    assert DOC["paths"][t+"/files/{id}/download"]["get"]["responses"]["200"]["content"]["application/octet-stream"]["schema"]["format"] == "binary"
    assert "302" in DOC["paths"]["/auth/wechat/callback"]["get"]["responses"]
    assert not any("/m/" in path or "/menus/" in path for path in DOC["paths"])
    assert "412" in DOC["paths"][t+"/roles/{id}"]["put"]["responses"]


def verify_http():
    """启动带有种子数据的服务，用匿名与已登录请求核对实际 JSON 响应模型。"""
    with instance(seed=True) as base:
        anonymous=Browser(base)
        response("/api/csrf","get",200,anonymous.send("/api/csrf"))
        response("/api/me","get",401,anonymous.send("/api/me",expected=401))
        browser=Browser(base)
        browser.owner_session("owner@example.test")
        tenant="/api/t/alpha"
        form="/api/t/{tenant}"
        for route in ["/api/me", "/api/security/status", "/api/security/sessions",
                      "/api/profile/locale", "/api/localization",
                      "/api/integrations/status", "/api/platform/tenants", "/api/platform/tenants/all",
                      "/api/platform/tenant-packages/all", "/api/platform/users",
                      "/api/platform/tenants/alpha/lifecycle", "/api/platform/audit/failures"]:
            response(route.replace("/tenants/alpha/", "/tenants/{tenant}/"),"get",200,browser.send(route))
        for suffix in ["/context","/member-edit-options","/org-tree","/positions","/permission-catalog",
                       "/ownership", "/menu-tree","/roles/all","/members/all","/localization","/templates","/localization/overrides",
                       "/dashboard","/online","/access-logs","/announcements",
                       "/audit/events","/audit/failures","/files","/transfers","/delivery"]:
            response(form+suffix,"get",200,browser.send(tenant+suffix))
        for name in ("members","roles","dictionary","config","inbox","jobs"):
            response(form+"/"+name,"get",200,browser.send(tenant+"/"+name))
        created=browser.send(tenant+"/announcements","POST",{"title":"OpenAPI fixture","body":"Test"},201)
        response(form+"/announcements","post",201,created)
        assert isinstance(created["id"],str) and created["id"].isdigit()
        response(form+"/announcements","get",200,browser.send(tenant+"/announcements"))
        saved=browser.send(tenant+"/roles","POST",{"name":"contract-fixture","grants":[]})
        response(form+"/roles","post",200,saved)
        route=tenant+"/roles/"+saved["id"]
        response(form+"/roles/{id}","put",428,browser.send(route,"PUT",{"name":"version missing","grants":[]},428,read_revision=False))
        stale=browser.send(route,"PUT",{"name":"stale","grants":[],"editVersion":0},412)
        response(form+"/roles/{id}","put",412,stale)
        assert stale["code"]=="version_conflict"


if __name__=="__main__":
    verify_static()
    verify_http()
    print("PASS: all OpenAPI operations, status/headers/identifier metadata, and live HTTP responses across modules")
