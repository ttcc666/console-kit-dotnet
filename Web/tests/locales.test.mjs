import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { discoverPages } from '../page-catalog.mjs';

const localesRoot = join(dirname(fileURLToPath(import.meta.url)), '..', 'src', 'locales');
const baseLocale = 'zh-CN';

function extractPlaceholders(text) {
  return [...new Set([...text.matchAll(/\{\{[^}]+\}\}/g)].map((m) => m[0]))].sort();
}

function assertNoDuplicateTopLevelKeys(raw, fileLabel) {
  const keys = [];
  for (const match of raw.matchAll(/^\s*"((?:[^"\\]|\\.)*)"\s*:/gm)) {
    keys.push(JSON.parse(`"${match[1]}"`));
  }
  const seen = new Set();
  for (const key of keys) {
    assert.equal(seen.has(key), false, `${fileLabel}: duplicate key "${key}"`);
    seen.add(key);
  }
}

test('all locale packs keep identical namespaces, keys, placeholders, and registry entries', () => {
  const localeDirs = readdirSync(localesRoot, { withFileTypes: true })
    .filter((entry) => entry.isDirectory())
    .map((entry) => entry.name)
    .sort();
  assert.ok(localeDirs.includes(baseLocale), `missing base locale ${baseLocale}`);

  const registrySource = readFileSync(join(localesRoot, 'index.ts'), 'utf8');
  for (const locale of localeDirs) {
    assert.ok(
      registrySource.includes(`'${locale}':`),
      `src/locales/index.ts must register locale '${locale}'`,
    );
  }

  const baseFiles = readdirSync(join(localesRoot, baseLocale))
    .filter((file) => file.endsWith('.json'))
    .sort();

  for (const locale of localeDirs) {
    const files = readdirSync(join(localesRoot, locale))
      .filter((file) => file.endsWith('.json'))
      .sort();
    assert.deepEqual(files, baseFiles, `${locale}: namespace files mismatch`);
  }

  for (const file of baseFiles) {
    const baseRaw = readFileSync(join(localesRoot, baseLocale, file), 'utf8');
    assertNoDuplicateTopLevelKeys(baseRaw, `${baseLocale}/${file}`);
    const baseJson = JSON.parse(baseRaw);
    const baseKeys = Object.keys(baseJson).sort();

    for (const locale of localeDirs) {
      if (locale === baseLocale) continue;
      const raw = readFileSync(join(localesRoot, locale, file), 'utf8');
      assertNoDuplicateTopLevelKeys(raw, `${locale}/${file}`);
      const json = JSON.parse(raw);
      assert.deepEqual(Object.keys(json).sort(), baseKeys, `${locale}/${file}: keys mismatch`);

      for (const key of baseKeys) {
        assert.deepEqual(
          extractPlaceholders(json[key]),
          extractPlaceholders(baseJson[key]),
          `${locale}/${file} "${key}": placeholders mismatch`,
        );
      }
    }
  }

  const { pages } = discoverPages();
  const srcRoot = join(localesRoot, '..');
  const sourceFiles = [];
  const walkSource = (dir) => {
    for (const entry of readdirSync(dir, { withFileTypes: true })) {
      const full = join(dir, entry.name);
      if (entry.isDirectory()) {
        if (entry.name !== 'locales' && entry.name !== 'generated') walkSource(full);
      } else if (/\.(ts|tsx)$/.test(entry.name)) {
        sourceFiles.push(full);
      }
    }
  };
  walkSource(srcRoot);

  const prefixes = [
    ['features/tenancy/', 'tenancy.'],
    ['features/configuration/', 'configuration.'],
    ['features/files/', 'files.'],
    ['features/operations/', 'operations.'],
    ['features/integrations/', 'integrations.'],
    ['features/realtime/', 'realtime.'],
    ['features/auth/', 'auth.'],
  ];

  for (const locale of localeDirs) {
    const consoleJson = JSON.parse(readFileSync(join(localesRoot, locale, 'console.json'), 'utf8'));
    const allConsoleKeys = {};
    for (const file of baseFiles) {
      if (file === 'errors.json') continue;
      Object.assign(allConsoleKeys, JSON.parse(readFileSync(join(localesRoot, locale, file), 'utf8')));
    }
    for (const page of pages) {
      const navKey = `nav.${page.key === 'overview' ? 'dashboard' : page.key}`;
      assert.ok(
        navKey in consoleJson,
        `${locale}/console.json must provide navigation translation "${navKey}" for page "${page.scope}/${page.key}"`,
      );
      for (const action of page.actions ?? []) {
        const actionKey = `pageAction.${page.key}.${action.key}`;
        assert.ok(
          actionKey in consoleJson,
          `${locale}/console.json must provide action translation "${actionKey}" for page "${page.scope}/${page.key}"`,
        );
      }
    }
    for (const file of sourceFiles) {
      const rel = file.slice(srcRoot.length + 1).replaceAll('\\', '/');
      const prefix = prefixes.find(([dir]) => rel.startsWith(dir))?.[1] ?? null;
      const content = readFileSync(file, 'utf8');
      for (const match of content.matchAll(
        /(?:\b(?:t|tt|translate|local)|i18n\.t)(?:\?\.)?\(\s*(['"])([a-zA-Z0-9_.-]+)\1/g,
      )) {
        const key = match[2];
        if (key === 'console' || key === 'errors') continue;
        const found = key in allConsoleKeys || (prefix && `${prefix}${key}` in allConsoleKeys);
        assert.ok(found, `${locale}: missing key "${key}" referenced in ${rel}`);
      }
    }
  }
});
