# PostgreSQL 全新部署

1. 用数据库管理员创建专用空数据库和应用账户。不要把旧版数据库当作初始化目标。
2. 在 `Server/appsettings.Local.json` 的 `ConnectionStrings:Postgres` 填连接串。
3. 运行 `dotnet run --project Server -- schema-plan` 检查目标。
4. 运行 `dotnet run --project Server -- schema-apply` 初始化，再按 README 创建首个组织和所有者。
5. 使用同版本的 PostgreSQL 客户端工具备份；按部署清单独立备份文件和密钥目录。
   还原应先在隔离的同版演练库验证，不能用恢复脚本迁入旧版本。
