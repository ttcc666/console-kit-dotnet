using System.Net;
using System.Net.Mail;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using System.Data.Common;
using Microsoft.AspNetCore.DataProtection;
using static ConsoleKit.Infrastructure.Persistence.Store;
using ConsoleKit.Identity;
using ConsoleKit.Tenancy;
using ConsoleKit.Operations;
using ConsoleKit.Configuration;
using ConsoleKit.Hosting;
namespace ConsoleKit.Hosting;

// 分派无需启动 HTTP 服务的维护命令，并处理命令行交互及退出结果。
static class MaintenanceCommands
{
    /// <summary>识别数据库迁移及备份维护命令，执行后告知启动入口是否已接管本次运行。</summary>
    /// <param name="args">传给命令行工具的参数列表。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="extra">追加到基础登记表的模块迁移，省略时只使用基础集合。</param>
    /// <returns>匹配并接管该命令时为 true，其他参数交还宿主启动流程并返回 false。</returns>
    public static bool TryHandleSchema(string[] args,Store store,IReadOnlyList<MigrationSpec>? extra=null)
    {
        if(args.FirstOrDefault() is not ("schema-plan" or "schema-apply" or "backup-inventory" or "backup-verify" or "backup"))return false;
        try{
            if(args[0] is "schema-plan" or "schema-apply"){
                if(args.Length!=1)throw new ArgumentException(args[0]+" takes no arguments.");
                if(args[0]=="schema-plan")SchemaMigrations.WritePlan(store,extra);
                else SchemaMigrations.Apply(store,extra);
            }else if(args[0]=="backup"){
                if(args.Length!=2)throw new ArgumentException("backup <new-file>");
                if(!store.IsPostgres&&!File.Exists(store.Path))
                    throw new InvalidDataException("SQLite database does not exist; backup refused.");
                DatabaseTools.Backup(store,args[1]);
            }else{
                var record=args[0]=="backup-verify"&&args.LastOrDefault()=="--record";
                var count=record?args.Length-1:args.Length;
                if(count is not (3 or 5))throw new ArgumentException(args[0]+" <database-backup> <manifest> [<files-root> <key-root>]"+(args[0]=="backup-verify"?" [--record]":""));
                string? files=count==5?args[3]:null;
                string? keys=count==5?args[4]:null;
                if(args[0]=="backup-inventory")BackupInventory.Write(store,args[1],args[2],files,keys);
                else BackupInventory.Verify(store,args[1],args[2],files,keys,record);
            }
        }catch(Exception e)when(e is not (OutOfMemoryException or StackOverflowException)){
            // Native provider exceptions can carry connection details; only report vetted validation errors.
            var detail=e is ArgumentException or InvalidDataException or InvalidOperationException?e.Message:
                e is IOException?"Backup verification could not read or safely write a file.":"Database maintenance failed ("+e.GetType().Name+").";
            Console.Error.WriteLine(detail);
            Environment.ExitCode=2;
        }
        return true;
    }

    /// <summary>分派开户、OIDC 绑定及平台管理员维护命令。</summary>
    /// <param name="args">传给命令行工具的参数列表。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="oidc">外部身份提供方的配置或启用标志。</param>
    /// <returns>匹配并接管该命令时为 true，其他参数交还宿主启动流程并返回 false。</returns>
    public static bool TryHandle(string[] args,Store store,OidcOptions oidc)
    {
        var hasher=new PasswordHasher<string>();
        if(args.FirstOrDefault() is not ("bootstrap" or "bind-oidc" or "platform-admin")) return false;
            switch(args[0]){
            case "bootstrap":{
                if(args.Length!=4||!Regex.IsMatch(args[1],"^[a-z0-9][a-z0-9-]{0,39}$")||args[2].Length is <1 or >120||!Email(args[3])){
                    Console.Error.WriteLine("bootstrap <tenant-slug> <tenant-name> <email>"); Environment.ExitCode=2; return true;
                }
                using var c=store.Open();
                var address=args[3].Trim().ToLowerInvariant();
                using(var tx=c.BeginTransaction()){
                    var tenant=args[1];
                    Lock(c,tx,"tenant:"+tenant);
                    var orm=Orm(c,tx);
                    if(orm.Queryable<BootstrapTenantRecord>().Any(x=>x.Id==tenant)){Console.Error.WriteLine("Tenant already exists.");Environment.ExitCode=2;return true;}
                    var a=By(c,tx,address,true);
                    if(a is null){
                        var pw=ReadSecret();
                        if(!Password(pw,store.Settings)){Console.Error.WriteLine($"Use a password of {PasswordMin(store.Settings)}–{PasswordMax(store.Settings)} characters.");Environment.ExitCode=2;return true;}
                        a=new(Key(),address,hasher.HashPassword(address,pw),0);
                        CreateAccount(c,tx,a);
                    }
                    orm.Insertable(new BootstrapTenantRecord{Id=tenant,Name=args[2]}).ExecuteCommand();
                    InitializeActive(c,tx,tenant);
                    orm.Insertable(new DeliveryMemberRecord{Tenant=tenant,UserId=a.Id,Owner=1,Active=1}).ExecuteCommand();
                    Audit(c,tx,args[1],a.Id,"tenant.bootstrap",args[1]);tx.Commit();
                }
                Console.WriteLine("Tenant ready."); break;
            }
            case "bind-oidc":{
                using var c=store.Open();
                if(!oidc.Enabled||args.Length!=3||args[2].Length is <1 or >255||By(c,null,args[1],true) is not Account user){
                    Console.Error.WriteLine("Configure OIDC first, then bind-oidc <existing-email> <verified-subject>.");Environment.ExitCode=2;return true;
                }
                using(var tx=c.BeginTransaction()){
                    InsertIdentity(c,tx,oidc.Issuer!,args[2],user.Id);
                    Audit(c,tx,null,user.Id,"auth.oidc_bind");tx.Commit();
                }
                break;
            }
            case "platform-admin":
                if(args.Length is <2 or >3 || (args.Length==3 && args[2]!="revoke") || !GrantPlatformAdmin(store,args[1],args.Length==3)){
                    Console.Error.WriteLine("platform-admin <existing-email> [revoke]");Environment.ExitCode=2;return true;
                }
                Console.WriteLine("Platform administrator updated.");break;
            }
            return true;
    }

    /// <summary>从重定向输入或控制台读取密码；交互输入隐藏按键，返回输入的一行。</summary>
    /// <returns>输入的密码；重定向输入直接到达结尾时为空串。</returns>
    static string ReadSecret(){
        if(Console.IsInputRedirected)return Console.ReadLine()??"";
        Console.Write("管理员密码：");
        var value=new System.Text.StringBuilder();
        for(;;){
            var key=Console.ReadKey(true);
            if(key.Key==ConsoleKey.Enter){Console.WriteLine();return value.ToString();}
            if(key.Key==ConsoleKey.Backspace){if(value.Length>0)value.Length--;continue;}
            if(!char.IsControl(key.KeyChar)&&value.Length<256)value.Append(key.KeyChar);
        }
    }
}
