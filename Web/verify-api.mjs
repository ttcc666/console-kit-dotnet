// 将前端 API 测试打包到临时目录后运行，避免依赖浏览器环境。
import {build} from 'esbuild';
import {fileURLToPath} from 'node:url';
import {execFileSync} from 'node:child_process';
import {mkdtemp,rm,writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';

const fixture=await mkdtemp(join(tmpdir(),'ck-api-tests-'));
try{
  const output=await build({
    entryPoints:[fileURLToPath(new URL('./tests/api.test.ts',import.meta.url))],
    write:false,bundle:true,platform:'node',format:'cjs',target:'es2022',
  });
  const entry=join(fixture,'api.test.cjs');
  await writeFile(entry,output.outputFiles[0].contents);
  execFileSync(process.execPath,['--test',entry],{stdio:'inherit'});
}finally{
  await rm(fixture,{recursive:true,force:true});
}
