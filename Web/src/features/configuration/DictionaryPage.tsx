// 管理数据字典大类/小类联动分页、多列排序与增删改操作。
import {
  ArrowDown,
  ArrowUp,
  ArrowUpDown,
  Eye,
  Folder,
  FolderOpen,
  Pencil,
  Plus,
  Save,
  Trash2,
} from 'lucide-react';
import { type FormEvent, useEffect, useState } from 'react';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { ErrorAlert, FieldCheckbox, StatusAlert } from '@/components/console-fields';
import { DictionaryReport } from '@/features/files';
import {
  AdminDialog,
  ConfirmDialog,
  PageSearch,
  Pager,
  Panel,
  RecordsTable,
  RowActions,
  usePageSearch,
} from '@/shared/admin';
import { asError } from '@/shared/api/client';
import { queryParams } from '@/shared/api/contracts';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { useTenantWorkspace } from '@/shared/workspace-context';
import {
  createTenantDictionaryItem,
  createTenantDictionaryType,
  type DictionaryEntryItem,
  type DictionaryTypeItem,
  fetchDictionaryItems,
  fetchDictionaryTypes,
  removeTenantDictionaryItem,
  removeTenantDictionaryType,
  updateTenantDictionaryItem,
  updateTenantDictionaryType,
} from './api';

type SortSpec = { col: string; dir: 'asc' | 'desc' };

type TypeDraft = {
  id?: string;
  code: string;
  name: string;
  description: string;
  sortOrder: number;
  active: boolean;
  isNew: boolean;
};

type ItemDraft = {
  id?: string;
  code: string;
  label: string;
  value: string;
  sortOrder: number;
  active: boolean;
  isNew: boolean;
};

/**
 * 渲染字典大类与字典小类联动管理视图及字典 PDF 导出入口。
 */
