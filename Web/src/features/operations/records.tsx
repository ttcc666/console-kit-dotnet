// 提供任务编辑和收件箱视图，并加载任务可选收件人。
import { type Dispatch, type SetStateAction, useId, useState } from 'react';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { Button } from '@/components/ui/button';
import { usePageActions } from '@/shared/page-actions';
import { ConfirmDialog, useTablePreferences, FetchState, Pager } from '@/shared/admin';
import { Label } from '@/components/ui/label';
import { Input } from '@/components/ui/input';
import { InputSuggestions } from '@/components/ui/input-suggestions';
import { Textarea } from '@/components/ui/textarea';
import { FieldSelect, FieldOption } from '@/components/console-fields';
import { operationPath, tenantFromBase } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { asError } from '@/shared/api/client';
import { useTenantWorkspace } from '@/shared/workspace-context';
import { RecordsPage, type RecordFieldsProps } from '@/shared/records/RecordsPage';
import {
  fetchJobRecipients,
  markAllTenantInboxRead,
  markTenantInboxItemRead,
  removeTenantInboxItem,
  removeTenantJob,
} from './api';
import { recordFields } from '@/shared/records/fields';
import { onOff, showTime, type RecordDraft, type RecordOptions, type RecordRow } from '@/shared/records/api';
import { JobHistory } from './audit-jobs';

const taskLabels: Record<string, string> = {
  notification: '站内通知',
  tenant_summary: '租户摘要',
  readiness_check: '就绪检查',
};
const misfireLabels: Record<string, string> = {
  coalesce: '合并补跑一次',
  skip: '跳过错过的任务',
};

function schedule(r: RecordRow) {
  return r.schedule_mode === 'cron'
    ? String(r.cron || '—') + ' · ' + String(r.time_zone || 'UTC')
    : '每 ' + String(r.minutes ?? '') + ' 分钟';
}

function JobRecipient({
  base,
  value,
  onChange,
}: {
  base: string;
  value: string;
  onChange: (id: string) => void;
}) {
  const id = useId();
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const { pageSize } = useTablePreferences();
  const tenant = tenantFromBase(base);
  const query = { q: search, page, pageSize, ...(value ? { selected: value } : {}) };
  const resource = useGeneratedResource(operationPath('jobRecipients', { tenant }, query), (signal) =>
    fetchJobRecipients(base, query, signal),
  );
  const { items = [], selected } = resource.data ?? {};
  return (
    <fieldset>
      <Label>
        搜索邮箱
        <Input
          value={search}
          maxLength={120}
          onChange={(event) => {
            setSearch(event.target.value);
            setPage(1);
          }}
        />
      </Label>
      <Label htmlFor={id}>收件成员</Label>
      <FieldSelect id={id} required value={value} onChange={(event) => onChange(event.target.value)}>
        <FieldOption value="">请选择</FieldOption>
        {value && !items.some((item) => item.id === value) && (
          <FieldOption value={value} disabled={selected?.active === false}>
            {selected?.name ?? value}
            {selected?.active === false ? '（已停用）' : ''}
          </FieldOption>
        )}
        {items.map((item) => (
          <FieldOption key={item.id} value={item.id}>
            {item.name}
          </FieldOption>
        ))}
      </FieldSelect>
      <FetchState resource={resource} />
      <Pager page={page} result={resource.data} select={setPage} busy={resource.busy} />
    </fieldset>
  );
}

function JobFields({
  base,
  editor,
  setEditor,
  options,
}: {
  base: string;
  editor: RecordDraft;
  setEditor: Dispatch<SetStateAction<RecordDraft | null>>;
  options: RecordOptions;
}) {
  const { name, input, check, set } = recordFields(editor, setEditor);
  const taskType = String(editor.taskType ?? 'notification');
  const scheduleMode = String(editor.scheduleMode ?? 'interval');
  const misfirePolicy = String(editor.misfirePolicy ?? 'coalesce');
  return (
    <>
      {name()}
      <Label>
        任务类型
        <FieldSelect value={taskType} onChange={(e) => set('taskType', e.target.value)}>
          {(options.taskTypes ?? []).map((value) => (
            <FieldOption key={value} value={value}>
              {taskLabels[value] ?? value}
            </FieldOption>
          ))}
        </FieldSelect>
      </Label>
      {taskType !== 'readiness_check' && (
        <JobRecipient
          base={base}
          value={String(editor.recipient ?? '')}
          onChange={(recipientId) => set('recipient', recipientId)}
        />
      )}
      {taskType === 'notification' && (
        <Label>
          内容
          <Textarea
            required
            maxLength={2000}
            value={String(editor.body ?? '')}
            onChange={(e) => set('body', e.target.value)}
          />
        </Label>
      )}
      <Label>
        调度方式
        <FieldSelect value={scheduleMode} onChange={(e) => set('scheduleMode', e.target.value)}>
          {(options.scheduleModes ?? []).map((value) => (
            <FieldOption key={value} value={value}>
              {({ interval: '固定间隔', cron: 'Cron 表达式' } as Record<string, string>)[value] ?? value}
            </FieldOption>
          ))}
        </FieldSelect>
      </Label>
      {scheduleMode === 'interval' ? (
        input('minutes', '间隔（分钟）', { type: 'number', min: 1, max: 43200, required: true })
      ) : (
        <>
          {input('cron', 'Cron（5 段）', { required: true, maxLength: 120, placeholder: '0 9 * * 1-5' })}
          {input('timeZone', 'IANA 时区', { required: true, maxLength: 80, list: 'job-time-zones' })}
          <InputSuggestions id="job-time-zones" values={options.timeZones ?? []} />
        </>
      )}
      <Label>
        错过调度
        <FieldSelect value={misfirePolicy} onChange={(e) => set('misfirePolicy', e.target.value)}>
          {(options.misfirePolicies ?? []).map((value) => (
            <FieldOption key={value} value={value}>
              {misfireLabels[value] ?? value}
            </FieldOption>
          ))}
        </FieldSelect>
      </Label>
      {input('alertEmail', '失败告警邮箱（可选）', {
        type: 'email',
        maxLength: 160,
        placeholder: 'ops@example.com',
      })}
      {check('enabled', '启用任务')}
    </>
  );
}

