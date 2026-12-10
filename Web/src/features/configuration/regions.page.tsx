import { useState } from 'react';
import { operationPath } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { Pager, PageSearch, Panel, RecordsTable, RowActions, usePageSearch } from '@/shared/admin';
import { ErrorAlert, FieldOption, FieldSelect, StatusAlert } from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { Badge } from '@/components/ui/badge';
import {
  fetchRegions,
  patchRegion,
  syncAllRegions,
  type ListRegionsParams,
  type RegionUpdateInput,
} from './api';

const levelLabels: Record<number, string> = { 1: '省/直辖市', 2: '市', 3: '区/县' };

export default function RegionsPage() {
  const [page, setPage] = useState(1);
  const [level, setLevel] = useState('');
  const [hotOnly, setHotOnly] = useState(false);
  const [parentCode, setParentCode] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const search = usePageSearch(page, setPage);

  const regionParams: ListRegionsParams = {
    ...search.params,
    ...(level ? { level: Number(level) } : {}),
    ...(hotOnly ? { hotOnly: true } : {}),
    ...(parentCode !== null ? { parentCode } : {}),
  };

  const resource = useGeneratedResource(operationPath('listRegions', undefined, regionParams), (signal) =>
    fetchRegions(regionParams, signal),
  );

  async function toggleRegion(code: string, patch: RegionUpdateInput) {
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await patchRegion(code, patch);
      setNotice('地区状态已更新。');
      resource.reload();
    } catch (e) {
      setError(e instanceof Error ? e.message : '更新失败。');
    } finally {
      setBusy(false);
    }
  }

  async function syncAll() {
    setBusy(true);
    setError('');
    setNotice('');
    try {
      const res = await syncAllRegions();
      setNotice(`已同步全国行政区划数据 ${res.synced} 条（来源：${res.source}）。`);
      setPage(1);
      resource.reload();
    } catch (e) {
      setError(e instanceof Error ? e.message : '同步失败。');
    } finally {
      setBusy(false);
    }
  }

  return (
    <Panel
      title="地区管理"
      description="管理全国行政区划地区数据，支持启停、设置热门地区及一键同步。"
      action={
        <Button type="button" disabled={busy} onClick={syncAll}>
          一键同步全国行政区划
        </Button>
      }
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {notice && <StatusAlert>{notice}</StatusAlert>}
      <div className="mb-3 flex flex-wrap items-end gap-3">
        <PageSearch search={search} label="地区名称或区划代码" />
        <FieldSelect
          value={level}
          onChange={(e) => {
            setLevel(e.target.value);
            setParentCode(null);
            setPage(1);
          }}
        >
          <FieldOption value="">全部层级</FieldOption>
          <FieldOption value="1">省/直辖市</FieldOption>
          <FieldOption value="2">市</FieldOption>
          <FieldOption value="3">区/县</FieldOption>
        </FieldSelect>
        <Button
          type="button"
          variant={hotOnly ? 'default' : 'outline'}
          onClick={() => {
            setHotOnly((v) => !v);
            setPage(1);
          }}
        >
          {hotOnly ? '仅看热门地区' : '筛选热门地区'}
        </Button>
        {parentCode !== null && (
          <Button
            type="button"
            variant="outline"
            onClick={() => {
              setParentCode(null);
              setPage(1);
            }}
          >
            返回全部地区
          </Button>
        )}
      </div>
      <RecordsTable
        resource={resource}
        name="地区"
        emptyText="暂无地区数据，请点击右上角「一键同步全国行政区划」。"
        headers={['区划代码', '名称', '层级', '上级代码', '热门', '状态', '操作']}
        rows={resource.data?.items ?? []}
        render={(row) => [
          row.code,
          row.name,
          levelLabels[row.level] ?? `${row.level} 级`,
          row.parentCode || '—',
          <Badge variant={row.hot ? 'default' : 'outline'}>{row.hot ? '热门' : '普通'}</Badge>,
          <Badge variant="outline">{row.enabled ? '已启用' : '已停用'}</Badge>,
          <RowActions name={row.name}>
            {row.level < 3 && (
              <DropdownMenuItem
                onSelect={() => {
                  setParentCode(row.code);
                  setLevel('');
                  setPage(1);
                }}
              >
                查看下级地区
              </DropdownMenuItem>
            )}
            <DropdownMenuItem
              disabled={busy}
              onSelect={() => toggleRegion(row.code, { enabled: !row.enabled })}
            >
              {row.enabled ? '禁用地区' : '启用地区'}
            </DropdownMenuItem>
            <DropdownMenuItem disabled={busy} onSelect={() => toggleRegion(row.code, { hot: !row.hot })}>
              {row.hot ? '取消热门' : '设为热门'}
            </DropdownMenuItem>
          </RowActions>,
        ]}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} busy={resource.busy} />}
    </Panel>
  );
}
