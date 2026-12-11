import { ChevronRight, Flame, Globe, Power, RefreshCw, Star } from 'lucide-react';
import { useState } from 'react';
import { operationPath } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { Pager, PageSearch, Panel, RecordsTable, RowActions, usePageSearch } from '@/shared/admin';
import { ErrorAlert, FieldOption, FieldSelect, StatusAlert } from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { useWorkspace } from '@/shared/workspace-context';
import { Badge } from '@/components/ui/badge';
import {
  fetchRegions,
  patchRegion,
  syncAllRegions,
  type ListRegionsParams,
  type RegionUpdateInput,
} from './api';

export default function RegionsPage() {
  const { t } = useWorkspace();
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
      setNotice(t('configuration.regions.statusUpdated'));
      resource.reload();
    } catch (e) {
      setError(e instanceof Error ? e.message : t('configuration.common.updateFailed'));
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
      setNotice(
        `${t('configuration.regions.syncedPrefix')} ${res.synced} ${t('configuration.regions.recordsSuffix')} ${res.source}).`,
      );
      setPage(1);
      resource.reload();
    } catch (e) {
      setError(e instanceof Error ? e.message : t('configuration.regions.syncFailed'));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Panel
      title={t('configuration.regions.title')}
      description={t('configuration.regions.description')}
      action={
        <Button type="button" disabled={busy} onClick={syncAll}>
          <RefreshCw data-icon="inline-start" aria-hidden="true" />
          {t('configuration.regions.syncNational')}
        </Button>
      }
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {notice && <StatusAlert>{notice}</StatusAlert>}
      <div className="mb-3 flex flex-wrap items-end gap-3">
        <PageSearch search={search} label={t('configuration.regions.search')} />
        <FieldSelect
          value={level}
          onChange={(e) => {
            setLevel(e.target.value);
            setParentCode(null);
            setPage(1);
          }}
        >
          <FieldOption value="">{t('configuration.regions.allLevels')}</FieldOption>
          <FieldOption value="1">{t('configuration.regions.province')}</FieldOption>
          <FieldOption value="2">{t('configuration.regions.city')}</FieldOption>
          <FieldOption value="3">{t('configuration.regions.district')}</FieldOption>
        </FieldSelect>
        <Button
          type="button"
          variant={hotOnly ? 'default' : 'outline'}
          onClick={() => {
            setHotOnly((v) => !v);
            setPage(1);
          }}
        >
          <Flame data-icon="inline-start" aria-hidden="true" />
          {hotOnly ? t('configuration.regions.hotOnly') : t('configuration.regions.filterPopular')}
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
            <Globe data-icon="inline-start" aria-hidden="true" />
            {t('configuration.regions.allRegions')}
          </Button>
        )}
      </div>
      <RecordsTable
        resource={resource}
        name={t('configuration.regions.title')}
        emptyText={t('configuration.regions.empty')}
        headers={[
          t('configuration.regions.areaCode'),
          t('configuration.common.name'),
          t('configuration.regions.level'),
          t('configuration.regions.parentCode'),
          t('configuration.regions.popular'),
          t('configuration.common.status'),
          t('configuration.common.actions'),
        ]}
        rows={resource.data?.items ?? []}
        render={(row) => [
          row.code,
          row.name,
          {
            1: t('configuration.regions.province'),
            2: t('configuration.regions.city'),
            3: t('configuration.regions.district'),
          }[row.level] ?? `${row.level}`,
          row.parentCode || '—',
          <Badge variant={row.hot ? 'default' : 'outline'}>
            {row.hot ? t('configuration.regions.popular') : t('configuration.regions.standard')}
          </Badge>,
          <Badge variant="outline">
            {row.enabled ? t('configuration.common.enabled') : t('configuration.common.disabled')}
          </Badge>,
          <RowActions name={row.name}>
            {row.level < 3 && (
              <DropdownMenuItem
                onSelect={() => {
                  setParentCode(row.code);
                  setLevel('');
                  setPage(1);
                }}
              >
                <ChevronRight aria-hidden="true" />
                {t('configuration.regions.viewChildren')}
              </DropdownMenuItem>
            )}
            <DropdownMenuItem
              disabled={busy}
              onSelect={() => toggleRegion(row.code, { enabled: !row.enabled })}
            >
              <Power aria-hidden="true" />
              {row.enabled ? t('configuration.regions.disable') : t('configuration.regions.enable')}
            </DropdownMenuItem>
            <DropdownMenuItem disabled={busy} onSelect={() => toggleRegion(row.code, { hot: !row.hot })}>
              <Star aria-hidden="true" />
              {row.hot ? t('configuration.regions.removePopular') : t('configuration.regions.markPopular')}
            </DropdownMenuItem>
          </RowActions>,
        ]}
      />
      {resource.data && <Pager page={page} result={resource.data} select={setPage} busy={resource.busy} />}
    </Panel>
  );
}