const jobs = {
  key: 'jobs',
  title: '定时任务',
  Fields: JobFields as unknown as NonNullable<React.ComponentType<RecordFieldsProps>>,
  prepare: (r: RecordRow | null) => ({
    name: r?.name ?? '',
    recipient: r?.recipient ?? '',
    body: r?.body ?? '',
    minutes: r?.minutes ?? 60,
    enabled: r?.enabled !== 0 && r?.enabled !== false,
    taskType: r?.task_type || 'notification',
    scheduleMode: r?.schedule_mode || 'interval',
    cron: r?.cron ?? '',
    timeZone: r?.time_zone || 'UTC',
    misfirePolicy: r?.misfire_policy || 'coalesce',
    alertEmail: r?.alert_email ?? '',
  }),
  columns: [
    {
      label: '类型',
      cell: (r: RecordRow) => taskLabels[String(r.task_type ?? '')] ?? String(r.task_type ?? ''),
    },
    { label: '调度', cell: (r: RecordRow) => schedule(r) },
    { label: '状态', cell: (r: RecordRow) => onOff(r.enabled) },
    { label: '下次执行', cell: (r: RecordRow) => showTime(r.due) },
  ],
  details: (r: RecordRow) => [
    ['类型', taskLabels[String(r.task_type ?? '')] ?? String(r.task_type ?? '')],
    ['调度', schedule(r)],
    ['状态', onOff(r.enabled)],
    ['下次执行', showTime(r.due)],
    ['错过调度', misfireLabels[String(r.misfire_policy ?? '')] ?? String(r.misfire_policy ?? '')],
    ['告警邮箱', String(r.alert_email || '未配置')],
    ['最近状态', String(r.last_status ?? '—')],
  ],
};

/**
 * 将任务列表、执行历史和编辑字段接入通用资源页。
 */
export function JobsPage() {
  const { base, heading, editable, t } = useTenantWorkspace();
  const can = usePageActions();
  const [row, setRow] = useState<RecordRow | null>(null);
  const [removing, setRemoving] = useState<RecordRow | null>(null);
  const [busy, setBusy] = useState(false);
  const [deleteError, setDeleteError] = useState('');
  return (
    <RecordsPage
      {...{ base, heading, editable, t }}
      record={jobs}
      toolbar={({ refresh }) => (
        <>
          {row && (
            <JobHistory
              base={base}
              row={row}
              editable={editable}
              onClose={() => setRow(null)}
              changed={refresh}
            />
          )}
          {removing && (
            <ConfirmDialog
              title={`删除定时任务「${removing.name}」？`}
              description="删除后该任务及其历史运行记录将永久移除。"
              busy={busy}
              error={deleteError}
              onClose={() => {
                setRemoving(null);
                setDeleteError('');
              }}
              onConfirm={async () => {
                setBusy(true);
                setDeleteError('');
                try {
                  await removeTenantJob(base, removing.id);
                  setRemoving(null);
                  refresh();
                } catch (e: unknown) {
                  setDeleteError(asError(e).message);
                } finally {
                  setBusy(false);
                }
              }}
            />
          )}
        </>
      )}
      rowActions={(r) => (
        <>
          {can('history') && <DropdownMenuItem onSelect={() => setRow(r)}>运行历史</DropdownMenuItem>}
          {editable && (
            <DropdownMenuItem
              onSelect={() => {
                setDeleteError('');
                setRemoving(r);
              }}
            >
              删除任务
            </DropdownMenuItem>
          )}
        </>
      )}
    />
  );
}

const inbox = {
  key: 'inbox',
  title: '记录',
  columns: [
    { label: '状态', cell: (r: RecordRow) => (r.seen ? '已读' : '未读') },
    { label: '发送时间', cell: (r: RecordRow) => showTime(r.at) },
  ],
  details: (r: RecordRow) => [
    ['状态', r.seen ? '已读' : '未读'],
    ['发送时间', showTime(r.at)],
    ['内容', String(r.body ?? '—')],
  ],
};

/**
 * 以只读记录列表展示通知，并提供将选中通知标记为已读的操作。
 */
export function InboxPage() {
  const { base, heading, t } = useTenantWorkspace();
  const can = usePageActions();
  return (
    <RecordsPage
      {...{ base, heading, t }}
      record={inbox}
      editable={false}
      toolbar={({ refresh }) =>
        can('read') && (
          <div className="actions">
            <Button
              type="button"
              variant="outline"
              onClick={async () => {
                await markAllTenantInboxRead(base);
                refresh();
              }}
            >
              全部标为已读
            </Button>
          </div>
        )
      }
      rowActions={(row, { busy, perform }) => (
        <>
          {!row.seen && can('read') && (
            <DropdownMenuItem
              disabled={busy}
              onSelect={() => perform(() => markTenantInboxItemRead(base, row.id))}
            >
              标为已读
            </DropdownMenuItem>
          )}
          <DropdownMenuItem
            disabled={busy}
            onSelect={() => perform(() => removeTenantInboxItem(base, row.id))}
          >
            删除
          </DropdownMenuItem>
        </>
      )}
    />
  );
}
