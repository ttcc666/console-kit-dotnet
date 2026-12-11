import { ChevronRight, RefreshCw } from 'lucide-react';
import { useState } from 'react';
import { operationPath } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { FetchState, Panel } from '@/shared/admin';
import { ErrorAlert, FieldCheckbox, StatusAlert } from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Badge } from '@/components/ui/badge';
import { useWorkspace } from '@/shared/workspace-context';
import {
  fetchApiEndpoints,
  saveApiEndpointLogConfig,
  syncBackendApiEndpoints,
  type ApiLogConfigInput,
} from './api';

export default function ApiEndpointsPage() {
  const { t } = useWorkspace();
  const [q, setQ] = useState('');
  const [collapsed, setCollapsed] = useState<Record<string, boolean>>({});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  const query = q.trim() ? { q: q.trim() } : {};
  const resource = useGeneratedResource(
    operationPath('listApiEndpoints', undefined, q.trim() ? query : undefined),
    (signal) => fetchApiEndpoints(query, signal),
  );
  const groups = resource.data?.groups ?? [];

  async function syncApis() {
    setBusy(true);
    setError('');
    setNotice('');
    try {
      const res = await syncBackendApiEndpoints();
      setNotice(
        `${t('configuration.apiEndpoints.syncedPrefix')} ${res.updated} ${t('configuration.apiEndpoints.syncedSuffix')}`,
      );
      resource.reload();
    } catch (e) {
      setError(e instanceof Error ? e.message : t('configuration.apiEndpoints.syncFailed'));
    } finally {
      setBusy(false);
    }
  }

  async function toggleFlag(id: string, patch: ApiLogConfigInput) {
    setBusy(true);
    setError('');
    try {
      await saveApiEndpointLogConfig(id, patch);
      resource.reload();
    } catch (e) {
      setError(e instanceof Error ? e.message : t('configuration.apiEndpoints.updateLogFailed'));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Panel
      title={t('configuration.apiEndpoints.title')}
      description={t('configuration.apiEndpoints.description')}
      action={
        <Button type="button" disabled={busy} onClick={syncApis}>
          <RefreshCw data-icon="inline-start" aria-hidden="true" />
          {t('configuration.apiEndpoints.sync')}
        </Button>
      }
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {notice && <StatusAlert>{notice}</StatusAlert>}
      <div className="mb-4 max-w-sm">
        <Input
          placeholder={t('configuration.apiEndpoints.search')}
          value={q}
          onChange={(e) => setQ(e.target.value)}
        />
      </div>
      <FetchState
        resource={resource}
        empty={!groups.length}
        emptyText={t('configuration.apiEndpoints.empty')}
      >
        <div className="space-y-3">
          {groups.map((g) => {
            const isClosed = !!collapsed[g.groupName];
            return (
              <div key={g.groupName} className="rounded-lg border">
                <Button
                  type="button"
                  variant="ghost"
                  className="flex h-auto w-full items-center justify-between rounded-none bg-muted/40 px-3 py-2 text-left text-sm font-medium"
                  onClick={() => setCollapsed((prev) => ({ ...prev, [g.groupName]: !isClosed }))}
                >
                  <span className="flex items-center gap-2">
                    <ChevronRight
                      className={isClosed ? 'transition-transform' : 'rotate-90 transition-transform'}
                      aria-hidden="true"
                    />
                    {g.groupName}
                  </span>
                  <Badge variant="outline">
                    {g.items.length} {t('configuration.apiEndpoints.endpointCount')}
                  </Badge>
                </Button>
                {!isClosed && (
                  <div className="divide-y">
                    {g.items.map((item) => (
                      <div
                        key={item.id}
                        className="flex flex-wrap items-center justify-between gap-2 px-3 py-2 text-sm"
                      >
                        <div className="flex min-w-0 flex-wrap items-center gap-2">
                          <Badge variant="secondary">{item.method}</Badge>
                          <code className="text-xs break-all">{item.route}</code>
                          {item.operationId && (
                            <span className="text-xs text-muted-foreground">({item.operationId})</span>
                          )}
                        </div>
                        <div className="flex flex-wrap items-center gap-3 text-xs">
                          <Label className="check flex items-center gap-1">
                            <FieldCheckbox
                              checked={!!item.logEnabled}
                              disabled={busy}
                              onChange={(e) => toggleFlag(item.id, { logEnabled: e.target.checked })}
                            />
                            {t('configuration.apiEndpoints.operationLog')}
                          </Label>
                          <Label className="check flex items-center gap-1">
                            <FieldCheckbox
                              checked={!!item.logRequest}
                              disabled={busy}
                              onChange={(e) => toggleFlag(item.id, { logRequest: e.target.checked })}
                            />
                            {t('configuration.apiEndpoints.logRequest')}
                          </Label>
                          <Label className="check flex items-center gap-1">
                            <FieldCheckbox
                              checked={!!item.logResponse}
                              disabled={busy}
                              onChange={(e) => toggleFlag(item.id, { logResponse: e.target.checked })}
                            />
                            {t('configuration.apiEndpoints.logResponse')}
                          </Label>
                        </div>
                      </div>
                    ))}
                  </div>
                )}
              </div>
            );
          })}
        </div>
      </FetchState>
    </Panel>
  );
}
