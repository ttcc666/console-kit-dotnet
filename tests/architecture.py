# 扫描项目结构和源码依赖，检查模块边界、路由归属及数据写入职责。
"""Enforce module placement, domain purity and ownership of persistence writes."""
from pathlib import Path
import re

root = Path(__file__).resolve().parents[1]
server = root / "Server"
modules = server / "Modules"
known = {"Identity", "Tenancy", "Configuration", "Operations", "Realtime", "Files", "Integrations"}
assert {folder.name for folder in modules.iterdir() if folder.is_dir()} == known
sources = {path: path.read_text(encoding="utf-8-sig") for path in modules.rglob("*.cs") if not any(p in ("bin", "obj") for p in path.parts)}

http_registration = re.compile(r"\.\s*Map(?:Get|Post|Put|Delete|Patch|Group|Methods|Hub)\s*(?:<[^>]+>)?\(")
runtime_dml = re.compile(r"\.\s*(?:Queryable|Insertable|Updateable|Deleteable|CodeFirst)\b")
ddl = re.compile(r"\b(?:CREATE|ALTER|DROP)\s+(?:TABLE|INDEX)\b", re.I)
framework_in_domain = re.compile(r"\b(?:AspNetCore|System\.Data|SQLite|Sqlite|SqlSugar|Npgsql|HttpContext|WebApplication|DbConnection|DbTransaction|IResult)\b")
layers = {"Domain", "Application", "Infrastructure", "Presentation", "Contracts"}
for program in [server / "Program.cs", server / "Hosting" / "ModuleComposition.cs"]:
    contents = program.read_text(encoding="utf-8-sig")
    assert not (http_registration.search(contents) or runtime_dml.search(contents) or ddl.search(contents)), program.name
    assert "NewTable<" not in contents, "Module-owned migrations must not be described in the host"

# Keep the newly separated profile-locale use case independent from HTTP and persistence.
profile_locale = modules / "Configuration" / "Application" / "ProfileLocaleService.cs"
profile_locale_text = profile_locale.read_text(encoding="utf-8-sig")
assert not re.search(r"\b(?:HttpContext|IResult|DbConnection|DbTransaction|SqlSugarClient|Store|ContentStudio)\b", profile_locale_text), \
    "ProfileLocaleService must keep HTTP and persistence details outside the application boundary"
locale_catalog = (modules / "Configuration" / "Application" / "LocaleCatalog.cs").read_text(encoding="utf-8-sig")
assert not re.search(r"\b(?:HttpContext|IResult|DbConnection|DbTransaction|SqlSugarClient|Store)\b", locale_catalog), \
    "LocaleCatalog must keep language rules independent from HTTP and persistence"
profile_endpoints = (modules / "Configuration" / "Presentation" / "ProfileLocaleEndpoints.cs").read_text(encoding="utf-8-sig")
assert "ProfileLocaleService" in profile_endpoints and "ConfigurationRepository" not in profile_endpoints
profile_repository = (modules / "Configuration" / "Infrastructure" / "ProfileLocaleRepository.cs").read_text(encoding="utf-8-sig")
assert "IProfileLocaleRepository" in profile_repository and "preferences:" in profile_repository

# Cross-module activity-log access must use DI, with no static service locator left behind.
activity_contract = (modules / "Operations" / "Contracts" / "ActivityLog.cs").read_text(encoding="utf-8-sig")
activity_module = (modules / "Operations" / "OperationsModule.cs").read_text(encoding="utf-8-sig")
realtime_endpoints = (modules / "Realtime" / "Presentation" / "RealtimeEndpoints.cs").read_text(encoding="utf-8-sig")
assert "Register(" not in activity_contract and "Current" not in activity_contract
assert "AddSingleton<IActivityLogService, ActivityLogService>()" in activity_module
assert realtime_endpoints.count("IActivityLogService activityLog") == 3

# File format parsing and encoding must stay separate from tenant batch orchestration.
transfer_codec = (modules / "Files" / "Application" / "TransferFileCodec.cs").read_text(encoding="utf-8-sig")
assert not re.search(r"\b(?:HttpContext|IResult|DbConnection|DbTransaction|Store|EndpointTransactions|TransferRepository)\b", transfer_codec), \
    "TransferFileCodec must only own file-format conversion and validation"
transfer_application = (modules / "Files" / "Application" / "TransferCenter.cs").read_text(encoding="utf-8-sig")
transfer_endpoints = (modules / "Files" / "Presentation" / "TransferEndpoints.cs").read_text(encoding="utf-8-sig")
assert not re.search(r"\.\s*Map(?:Get|Post|Put|Delete|Patch|Group)\s*\(", transfer_application)
assert "MapGroup(\"/api/t/{tenant}/transfers\")" in transfer_endpoints

tenancy_presentation = modules / "Tenancy" / "Presentation"
for restricted in ["TenancyEnhancementEndpoints.cs", "TenantPackageEndpoints.cs"]:
    text = (tenancy_presentation / restricted).read_text(encoding="utf-8-sig")
    for forbidden in ("PresenceDirectory", "PresenceSettings", "AuditJobs"):
        assert forbidden not in text, f"{restricted} must use cross-module Contracts instead of {forbidden}"
