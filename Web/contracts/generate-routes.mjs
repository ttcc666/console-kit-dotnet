// 从 OpenAPI 操作生成前端路由清单，供调用方按操作标识解析路径。
// Derived URL inventory for dynamic legacy admin screens. Orval provides general
// typed API clients and hooks; this registry binds generic resource UI too.
import { readFileSync, writeFileSync } from 'node:fs';
const document = JSON.parse(readFileSync(new URL('openapi.json', import.meta.url)));
const routes = Object.entries(document.paths)
  .flatMap(([path, actions]) =>
    Object.entries(actions).flatMap(([method, action]) =>
      /^(get|post|put|patch|delete|head)$/.test(method) ? [[action.operationId, method.toUpperCase(), path]] : [],
    ),
  )
  .sort(([a], [b]) => a.localeCompare(b, 'en'));
if (routes.length === 0 || new Set(routes.map(([id]) => id)).size !== routes.length)
  throw new Error('The OpenAPI operation IDs must be present and unique.');
const generated = [
  '// Generated from OpenAPI by contracts/generate-routes.mjs. Do not edit.',
  'export const operations = {',
  ...routes.map(([id, method, path]) => `  ${id}: ['${method}', '${path}'],`),
  '} as const;',
  '',
].join('\n');
writeFileSync(new URL('../src/generated/routes.ts', import.meta.url), generated);
