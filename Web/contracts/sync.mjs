// 重新导出服务端契约并生成客户端；检查模式按字节比较结果以识别漂移。
// Run from Web with npm run api:sync (or npm run api:check in CI).
// Export against bundled appsettings only, never a deployed database or config.
import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { copyFileSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const web = fileURLToPath(new URL('..', import.meta.url));
const project = fileURLToPath(new URL('../../Server', import.meta.url));
const temp = mkdtempSync(join(tmpdir(), 'ck-openapi-'));
const openapiFile = 'contracts/openapi.json';
const generatedDir = join(web, 'src', 'generated');
const check = process.argv.includes('--check');

function collectGenerated() {
  function walk(dir) {
    return readdirSync(dir, { withFileTypes: true }).flatMap((entry) => {
      const full = join(dir, entry.name);
      return entry.isDirectory() ? walk(full) : [relative(web, full).split('\\').join('/')];
    });
  }
  return [openapiFile, ...walk(generatedDir)].sort();
}

const snapshotFiles = check ? collectGenerated() : [];
const old = check ? new Map(snapshotFiles.map((file) => [file, readFileSync(join(web, file))])) : new Map();
/**
 * 计算输入内容的 SHA-256 摘要，供契约同步时比较文件内容。
 * @param value - 用于计算内容指纹的文件内容。
 * @returns 小写十六进制摘要。
 */
const digest = (value) => createHash('sha256').update(value).digest('hex');
/**
 * 在指定目录同步执行契约工具，子进程输出直接写入终端。
 * @param file - 要执行的工具或脚本名。
 * @param args - 子进程参数列表。
 * @param cwd - 运行子进程时的工作目录。
 * @throws 进程无法启动或退出码非零时抛出错误。
 */
function run(file, args, cwd) {
  const result = spawnSync(file, args, { cwd, stdio: 'inherit' });
  if (result.error) throw result.error;
  if (result.status !== 0) throw new Error(`${file} exited with ${result.status}`);
}
// The manifest can be compared byte for byte across platforms without reordering
// arrays (for example parameter order, which shapes generated client signatures).
/**
 * 递归按键名排序对象，数组元素保持原顺序，便于稳定比较生成结果。
 * @param value - 待规范化键顺序的 JSON 值。
 * @returns 排序后的数据，标量原样返回。
 */
function sortObject(value) {
  if (Array.isArray(value)) return value.map(sortObject);
  if (value === null || typeof value !== 'object') return value;
  return Object.fromEntries(Object.keys(value).sort().map((key) => [key, sortObject(value[key])]));
}
try {
  const dotnet = process.env.DOTNET || 'dotnet'; // Tool path for the build, not app settings.
  const buildDir = join(temp, 'build');
  run(dotnet, ['build', join(project, 'Server.csproj'), '--nologo', '--output', buildDir], web);
  copyFileSync(join(project, 'appsettings.json'), join(temp, 'appsettings.json'));
  mkdirSync(join(temp, 'wwwroot'));
  const document = join(temp, 'openapi.json');
  run(dotnet, [join(buildDir, 'Server.dll'), 'openapi-export', document], temp);
  const exported = JSON.parse(readFileSync(document, 'utf8'));
  writeFileSync(join(web, openapiFile), JSON.stringify(sortObject(exported), null, 2) + '\n');
  run(process.execPath, [join(web, 'node_modules', 'orval', 'dist', 'bin', 'orval.mjs')], web);
  run(process.execPath, [join(web, 'contracts', 'generate-routes.mjs')], web);
  if (check) {
    const current = collectGenerated();
    const drift = [
      ...current.filter((file) => !old.has(file) || digest(readFileSync(join(web, file))) !== digest(old.get(file))),
      ...[...old.keys()].filter((file) => !current.includes(file)),
    ];
    if (drift.length) throw new Error(`OpenAPI artifacts are out of sync: ${drift.join(', ')}; run npm run api:sync.`);
    console.log('OpenAPI, generated client and dynamic routes match ASP.NET Core.');
  }
} finally {
  if (check) {
    rmSync(generatedDir, { recursive: true, force: true });
    for (const [file, content] of old) {
      mkdirSync(join(web, file, '..'), { recursive: true });
      writeFileSync(join(web, file), content);
    }
  }
  rmSync(temp, { recursive: true, force: true });
}