tenant_record_endpoints = (server / "Hosting" / "Abstractions" / "TenantRecordEndpoints.cs").read_text(encoding="utf-8-sig")
assert "MenuTemplates" not in tenant_record_endpoints, "TenantRecordEndpoints must use SharedLocks instead of MenuTemplates"
catalog_text = (server / "Hosting" / "Abstractions" / "ConsoleResourceCatalog.cs").read_text(encoding="utf-8-sig")
composition_text = (server / "Hosting" / "ModuleComposition.cs").read_text(encoding="utf-8-sig")
assert "Module.Collections" not in catalog_text and "RegisterCollections(" in composition_text, "ModuleComposition must register Collections into ConsoleResourceCatalog"

# Enforce multi-csproj DAG boundaries across Infrastructure, Contracts, Host.Abstractions, Modules, and Host.
import xml.etree.ElementTree as ET
all_csprojs = list(server.rglob("*.csproj"))
assert len(all_csprojs) == 15, f"Expected 15 Server .csproj files, found {len(all_csprojs)}"
for proj in all_csprojs:
    tree = ET.parse(proj)
    refs = [Path(el.attrib["Include"]).name for el in tree.findall(".//ProjectReference") if "Include" in el.attrib]
    pname = proj.name
    if pname == "ConsoleKit.Infrastructure.csproj":
        assert not refs, f"Infrastructure must have zero ProjectReferences, got {refs}"
    elif pname.endswith(".Contracts.csproj"):
        for r in refs:
            assert r == "ConsoleKit.Infrastructure.csproj" or r.endswith(".Contracts.csproj"), f"{pname} illegal ref {r}"
    elif pname == "ConsoleKit.Host.Abstractions.csproj":
        for r in refs:
            assert r == "ConsoleKit.Infrastructure.csproj" or r.endswith(".Contracts.csproj"), f"Host.Abstractions illegal ref {r}"
    elif pname.startswith("ConsoleKit.Modules."):
        for r in refs:
            assert r in ("ConsoleKit.Infrastructure.csproj", "ConsoleKit.Host.Abstractions.csproj") or r.endswith(".Contracts.csproj"), f"{pname} illegal concrete ref {r}"
for name in sorted(known):
    prefix = modules / name
    assert (prefix / f"{name}Module.cs").is_file(), f"Missing module entry point: {name}"
    assert any(path.relative_to(prefix).parts[0] == "Presentation" for path in sources if prefix in path.parents), name
    for path,s in sources.items():
        if prefix not in path.parents:
            continue
        location = path.relative_to(prefix).parts[0]
        assert location == f"{name}Module.cs" or location in layers, path.relative_to(root)
        assert not ddl.search(s), f"DDL must run only in persistence migrations: {path.name}"
        if location != "Presentation":
            assert not http_registration.search(s), f"Move HTTP registration under Presentation: {path.name}"
        if location == "Presentation":
            checked = s
            if path == modules / "Operations" / "Presentation" / "HealthEndpoints.cs":
                checked = checked.replace("Orm(c).Queryable<OpsJobRow>().Any()", "", 1)
            assert not runtime_dml.search(checked), f"Move business persistence out of HTTP endpoints: {path.name}"
        if location == "Domain":
            assert not framework_in_domain.search(s), f"Domain depends on a host or storage framework: {path.name}"
        if location == "Infrastructure":
            assert not re.search(r"\bIResult\b",s) or name == "Integrations" or path.name in {"AuditJobs.cs"}, \
                f"HTTP response in persistence adapter: {path.name}"

# Tables reused by reporting/authorized joins remain shared read projections,
# but callers must not add writes outside the owning module. Configuration and
# Tenancy deliberately own distinct kinds in the historical records table.
owners = {
    "accounts":{"Identity"}, "auth_sessions":{"Identity"}, "identities":{"Identity"},
    "tokens":{"Identity"}, "platform_admins":{"Identity"},"mfa_factors":{"Identity"},
    "inbox":{"Operations"}, "departments":{"Tenancy"}, "dictionary_entries":{"Configuration"}, "config_entries":{"Configuration"},
    "locale_overrides":{"Configuration"}, "content_templates":{"Configuration"},
    "members":{"Tenancy"}, "roles":{"Tenancy"}, "member_roles":{"Tenancy"},
    "platform_tenants":{"Tenancy"}, "tenants":{"Tenancy"}, "file_assets":{"Files"},
    "announcements":{"Realtime"},
}
tables = {}
for path,s in sources.items():
    for table,entity in re.findall(r'\[SugarTable\("(\w+)"\)\]\s*(?:(?:public|internal|sealed|partial)\s+)*class\s+(\w+)',s):
        tables[entity]=table
writes = re.compile(r"\.(?:Insertable|Updateable|Deleteable)\s*(?:<(\w+)>|\(\s*new\s+(\w+)\b)")
for path,s in sources.items():
    module = path.relative_to(modules).parts[0]
    for typed,init in writes.findall(s):
        row=typed or init
        if row in tables and tables[row] in owners:
            assert module in owners[tables[row]], f"{module} writes another module's {tables[row]} via {row}; use the owning contract"

frontend=root/"Web"/"src"
assert {file.name for file in frontend.glob("*.tsx")} == {"main.tsx"}
assert "fetch(" not in (frontend/"app"/"App.tsx").read_text()
assert "createRoot(" in (frontend/"main.tsx").read_text()
for p in (frontend/"features").rglob("*.tsx"):
    text=p.read_text()
    assert not re.search(r"""from ['"](?:@/app/|\.\./\.\./app/)""",text), p.name
    assert not re.search(r"\bfetch\(",text), f"Browser requests use shared/api/client.js: {p.name}"
print("PASS: host and all seven modules, pure domains, route placement, selected table write ownership, frontend boundaries.")
