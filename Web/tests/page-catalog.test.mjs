import assert from 'node:assert/strict';
import { mkdtempSync, writeFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { discoverPages } from '../page-catalog.mjs';

function fixture(t) {
  const root = mkdtempSync(join(tmpdir(), 'console-pages-'));
  t.after(() => rmSync(root, { recursive: true, force: true }));
  writeFileSync(join(root, 'ledger.page.tsx'), 'export default function Ledger() { return null; }');
  return root;
}

test('new page entry is discovered with a stable key and requires assignment', (t) => {
  const root = fixture(t);
  const { pages, version } = discoverPages(root);
  assert.equal(pages.length, 1);
  assert.equal(pages[0].key, 'ledger');
  assert.equal(pages[0].policy, '@assignment');
  assert.equal(pages[0].module, 'ledger.page.tsx');
  assert.equal(version, discoverPages(root).version);
  writeFileSync(join(root, 'totals.page.tsx'), 'export default function Totals() { return null; }');
  assert.notEqual(version, discoverPages(root).version);
});

test('duplicate page keys are rejected within a scope', (t) => {
  const root = fixture(t);
  const page = {
    key: 'ledger',
    scope: 'tenant',
    policy: '@owner',
    icon: 'FileText',
    label: 'Ledger',
    module: 'ledger.page.tsx',
    export: 'default',
  };
  writeFileSync(join(root, 'ledger.pages.json'), JSON.stringify([page, page]));
  assert.throws(() => discoverPages(root), /duplicate console page: tenant\/ledger/);
});

test('actions referencing unknown operations fail before publication', (t) => {
  const root = fixture(t);
  const page = {
    key: 'ledger',
    scope: 'tenant',
    policy: '@owner',
    icon: 'FileText',
    label: 'Ledger',
    module: 'ledger.page.tsx',
    export: 'default',
    actions: [{ key: 'edit', label: 'Edit', operationIds: ['unknownOperation'] }],
  };
  writeFileSync(join(root, 'ledger.pages.json'), JSON.stringify([page]));
  assert.throws(() => discoverPages(root), /Unknown operation on tenant\/ledger: unknownOperation/);
});
