import { useState } from 'react';
import { operationPath } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { FetchState, Panel } from '@/shared/admin';
import { ErrorAlert, FieldCheckbox, StatusAlert } from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Badge } from '@/components/ui/badge';
import {
  fetchApiEndpoints,
  saveApiEndpointLogConfig,
  syncBackendApiEndpoints,
  type ApiLogConfigInput,
} from './api';

export default function ApiEndpointsPage() {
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
      setNotice(`已从后端路由表同步 ${res.updated} 个接口。`);
      resource.reload();
    } catch (e) {
      setError(e instanceof Error ? e.message : '同步接口失败。');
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
      setError(e instanceof Error ? e.message : '更新接口日志配置失败。');
    } finally {
      setBusy(false);
    }
  }

  return (
    <Panel
      title="接口管理"
      description="从服务端路由表一键同步全部接口，按模块树形展示，支持配置操作日志开关及请求/响应参数记录。"
      action={
        <Button type="button" disabled={busy} onClick={syncApis}>
          同步后端接口
        </Button>
      }
    >
      {error && <ErrorAlert>{error}</ErrorAlert>}
      {notice && <StatusAlert>{notice}</StatusAlert>}
      <div className="mb-4 max-w-sm">
        <Input
          placeholder="搜索路径、分组或 operationId..."
          value={q}
          onChange={(e) => setQ(e.target.value)}
        />
      </div>
      <FetchState
        resource={resource}
        empty={!groups.length}
        emptyText="尚未同步接口，请点击右上角「同步后端接口」。"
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
                  <span>
                    {isClosed ? '▸ ' : '▾ '}
                    {g.groupName}
                  </span>
                  <Badge variant="outline">{g.items.length} 个接口</Badge>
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
                            操作日志
                          </Label>
                          <Label className="check flex items-center gap-1">
                            <FieldCheckbox
                              checked={!!item.logRequest}
                              disabled={busy}
                              onChange={(e) => toggleFlag(item.id, { logRequest: e.target.checked })}
                            />
                            记录请求参数
                          </Label>
                          <Label className="check flex items-center gap-1">
                            <FieldCheckbox
                              checked={!!item.logResponse}
                              disabled={busy}
                              onChange={(e) => toggleFlag(item.id, { logResponse: e.target.checked })}
                            />
                            记录响应结果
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
