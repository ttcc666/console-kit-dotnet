import { createHash } from 'node:crypto';
import { readFileSync, readdirSync, mkdirSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const web = path.dirname(fileURLToPath(import.meta.url));
const keyPattern = /^[a-z][a-z0-9]*(?:-[a-z0-9]+)*$/;
const identifier = /^[A-Za-z_$][\w$]*$/;
function walk(dir) {
  return readdirSync(dir, { withFileTypes: true }).flatMap(entry => {
    const name = path.join(dir, entry.name);
    return entry.isDirectory() ? walk(name) : [name];
  }).sort();
}
const json = file => JSON.parse(readFileSync(file, 'utf8').replace(/^\uFEFF/, ''));

export function discoverPages(root = path.join(web, 'src/features'), contract = path.join(web, 'contracts/openapi.json')) {
  const files = walk(root);
  const fileSet = new Set(files);
  const operations = contract && new Set(Object.values(json(contract).paths).flatMap(methods =>
    Object.values(methods).map(op => op.operationId).filter(Boolean)));
  const pages = [];
  const declaredModules = new Set();
  const keys = new Set();
  function add(page, dir) {
    const { key, scope, label, icon, policy, feature } = page;
    const id = scope + '/' + key;
    if (typeof key !== 'string' || !keyPattern.test(key) || !['tenant','platform'].includes(scope) ||
        typeof label !== 'string' || !label.trim() || typeof icon !== 'string' || !identifier.test(icon) ||
        typeof policy !== 'string' || feature !== undefined && !identifier.test(feature) || keys.has(id)) throw new Error('Invalid or duplicate console page: ' + id);
    keys.add(id);
    let module;
    if (!page.shell) {
      const file = path.resolve(dir, page.module);
      module = path.relative(root, file).split(path.sep).join('/');
      if (!fileSet.has(file) || !file.endsWith('.tsx') || typeof page.export !== 'string' || !identifier.test(page.export))
        throw new Error('Invalid page component: ' + id);
      declaredModules.add(file);
    }
    const actions = page.actions ?? [];
    if (new Set(actions.map(a => a.key)).size !== actions.length ||
        actions.some(a => !keyPattern.test(a.key) || !a.label || !a.operationIds?.length))
      throw new Error('Invalid page actions: ' + id);
    const readOperations = page.readOperations ?? [];
    for (const op of [...readOperations, ...actions.flatMap(a => a.operationIds)])
      if (operations && !operations.has(op)) throw new Error('Unknown operation on ' + id + ': ' + op);
    pages.push({ key, scope, label, icon, policy, feature, ownHeading: !!page.ownHeading, module, export: page.export, actions, readOperations, legacyAdditional: !!page.legacyAdditional });
  }
  for (const file of files.filter(f => f.endsWith('.pages.json')))
    for (const page of json(file)) add(page, path.dirname(file));
  for (const file of files.filter(f => f.endsWith('.page.tsx') && !declaredModules.has(f))) {
    const key = path.basename(file, '.page.tsx');
    add({ key, scope: 'tenant', label: key, policy: '@assignment', icon: 'FileText',
      module: path.basename(file), export: 'default' }, path.dirname(file));
  }
  pages.sort((a,b) => (a.scope + '/' + a.key).localeCompare(b.scope + '/' + b.key, 'en'));
  const version = createHash('sha256').update(JSON.stringify(pages)).digest('hex');
  return { version, pages };
}

export function consolePagesPlugin() {
  const id = 'virtual:console-pages';
  return {
    name: 'console-pages',
    resolveId(source) { if (source === id) return '\0' + id; },
    load(source) {
      if (source !== '\0' + id) return;
      const { pages, version } = discoverPages();
      const icons = [...new Set(pages.map(p => p.icon))].join(', ');
      const entries = pages.filter(p => p.module).map(p => {
        const specifier = JSON.stringify('/src/features/' + p.module);
        return '{ ...' + JSON.stringify(p) + ', icon: ' + p.icon + ', load: () => import(' + specifier +
          ').then(m => ({ default: m.' + p.export + ' })) }';
      });
      return 'import { ' + icons + ' } from "lucide-react";\nexport const manifestVersion = ' +
        JSON.stringify(version) + ';\nexport const pages = [' + entries.join(',\n') + '];';
    },
    configureServer(server) {
      server.watcher.on('all', (_event, file) => {
        if (!/(?:\.pages\.json|\.page\.tsx)$/.test(file)) return;
        const module = server.moduleGraph.getModuleById('\0' + id);
        if (module) server.moduleGraph.invalidateModule(module);
        server.ws.send({ type: 'full-reload' });
      });
    },
    generateBundle() {
      const manifest = discoverPages();
      for (const page of manifest.pages.filter(p => p.module)) {
        const id = path.join(web, 'src/features', page.module).split(path.sep).join('/');
        if (!this.getModuleInfo(id)?.exports.includes(page.export))
          this.error('Missing page component export: ' + page.module + '#' + page.export);
      }
      this.emitFile({ type: 'asset', fileName: 'console-pages.json', source: JSON.stringify(manifest) });
    },
  };
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const output = path.resolve(process.argv[2]);
  mkdirSync(path.dirname(output), { recursive: true });
  // MSBuild also runs before OpenAPI export. The host checks its actual endpoints at startup.
  const content = JSON.stringify(discoverPages(undefined, null));
  writeFileSync(output, content);
}
