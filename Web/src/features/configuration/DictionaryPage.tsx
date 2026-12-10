// 管理数据字典大类/小类联动分页、多列排序与增删改操作。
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

const SORTABLE_COLUMNS: readonly (readonly [string, string])[] = [
  ['sortOrder', '排序'],
  ['code', '编码'],
  ['label', '名称'],
  ['active', '状态'],
];

/**
 * 渲染字典大类与字典小类联动管理视图及字典 PDF 导出入口。
 */
export function DictionaryPage() {
  const { base, heading, editable, tenantPageHref } = useTenantWorkspace();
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
        setNotice('字典大类已创建。');
      } else if (typeEditor.id) {
        await updateTenantDictionaryType(base, typeEditor.id, body);
        setNotice('字典大类已更新。');
      }
      setTypeEditor(null);
      typesRes.reload();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : '保存失败。');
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
        setNotice('字典小类已创建。');
      } else if (itemEditor.id) {
        await updateTenantDictionaryItem(base, itemEditor.id, body);
        setNotice('字典小类已更新。');
      }
      setItemEditor(null);
      itemsRes.reload();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : '保存失败。');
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
            title={heading || '字典大类'}
            description="点击大类联动查询右侧字典小类。"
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
                  新增大类
                </Button>
              )
            }
          >
            <RecordsTable
              toolbar={<PageSearch search={typeSearch} label="大类名称或编码" />}
              resource={typesRes}
              name="字典大类"
              emptyText="暂无字典大类。"
              headers={['名称', '编码', '状态', '操作']}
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
                  {row.name}
                </Button>,
                row.code,
                <Badge variant="outline">{row.active ? '启用' : '停用'}</Badge>,
                <RowActions name={row.name}>
                  <DropdownMenuItem
                    onSelect={() => {
                      setSelectedType(row);
                      setItemPage(1);
                    }}
                  >
                    查看小类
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
                      编辑
                    </DropdownMenuItem>
                  )}
                  {editable && (
                    <DropdownMenuItem
                      onSelect={() => {
                        setError('');
                        setRemovingType(row);
                      }}
                    >
                      删除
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
            title={selectedType ? `字典小类 · ${selectedType.name}` : '字典小类'}
            description="点击排序按钮可叠加服务端多列排序。"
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
                  新增小类
                </Button>
              )
            }
          >
            {selectedType ? (
              <>
                <div className="mb-3 flex flex-wrap items-center gap-2">
                  <span className="text-xs text-muted-foreground">多列排序：</span>
                  {SORTABLE_COLUMNS.map(([col, label]) => (
                    <Button
                      key={col}
                      type="button"
                      size="sm"
                      variant="outline"
                      onClick={() => toggleSort(col)}
                    >
                      {label}
                      {sortBadge(col)}
                    </Button>
                  ))}
                </div>
                <RecordsTable
                  toolbar={<PageSearch search={itemSearch} label="小类名称/编码/值" />}
                  resource={itemsRes}
                  name="字典小类"
                  emptyText="当前大类下暂无小类。"
                  headers={['编码', '名称', '值', '排序', '状态', '操作']}
                  rows={itemsRes.data?.items ?? []}
                  render={(row) => [
                    row.code,
                    row.label,
                    row.value || '—',
                    row.sortOrder,
                    <Badge variant="outline">{row.active ? '启用' : '停用'}</Badge>,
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
                          编辑
                        </DropdownMenuItem>
                      )}
                      {editable && (
                        <DropdownMenuItem
                          onSelect={() => {
                            setError('');
                            setRemovingItem(row);
                          }}
                        >
                          删除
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
              <p className="text-sm text-muted-foreground">请先在左侧选择或新增一个字典大类。</p>
            )}
          </Panel>
        </div>
      </div>

      {typeEditor && (
        <AdminDialog
          title={typeEditor.isNew ? '新增字典大类' : '编辑字典大类'}
          busy={busy}
          onClose={() => setTypeEditor(null)}
        >
          {error && <ErrorAlert>{error}</ErrorAlert>}
          <form onSubmit={saveType} className="space-y-3">
            <Label>
              大类编码
              <Input
                required
                maxLength={64}
                value={typeEditor.code}
                onChange={(e) => setTypeEditor({ ...typeEditor, code: e.target.value })}
              />
            </Label>
            <Label>
              大类名称
              <Input
                required
                maxLength={100}
                value={typeEditor.name}
                onChange={(e) => setTypeEditor({ ...typeEditor, name: e.target.value })}
              />
            </Label>
            <Label>
              说明
              <Input
                maxLength={240}
                value={typeEditor.description}
                onChange={(e) => setTypeEditor({ ...typeEditor, description: e.target.value })}
              />
            </Label>
            <Label>
              排序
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
              已启用
            </Label>
            <Button type="submit" disabled={busy}>
              保存
            </Button>
          </form>
        </AdminDialog>
      )}
      {itemEditor && (
        <AdminDialog
          title={itemEditor.isNew ? '新增字典小类' : '编辑字典小类'}
          busy={busy}
          onClose={() => setItemEditor(null)}
        >
          {error && <ErrorAlert>{error}</ErrorAlert>}
          <form onSubmit={saveItem} className="space-y-3">
            <Label>
              小类编码
              <Input
                required
                maxLength={80}
                value={itemEditor.code}
                onChange={(e) => setItemEditor({ ...itemEditor, code: e.target.value })}
              />
            </Label>
            <Label>
              显示名称
              <Input
                required
                maxLength={120}
                value={itemEditor.label}
                onChange={(e) => setItemEditor({ ...itemEditor, label: e.target.value })}
              />
            </Label>
            <Label>
              扩展值
              <Input
                maxLength={240}
                value={itemEditor.value}
                onChange={(e) => setItemEditor({ ...itemEditor, value: e.target.value })}
              />
            </Label>
            <Label>
              排序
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
              已启用
            </Label>
            <Button type="submit" disabled={busy}>
              保存
            </Button>
          </form>
        </AdminDialog>
      )}
      {removingType && (
        <ConfirmDialog
          title={`删除字典大类「${removingType.name}」？`}
          description="大类下若仍有字典小类将无法删除。"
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
          title={`删除字典小类「${removingItem.label}」？`}
          description="删除后无法恢复。"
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
