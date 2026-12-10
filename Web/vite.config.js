// 配置前端构建与资源发布位置，使服务端能够提供工作区页面。
import {defineConfig} from 'vite';
import {fileURLToPath, URL} from 'node:url';
import {existsSync, readFileSync} from 'node:fs';
import tailwindcss from '@tailwindcss/vite';
import { consolePagesPlugin } from './page-catalog.mjs';

const server = new URL('../Server/', import.meta.url);
/**
 * 从服务端配置目录读取 JSON 并忽略 UTF-8 BOM，可选文件缺失时使用空配置。
 * @param name - 相对于 Server 目录的配置文件名。
 * @param optional - 配置文件缺失时是否允许返回空对象，默认 false。
 * @returns 解析的配置对象。
 * @throws 必需文件缺失或 JSON 无效时抛出异常。
 */
function read(name, optional=false) {
  const path = fileURLToPath(new URL(name,server));
  return optional&&!existsSync(path)?{}:JSON.parse(readFileSync(path,'utf8').replace(/^\uFEFF/,''));
}
const front={...read('appsettings.json').Frontend, ...read('appsettings.Local.json',true).Frontend};
if(!front.DevHost||!Number.isInteger(front.DevPort)||!front.ProxyUrl)throw new Error('请在 appsettings 的 Frontend 节点配置开发主机、端口和代理地址。');
const target = new URL(front.ProxyUrl);
if(!['http:','https:'].includes(target.protocol)||target.username||target.password)throw new Error('Frontend.ProxyUrl must be HTTP(S) without credentials.');
export default defineConfig({
  plugins:[tailwindcss(), consolePagesPlugin()],
  resolve:{alias:{'@':fileURLToPath(new URL('./src',import.meta.url))}},
  esbuild:{jsx:'automatic'},
  build:{outDir:'../Server/wwwroot',emptyOutDir:true,rollupOptions:{output:{
  /**
   * 识别功能页面入口并为其生成稳定的功能前缀，其他分块沿用 Rollup 名称。
   * @param chunk - Rollup 输出分块，使用入口模块地址识别功能名。
   * @returns 包含内容哈希占位符的资源输出模板。
   */
  chunkFileNames(chunk){
    const id=chunk.facadeModuleId?.replaceAll('\\\\','/')||'';
    const feature=id.match(/\/features\/([^/]+)\/(?:pages|profile)\.tsx$/);
    return feature?'assets/feature-'+feature[1]+'-[hash].js':'assets/[name]-[hash].js';
  }}}},
  server:{host:front.DevHost,port:front.DevPort,strictPort:true,
    fs:{strict:true,deny:[".env",".env.*","*.{crt,pem,pfx}","**/.git/**","**/appsettings*.json"]},
    proxy:Object.fromEntries(['/api','/healthz','/hubs','/swagger','/knife4j','/openapi','/auth','/signin-oidc'].map(path=>[path,{target:target.origin,ws:path==='/hubs'}]))}
});
