// 检查功能模块之间的边界，防止页面直接依赖其他模块内部实现。
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {transformSync} from 'esbuild';
import {parseAst} from 'rollup/parseAst';
import {discoverPages} from './page-catalog.mjs';

const src=fileURLToPath(new URL('./src/',import.meta.url));
const assets=fileURLToPath(new URL('../Server/wwwroot/assets/',import.meta.url));
const namespaces=['auth','tenancy','configuration','operations','realtime','files','integrations'];
/**
 * 遍历子目录并展开文件列表，供模块边界检查器逐个分析。
 * @param dir - 递归遍历的起始目录。
 * @returns 所有文件的路径数组。
 */
const files=dir=>fs.readdirSync(dir,{withFileTypes:true}).flatMap(e=>e.isDirectory()?files(path.join(dir,e.name)):[path.join(dir,e.name)]);
/**
 * 将源目录下的文件路径转为路径片段数组。
 * @param p - 需要换算为相对路径的文件。
 * @returns 相对 src 的路径片段。
 */
const relative=p=>path.relative(src,p).split(path.sep);
const catalog=discoverPages();
const deployed=JSON.parse(fs.readFileSync(path.join(assets,'..','console-pages.json'),'utf8'));
assert.deepEqual(deployed,JSON.parse(JSON.stringify(catalog)),'deployed console page catalog is stale');
const dynamicPages=new Set(catalog.pages.filter(page=>page.module).map(page=>page.module.split('/')[0]));
const peerEdges=new Map();
for(const file of files(src).filter(f=>/\.(jsx?|tsx?)$/.test(f))){
  const atoms=relative(file);
  const loader=path.extname(file).slice(1);
  const source=fs.readFileSync(file,'utf8');
  const tree=parseAst(transformSync(source,{loader,jsx:'automatic',format:'esm'}).code);
  for(const node of tree.body){
    if(!['ImportDeclaration','ExportNamedDeclaration','ExportAllDeclaration'].includes(node.type)||!node.source)continue;
    const target=node.source.value;
    const local=target.startsWith('@/')?path.resolve(src,target.slice(2)):
      target.startsWith('.')?path.resolve(path.dirname(file),target):null;
    if(!local)continue;
    const dest=relative(local);
    if(atoms[0]==='features'){
      assert.notEqual(dest[0],'app',atoms.join('/')+' depends on the app');
      if(dest[0]==='features'&&dest[1]!==atoms[1]){
        assert.ok(dest.length===2||dest.length===3&&dest[2]==='index.ts',atoms.join('/')+' bypasses peer public entry: '+target);
        if(!peerEdges.has(atoms[1]))peerEdges.set(atoms[1],new Set());
        peerEdges.get(atoms[1]).add(dest[1]);
      }
    }
    if(['shared','components','context'].includes(atoms[0]))
      assert.ok(!['features','app'].includes(dest[0]),atoms.join('/')+' depends on higher-level code');
    if(atoms[0]==='app'&&dest[0]==='features')
      assert.ok(dest.length===2||/^(SessionGate|connection|Overview)(\.tsx)?$/.test(dest[2]),atoms.join('/')+' eagerly loads a feature page');
  }
}
/**
 * 沿模块之间的引用递归检查有向环，保留当前访问链以定位循环。
 * @param feature - 当前接受依赖环检查的模块。
 * @param stack - 当前访问链中的功能模块，用于识别依赖环，默认 []。
 * @throws 发现依赖环时由断言报告完整链路。
 */
function visit(feature,stack=[]){
  assert.ok(!stack.includes(feature),'feature dependency cycle: '+[...stack,feature].join(' -> '));
  for(const dep of peerEdges.get(feature)??[])visit(dep,[...stack,feature]);
}
for(const module of namespaces){
  visit(module);
  assert.ok(dynamicPages.has(module),'route not lazily loaded: '+module);
}
const app=fs.readFileSync(path.join(src,'app','App.tsx'),'utf8');
assert.ok(!/useState|\/api\/|useEffect/.test(app)&&app.split('\n').length<=48,'App must remain composition-only');
const outputs=fs.readdirSync(assets);
for(const module of namespaces)
  assert.ok(outputs.some(n=>n.startsWith('feature-'+module+'-')&&n.endsWith('.js')),'missing deployed feature chunk: '+module);
console.log('PASS: all seven feature areas have lazy entry points, emitted chunks, and acyclic public-only imports.');
