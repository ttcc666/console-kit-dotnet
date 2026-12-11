// 提供任务编辑和收件箱视图，并加载任务可选收件人。
import { Check, CheckCheck, History, Trash2 } from 'lucide-react';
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
import { type Translator, useTenantWorkspace } from '@/shared/workspace-context';
import { RecordsPage, type RecordFieldsProps } from '@/shared/records/RecordsPage';
import {
  fetchJobRecipients,
  markAllTenantInboxRead,
  markTenantInboxItemRead,
  removeTenantInboxItem,
  removeTenantJob,
} from './api';
import { recordFields } from '@/shared/records/fields';
import { showTime, type RecordDraft, type RecordOptions, type RecordRow } from '@/shared/records/api';
import { JobHistory } from './audit-jobs';

function taskLabel(value: string, t: Translator) {
  const labels: Record<string, string> = {
    notification: t('operations.task.notification'),
    tenant_summary: t('operations.task.tenant_summary'),
    readiness_check: t('operations.task.readiness_check'),
  };
  return labels[value] ?? value;
}

function misfireLabel(value: string, t: Translator) {
  const labels: Record<string, string> = {
    coalesce: t('operations.misfire.coalesce'),
    skip: t('operations.misfire.skip'),
  };
  return labels[value] ?? value;
}