export function DictionaryPage() {
  const { base, heading, editable, tenantPageHref, t } = useTenantWorkspace();
  const sortableColumns: readonly (readonly [string, string])[] = [
    ['sortOrder', t('configuration.common.sortOrder')],
    ['code', t('configuration.common.code')],
    ['label', t('configuration.common.name')],
    ['active', t('configuration.common.status')],
  ];
  const tenant = tenantFromBase(base);
  const [typePage, setTypePage] = useState(1);
  const [itemPage, setItemPage] = useState(1);
  const typeSearch = usePageSearch(typePage, setTypePage);
  const itemSearch = usePageSearch(itemPage, setItemPage);
  const [selectedType, setSelectedType] = useState<DictionaryTypeItem | null>(null);
  const [sorts, setSorts] = useState<SortSpec[]>([
    { col: 'sortOrder', dir: 'asc' },
    { col: 'code', dir: 'asc' },
  ]);
  const [typeEditor, setTypeEditor] = useState<TypeDraft | null>(null);
  const [itemEditor, setItemEditor] = useState<ItemDraft | null>(null);
  const [removingType, setRemovingType] = useState<DictionaryTypeItem | null>(null);
  const [removingItem, setRemovingItem] = useState<DictionaryEntryItem | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  const typesUrl = operationPath('listDictionaryTypes', { tenant }) + '?' + queryParams(typeSearch.params);
  const typesRes = useGeneratedResource(typesUrl, (signal) =>
    fetchDictionaryTypes(base, typeSearch.params, signal),
  );
  const types = typesRes.data?.items ?? [];

  useEffect(() => {
    if (!selectedType && types.length > 0) setSelectedType(types[0]);
  }, [types, selectedType]);

  const sortParam = sorts.map((s) => `${s.col}:${s.dir}`).join(',');
  const itemsQuery = selectedType ? { ...itemSearch.params, typeId: selectedType.id, sort: sortParam } : null;
  const itemsUrl = itemsQuery
    ? operationPath('listDictionaryItems', { tenant }) + '?' + queryParams(itemsQuery)
    : null;
  const itemsRes = useGeneratedResource(itemsUrl, (signal) =>
    fetchDictionaryItems(base, itemsQuery!, signal),
  );

  function toggleSort(col: string) {
    setSorts((prev) => {
      const idx = prev.findIndex((s) => s.col === col);
      if (idx === -1) return [...prev, { col, dir: 'asc' }];
      if (prev[idx].dir === 'asc') return prev.map((s, i) => (i === idx ? { ...s, dir: 'desc' } : s));
      return prev.filter((_, i) => i !== idx);
    });
    setItemPage(1);
  }

  function sortBadge(col: string) {
    const idx = sorts.findIndex((s) => s.col === col);
    if (idx === -1) return '';
    return ` (${idx + 1}:${sorts[idx].dir === 'asc' ? '↑' : '↓'})`;
  }

  async function saveType(e: FormEvent) {
    e.preventDefault();
    if (!typeEditor) return;
    setBusy(true);
    setError('');
    setNotice('');
    try {
      const body = {
        code: typeEditor.code,
        name: typeEditor.name,
        description: typeEditor.description || '',
        sortOrder: Number(typeEditor.sortOrder) || 0,
        active: typeEditor.active,
      };
      if (typeEditor.isNew) {
        await createTenantDictionaryType(base, body);
        setNotice(t('configuration.dictionary.typeCreated'));
      } else if (typeEditor.id) {
        await updateTenantDictionaryType(base, typeEditor.id, body);
        setNotice(t('configuration.dictionary.typeUpdated'));
      }
      setTypeEditor(null);
      typesRes.reload();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : t('configuration.common.saveFailed'));
    } finally {
      setBusy(false);
    }
  }

  async function saveItem(e: FormEvent) {
    e.preventDefault();
    if (!itemEditor || !selectedType) return;
    setBusy(true);
    setError('');
    setNotice('');
    try {
      const body = {
        typeId: selectedType.id,
        code: itemEditor.code,
        label: itemEditor.label,
        value: itemEditor.value || '',
        sortOrder: Number(itemEditor.sortOrder) || 0,
        active: itemEditor.active,
      };
      if (itemEditor.isNew) {
        await createTenantDictionaryItem(base, body);
        setNotice(t('configuration.dictionary.itemCreated'));
      } else if (itemEditor.id) {
        await updateTenantDictionaryItem(base, itemEditor.id, body);
        setNotice(t('configuration.dictionary.itemUpdated'));
      }
      setItemEditor(null);
      itemsRes.reload();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : t('configuration.common.saveFailed'));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-4">
      <DictionaryReport base={base} transfersHref={tenantPageHref('transfers')} />
      {error && !typeEditor && !itemEditor && !removingType && !removingItem && (
        <ErrorAlert>{error}</ErrorAlert>
      )}
      {notice && <StatusAlert>{notice}</StatusAlert>}
      <div className="grid gap-4 lg:grid-cols-12">
        <div className="lg:col-span-5">
          <Panel
            title={heading || t('configuration.dictionary.categories')}
            description={t('configuration.dictionary.categoryHint')}
            action={
              editable && (
                <Button
                  type="button"
                  size="sm"
                  onClick={() => {
                    setError('');
                    setTypeEditor({
                      code: '',
                      name: '',
                      description: '',
                      sortOrder: 0,
                      active: true,
                      isNew: true,
                    });
                  }}
                >
                  <Plus data-icon="inline-start" aria-hidden="true" />
                  {t('configuration.dictionary.addCategory')}
                </Button>
              )
            }
          >
            <RecordsTable
              toolbar={
                <PageSearch search={typeSearch} label={t('configuration.dictionary.categorySearch')} />
              }
              resource={typesRes}
              name={t('configuration.dictionary.categories')}
              emptyText={t('configuration.dictionary.noCategories')}
              headers={[
                t('configuration.common.name'),
                t('configuration.common.code'),
                t('configuration.common.status'),
                t('configuration.common.actions'),
              ]}
              rows={types}
              render={(row) => [
                <Button
                  type="button"
                  variant={selectedType?.id === row.id ? 'default' : 'ghost'}
                  size="sm"
                  onClick={() => {
                    setSelectedType(row);
                    setItemPage(1);
                  }}
                >
                  {selectedType?.id === row.id ? (
                    <FolderOpen data-icon="inline-start" aria-hidden="true" />
                  ) : (
                    <Folder data-icon="inline-start" aria-hidden="true" />
                  )}
                  {row.name}
                </Button>,
                row.code,
                <Badge variant="outline">
                  {row.active ? t('configuration.common.enabled') : t('configuration.common.disabled')}
                </Badge>,
                <RowActions name={row.name}>
                  <DropdownMenuItem
                    onSelect={() => {
                      setSelectedType(row);
                      setItemPage(1);
                    }}
                  >
                    <Eye aria-hidden="true" />
                    {t('configuration.dictionary.viewItems')}
                  </DropdownMenuItem>
                  {editable && (
                    <DropdownMenuItem
                      onSelect={() => {
                        setError('');
                        setTypeEditor({
                          id: row.id,
                          code: row.code,
                          name: row.name,
                          description: row.description ?? '',
                          sortOrder: row.sortOrder,
                          active: row.active,
                          isNew: false,
                        });
                      }}
                    >
                      <Pencil aria-hidden="true" />
                      {t('configuration.common.edit')}
                    </DropdownMenuItem>
                  )}
                  {editable && (
                    <DropdownMenuItem
                      onSelect={() => {
                        setError('');
                        setRemovingType(row);
                      }}
                    >
                      <Trash2 aria-hidden="true" />
                      {t('configuration.common.delete')}
                    </DropdownMenuItem>
                  )}
                </RowActions>,
              ]}
            />
            {typesRes.data && (
              <Pager page={typePage} result={typesRes.data} select={setTypePage} busy={typesRes.busy} />
            )}
          </Panel>
        </div>
        <div className="lg:col-span-7">
          <Panel
            title={
              selectedType
                ? `${t('configuration.dictionary.items')} · ${selectedType.name}`
                : t('configuration.dictionary.items')
            }
            description={t('configuration.dictionary.sortHint')}
            action={
              editable &&
              selectedType && (
                <Button
                  type="button"
                  size="sm"
                  onClick={() => {
                    setError('');
                    setItemEditor({
                      code: '',
                      label: '',
                      value: '',
                      sortOrder: 0,
                      active: true,
                      isNew: true,
                    });
                  }}
                >
                  <Plus data-icon="inline-start" aria-hidden="true" />
                  {t('configuration.dictionary.addItem')}
                </Button>
              )
            }
          >
            {selectedType ? (
              <>
                <div className="mb-3 flex flex-wrap items-center gap-2">
                  <span className="text-xs text-muted-foreground">
                    {t('configuration.dictionary.multiSort')}
                  </span>
                  {sortableColumns.map(([col, label]) => {
                    const activeSort = sorts.find((s) => s.col === col);
                    return (
                      <Button
                        key={col}
                        type="button"
                        size="sm"
                        variant="outline"
                        onClick={() => toggleSort(col)}
                      >
                        {activeSort ? (
                          activeSort.dir === 'asc' ? (
                            <ArrowUp data-icon="inline-start" aria-hidden="true" />
                          ) : (
                            <ArrowDown data-icon="inline-start" aria-hidden="true" />
                          )
                        ) : (
                          <ArrowUpDown data-icon="inline-start" aria-hidden="true" />
                        )}
                        {label}
                        {sortBadge(col)}
                      </Button>
                    );
                  })}
                </div>
                <RecordsTable
                  toolbar={
                    <PageSearch search={itemSearch} label={t('configuration.dictionary.itemSearch')} />
                  }
                  resource={itemsRes}
                  name={t('configuration.dictionary.items')}
                  emptyText={t('configuration.dictionary.noItems')}
                  headers={[
                    t('configuration.common.code'),
                    t('configuration.common.name'),
                    t('configuration.dictionary.value'),
                    t('configuration.common.sortOrder'),
                    t('configuration.common.status'),
                    t('configuration.common.actions'),
                  ]}
                  rows={itemsRes.data?.items ?? []}
                  render={(row) => [
                    row.code,
                    row.label,
                    row.value || '—',
                    row.sortOrder,
                    <Badge variant="outline">
                      {row.active ? t('configuration.common.enabled') : t('configuration.common.disabled')}
                    </Badge>,
                    <RowActions name={row.label}>
                      {editable && (
                        <DropdownMenuItem
                          onSelect={() => {
                            setError('');
                            setItemEditor({
                              id: row.id,
                              code: row.code,
                              label: row.label,
                              value: row.value ?? '',
                              sortOrder: row.sortOrder,
                              active: row.active,
                              isNew: false,
                            });
                          }}
                        >
                          <Pencil aria-hidden="true" />
                          {t('configuration.common.edit')}
                        </DropdownMenuItem>
                      )}
                      {editable && (
                        <DropdownMenuItem
                          onSelect={() => {
                            setError('');
                            setRemovingItem(row);
                          }}
                        >
                          <Trash2 aria-hidden="true" />
                          {t('configuration.common.delete')}
                        </DropdownMenuItem>
                      )}
                    </RowActions>,
                  ]}
                />
                {itemsRes.data && (
                  <Pager page={itemPage} result={itemsRes.data} select={setItemPage} busy={itemsRes.busy} />
                )}
              </>
            ) : (
              <p className="text-sm text-muted-foreground">{t('configuration.dictionary.selectCategory')}</p>
            )}
          </Panel>
        </div>
      </div>

      {typeEditor && (
        <AdminDialog
          title={
            typeEditor.isNew
              ? t('configuration.dictionary.addCategory')
              : t('configuration.dictionary.editCategory')
          }
          busy={busy}
          onClose={() => setTypeEditor(null)}
        >
          {error && <ErrorAlert>{error}</ErrorAlert>}
          <form onSubmit={saveType} className="space-y-3">
            <Label>
              {t('configuration.dictionary.categoryCode')}
              <Input
                required
                maxLength={64}
                value={typeEditor.code}
                onChange={(e) => setTypeEditor({ ...typeEditor, code: e.target.value })}
              />
            </Label>
            <Label>
              {t('configuration.dictionary.categoryName')}
              <Input
                required
                maxLength={100}
                value={typeEditor.name}
                onChange={(e) => setTypeEditor({ ...typeEditor, name: e.target.value })}
              />
            </Label>
            <Label>
              {t('configuration.common.description')}
              <Input
                maxLength={240}
                value={typeEditor.description}
                onChange={(e) => setTypeEditor({ ...typeEditor, description: e.target.value })}
              />
            </Label>
            <Label>
              {t('configuration.common.sortOrder')}
              <Input
                type="number"
                value={typeEditor.sortOrder}
                onChange={(e) => setTypeEditor({ ...typeEditor, sortOrder: Number(e.target.value) })}
              />
            </Label>
            <Label className="check">
              <FieldCheckbox
                checked={typeEditor.active}
                onChange={(e) => setTypeEditor({ ...typeEditor, active: e.target.checked })}
              />
              {t('configuration.common.enabled')}
            </Label>
            <Button type="submit" disabled={busy}>
              <Save data-icon="inline-start" aria-hidden="true" />
              {t('configuration.common.save')}
            </Button>
          </form>
        </AdminDialog>
      )}
      {itemEditor && (
        <AdminDialog
          title={
            itemEditor.isNew ? t('configuration.dictionary.addItem') : t('configuration.dictionary.editItem')
          }
          busy={busy}
          onClose={() => setItemEditor(null)}
        >
          {error && <ErrorAlert>{error}</ErrorAlert>}
          <form onSubmit={saveItem} className="space-y-3">
            <Label>
              {t('configuration.dictionary.itemCode')}
              <Input
                required
                maxLength={80}
                value={itemEditor.code}
                onChange={(e) => setItemEditor({ ...itemEditor, code: e.target.value })}
              />
            </Label>
            <Label>
              {t('configuration.dictionary.displayName')}
              <Input
                required
                maxLength={120}
                value={itemEditor.label}
                onChange={(e) => setItemEditor({ ...itemEditor, label: e.target.value })}
              />
            </Label>
            <Label>
              {t('configuration.dictionary.value')}
              <Input
                maxLength={240}
                value={itemEditor.value}
                onChange={(e) => setItemEditor({ ...itemEditor, value: e.target.value })}
              />
            </Label>
            <Label>
              {t('configuration.common.sortOrder')}
              <Input
                type="number"
                value={itemEditor.sortOrder}
                onChange={(e) => setItemEditor({ ...itemEditor, sortOrder: Number(e.target.value) })}
              />
            </Label>
            <Label className="check">
              <FieldCheckbox
                checked={itemEditor.active}
                onChange={(e) => setItemEditor({ ...itemEditor, active: e.target.checked })}
              />
              {t('configuration.common.enabled')}
            </Label>
            <Button type="submit" disabled={busy}>
              <Save data-icon="inline-start" aria-hidden="true" />
              {t('configuration.common.save')}
            </Button>
          </form>
        </AdminDialog>
      )}
      {removingType && (
        <ConfirmDialog
          title={`${t('configuration.dictionary.deleteCategory')} “${removingType.name}”?`}
          description={t('configuration.dictionary.categoryHasItems')}
          busy={busy}
          error={error}
          onClose={() => {
            setRemovingType(null);
            setError('');
          }}
          onConfirm={async () => {
            setBusy(true);
            setError('');
            try {
              await removeTenantDictionaryType(base, removingType.id);
              if (selectedType?.id === removingType.id) setSelectedType(null);
              setRemovingType(null);
              typesRes.reload();
            } catch (err: unknown) {
              setError(asError(err).message);
            } finally {
              setBusy(false);
            }
          }}
        />
      )}
      {removingItem && (
        <ConfirmDialog
          title={`${t('configuration.dictionary.deleteItem')} “${removingItem.label}”?`}
          description={t('configuration.common.cannotUndo')}
          busy={busy}
          error={error}
          onClose={() => {
            setRemovingItem(null);
            setError('');
          }}
          onConfirm={async () => {
            setBusy(true);
            setError('');
            try {
              await removeTenantDictionaryItem(base, removingItem.id);
              setRemovingItem(null);
              itemsRes.reload();
            } catch (err: unknown) {
              setError(asError(err).message);
            } finally {
              setBusy(false);
            }
          }}
        />
      )}
    </div>
  );
}
