// 解析前端模块的导入与标识符引用，检查构建可能漏报的未声明名称。
import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {transformSync} from 'esbuild';
import {parseAst} from 'rollup/parseAst';

// Check names across files even when a page is not entered by a smoke test.
// Vite bundles .jsx successfully even when a handler references a missing name.
const src=fileURLToPath(new URL('./src/',import.meta.url));
const runtimeGlobals=new Set(('window document location history localStorage sessionStorage navigator fetch console crypto performance '+
  'FormData URL URLSearchParams Event CustomEvent Error TypeError Date Math Number String Boolean Array Object Promise Set Map WeakMap RegExp JSON '+
  'Symbol Reflect Intl AbortController AbortSignal Blob File Uint8Array FormData TextEncoder TextDecoder '+
  'setTimeout clearTimeout setInterval clearInterval requestAnimationFrame cancelAnimationFrame decodeURIComponent encodeURIComponent '+
  'undefined NaN Infinity isNaN parseInt parseFloat globalThis atob btoa ResizeObserver HTMLElement DOMException unescape arguments Function').split(/\s+/));
/**
 * 遍历子目录并展开文件列表，供模块边界检查器逐个分析。
 * @param dir - 递归遍历的起始目录。
 * @returns 所有文件的路径数组。
 */
function files(dir){
  return fs.readdirSync(dir,{withFileTypes:true}).flatMap(entry=>entry.isDirectory()?files(path.join(dir,entry.name)):[path.join(dir,entry.name)]);
}
/**
 * 遍历语法树中的节点并传递父节点和属性名，为导入边界检查收集证据。
 * @param node - 当前语法节点或绑定模式。
 * @param fn - 访问语法节点的回调。
 * @param parent - 当前节点所属的父语法节点，默认 null。
 * @param key - 当前节点在父节点内的属性名，默认 ''。
 */
function traverse(node,fn,parent=null,key=''){
  if(!node||typeof node!=='object')return;
  if(Array.isArray(node)){for(const item of node)traverse(item,fn,parent,key);return;}
  if(node.type)fn(node,parent,key);
  for(const [prop,value] of Object.entries(node))if(typeof value==='object')traverse(value,fn,node,prop);
}
const failures=[];
for(const file of files(src).filter(f=>/\.(tsx|ts)$/.test(f))){
  const text=fs.readFileSync(file,'utf8');
  const ast=parseAst(transformSync(text,{loader:file.endsWith('tsx')?'tsx':'ts',jsx:'automatic',format:'esm'}).code);
  const names=new Set(runtimeGlobals);
  /**
   * 从标识符、解构及默认值等绑定模式中收集局部声明名称。
   * @param node - 当前语法节点或绑定模式。
   */
  const bindings=node=>{
    if(!node)return;
    switch(node.type){
      case 'Identifier':names.add(node.name);return;
      case 'RestElement':bindings(node.argument);return;
      case 'AssignmentPattern':bindings(node.left);return;
      case 'ObjectPattern':for(const p of node.properties)bindings(p.type==='Property'?p.value:p.argument);return;
      case 'ArrayPattern':for(const p of node.elements)bindings(p);return;
    }
  };
  traverse(ast,node=>{
    if(/^(?:VariableDeclarator|ClassDeclaration|ClassExpression)$/.test(node.type))bindings(node.id);
    if(node.type.includes('Function')){bindings(node.id);for(const binding of node.params??[])bindings(binding);}
    if(node.type==='CatchClause')bindings(node.param);
    if(node.type.startsWith('Import')&&node.local)bindings(node.local);
  });
  const missing=new Set();
  traverse(ast,(node,parent,key)=>{
    if(node.type!=='Identifier'||names.has(node.name))return;
    if(parent.type.startsWith('Import')||parent.type==='ExportSpecifier'&&key==='exported')return;
    if(key==='key'&&!parent.computed||key==='property'&&!parent.computed)return;
    if(key==='label')return;
    missing.add(node.name);
  });
  if(missing.size)failures.push(path.relative(src,file)+': '+[...missing].join(', '));
}
if(failures.length)throw Error('\n'+failures.join('\n'));
console.log('PASS: all JavaScript/JSX files resolve their referenced names.');