function schedule(r: RecordRow, t: Translator) {
  return r.schedule_mode === 'cron'
    ? String(r.cron || '—') + ' · ' + String(r.time_zone || 'UTC')
    : t('operations.schedule.minutes', { minutes: String(r.minutes ?? '') });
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
  const { t } = useTenantWorkspace();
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
        {t('operations.recipient.search_email')}
        <Input
          value={search}
          maxLength={120}
          onChange={(event) => {
            setSearch(event.target.value);
            setPage(1);
          }}
        />
      </Label>
      <Label htmlFor={id}>{t('operations.recipient.member')}</Label>
      <FieldSelect id={id} required value={value} onChange={(event) => onChange(event.target.value)}>
        <FieldOption value="">{t('operations.select')}</FieldOption>
        {value && !items.some((item) => item.id === value) && (
          <FieldOption value={value} disabled={selected?.active === false}>
            {selected?.name ?? value}
            {selected?.active === false ? t('operations.inactive_suffix') : ''}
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
  const { t } = useTenantWorkspace();
  const { name, input, check, set } = recordFields(editor, setEditor, t);
  const taskType = String(editor.taskType ?? 'notification');
  const scheduleMode = String(editor.scheduleMode ?? 'interval');
  const misfirePolicy = String(editor.misfirePolicy ?? 'coalesce');
  return (
    <>
      {name()}
      <Label>
        {t('operations.task_type')}
        <FieldSelect value={taskType} onChange={(e) => set('taskType', e.target.value)}>
          {(options.taskTypes ?? []).map((value) => (
            <FieldOption key={value} value={value}>
              {taskLabel(value, t)}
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
          {t('operations.content')}
          <Textarea
            required
            maxLength={2000}
            value={String(editor.body ?? '')}
            onChange={(e) => set('body', e.target.value)}
          />
        </Label>
      )}
      <Label>
        {t('operations.schedule_mode')}
        <FieldSelect value={scheduleMode} onChange={(e) => set('scheduleMode', e.target.value)}>
          {(options.scheduleModes ?? []).map((value) => (
            <FieldOption key={value} value={value}>
              {value === 'interval'
                ? t('operations.schedule.interval')
                : value === 'cron'
                  ? t('operations.schedule.cron')
                  : value}
            </FieldOption>
          ))}
        </FieldSelect>
      </Label>
      {scheduleMode === 'interval' ? (
        input('minutes', t('operations.interval_minutes'), {
          type: 'number',
          min: 1,
          max: 43200,
          required: true,
        })
      ) : (
        <>
          {input('cron', t('operations.cron_five_parts'), {
            required: true,
            maxLength: 120,
            placeholder: '0 9 * * 1-5',
          })}
          {input('timeZone', t('operations.iana_timezone'), {
            required: true,
            maxLength: 80,
            list: 'job-time-zones',
          })}
          <InputSuggestions id="job-time-zones" values={options.timeZones ?? []} />
        </>
      )}
      <Label>
        {t('operations.misfire_policy')}
        <FieldSelect value={misfirePolicy} onChange={(e) => set('misfirePolicy', e.target.value)}>
          {(options.misfirePolicies ?? []).map((value) => (
            <FieldOption key={value} value={value}>
              {misfireLabel(value, t)}
            </FieldOption>
          ))}
        </FieldSelect>
      </Label>
      {input('alertEmail', t('operations.alert_email_optional'), {
        type: 'email',
        maxLength: 160,
        placeholder: 'ops@example.com',
      })}
      {check('enabled', t('operations.enable_task'))}
    </>
  );
}

const jobs = {
  key: 'jobs',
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
      record={{
        ...jobs,
        title: t('operations.jobs.title'),
        columns: [
          {
            label: t('operations.task_type'),
            cell: (r: RecordRow) => taskLabel(String(r.task_type ?? ''), t),
          },
          { label: t('operations.schedule_label'), cell: (r: RecordRow) => schedule(r, t) },
          {
            label: t('operations.status'),
            cell: (r: RecordRow) => (r.enabled ? t('operations.enabled') : t('operations.disabled')),
          },
          { label: t('operations.next_run'), cell: (r: RecordRow) => showTime(r.due) },
        ],
        details: (r: RecordRow) => [
          [t('operations.task_type'), taskLabel(String(r.task_type ?? ''), t)],
          [t('operations.schedule_label'), schedule(r, t)],
          [t('operations.status'), r.enabled ? t('operations.enabled') : t('operations.disabled')],
          [t('operations.next_run'), showTime(r.due)],
          [t('operations.misfire_policy'), misfireLabel(String(r.misfire_policy ?? ''), t)],
          [t('operations.alert_email'), String(r.alert_email || t('operations.not_configured'))],
          [t('operations.latest_status'), String(r.last_status ?? '—')],
        ],
      }}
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
              title={t('operations.delete_job_title', { name: removing.name })}
              description={t('operations.delete_job_description')}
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
          {can('history') && (
            <DropdownMenuItem onSelect={() => setRow(r)}>
              <History aria-hidden="true" />
              {t('operations.run_history')}
            </DropdownMenuItem>
          )}
          {editable && (
            <DropdownMenuItem
              onSelect={() => {
                setDeleteError('');
                setRemoving(r);
              }}
            >
              <Trash2 aria-hidden="true" />
              {t('operations.delete_task')}
            </DropdownMenuItem>
          )}
        </>
      )}
    />
  );
}

const inbox = {
  key: 'inbox',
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
      record={{
        ...inbox,
        title: t('operations.inbox.title'),
        columns: [
          {
            label: t('operations.status'),
            cell: (r: RecordRow) => (r.seen ? t('operations.read') : t('operations.unread')),
          },
          { label: t('operations.sent_time'), cell: (r: RecordRow) => showTime(r.at) },
        ],
        details: (r: RecordRow) => [
          [t('operations.status'), r.seen ? t('operations.read') : t('operations.unread')],
          [t('operations.sent_time'), showTime(r.at)],
          [t('operations.content'), String(r.body ?? '—')],
        ],
      }}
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
              <CheckCheck data-icon="inline-start" aria-hidden="true" />
              {t('operations.mark_all_read')}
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
              <Check aria-hidden="true" />
              {t('operations.mark_read')}
            </DropdownMenuItem>
          )}
          <DropdownMenuItem
            disabled={busy}
            onSelect={() => perform(() => removeTenantInboxItem(base, row.id))}
          >
            <Trash2 aria-hidden="true" />
            {t('operations.delete')}
          </DropdownMenuItem>
        </>
      )}
    />
  );
}
