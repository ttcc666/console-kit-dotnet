// 在通用列表中协调分页、记录编辑及保存后的刷新。
import {
  useState,
  type ReactNode,
  type FormEvent,
  type ComponentType,
  type Dispatch,
  type SetStateAction,
} from 'react';
import { Eye, Pencil, Plus, Save, X } from 'lucide-react';
import type { Translator } from '@/shared/workspace-context';
import { usePageActions } from '@/shared/page-actions';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { Button } from '@/components/ui/button';
import { ErrorAlert, StatusAlert } from '@/components/console-fields';
import {
  AdminDialog,
  Details,
  FetchState,
  Pager,
  RowActions,
  FacetFilter,
  RecordsTable,
  PageSearch,
  usePageSearch,
} from '@/shared/admin';
import { ApiError, asError } from '@/shared/api/client';
import { useGeneratedResource } from '@/shared/api/query';
import {
  fetchRecordEditOptions,
  fetchRecordPage,
  recordEditOptionsPath,
  recordListPath,
  saveRecord,
  type RecordDataMap,
  type RecordDraft,
  type RecordRow,
  type RecordOptions,
} from './api';

type Tools = {
  edit: (row: RecordRow | null) => void;
  refresh: () => void;
  revision: number;
  busy: boolean;
  perform: (operation: () => Promise<unknown>, success?: string) => Promise<boolean>;
  options: RecordOptions;
};

export type RecordFieldsProps = {
  base: string;
  editor: RecordDraft;
  setEditor: Dispatch<SetStateAction<RecordDraft | null>>;
  options: RecordOptions;
  grants: readonly (string | { key?: string; id?: string; label?: string })[];
};

type RecordDefinition = {
  key: string;
  title: string;
  allowCreate?: boolean;
  Fields?: ComponentType<RecordFieldsProps>;
  prepare?: (r: RecordRow | null) => RecordDataMap;
  details: (r: RecordRow, o: RecordOptions) => ReadonlyArray<readonly ReactNode[]>;
  columns: { label: string; cell: (row: RecordRow, options: RecordOptions) => ReactNode }[];
};

type Props = {
  base: string;
  record: RecordDefinition;
  heading: string;
  editable: boolean;
  grants?: RecordFieldsProps['grants'];
  t: Translator;
  hasEditOptions?: boolean;
  onSaved?: () => void;
  toolbar?: (tools: Tools) => ReactNode;
  above?: (tools: Tools) => ReactNode;
  showList?: boolean;
  rowActions?: (row: RecordRow, tools: Tools) => ReactNode;
};

/**
 * 根据资源描述构建可分页查询、详情、编辑及操作确认的记录页面。
 */
export function RecordsPage({
  base,
  record,
  heading,
  editable,
  grants,
  t,
  toolbar,
  above,
  showList = true,
  rowActions,
  hasEditOptions = false,
  onSaved,
}: Props) {
  const can = usePageActions();
  const [page, setPage] = useState(1);
  const search = usePageSearch(page, setPage);
  const [status, setStatus] = useState<string[]>([]);
  const [roles, setRoles] = useState<string[]>([]);
  const [sort, setSort] = useState<'asc' | 'desc'>('asc');
  const members = record.key === 'members';
  const [editor, setEditor] = useState<RecordDraft | null>(null);
  const [detail, setDetail] = useState<RecordRow | null>(null);
  const [error, setError] = useState('');
  const [info, setInfo] = useState('');
  const [busy, setBusy] = useState(false);
  const [revision, setRevision] = useState(0);

  const query = {
    ...search.params,
    ...(members ? { status: status.join(','), roles: roles.join(','), sort } : {}),
  };
  const data = useGeneratedResource(
    recordListPath(base, record.key, query),
    (signal) => fetchRecordPage(base, record.key, query, signal),
    { revision },
  );
  const options: RecordOptions = data.data?.options ?? {};
  const editOptsPath = hasEditOptions && editor && editable ? recordEditOptionsPath(base, record.key) : null;
  const editOptions = useGeneratedResource(editOptsPath, (signal) =>
    fetchRecordEditOptions(base, record.key, signal),
  );
  const editorReady = !hasEditOptions || (!!editOptions.data && !editOptions.error);

  const refresh = () => setRevision((v) => v + 1);

  const close = () => {
    setEditor(null);
    setError('');
  };

  function edit(row: RecordRow | null) {
    setEditor({ id: row?.id || 'new', editVersion: row?.editVersion, ...record.prepare?.(row) });
    setDetail(null);
    setError('');
    setInfo('');
  }

  async function perform(run: () => Promise<unknown>, success = '') {
    setBusy(true);
    setError('');
    setInfo('');
    try {
      await run();
      refresh();
      setInfo(success);
      return true;
    } catch (e: unknown) {
      setError(asError(e).message);
      return false;
    } finally {
      setBusy(false);
    }
  }

  function save(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (!editor || editor.stale || busy || !editorReady) return;
    perform(async () => {
      try {
        await saveRecord(base, record.key, editor);
        onSaved?.();
        close();
      } catch (e: unknown) {
        if (e instanceof ApiError && e.status === 412) {
          setEditor((old) => old && { ...old, stale: true });
          refresh();
        }
        throw e;
      }
    }, t('records.saved'));
  }

  const tools: Tools = { edit, refresh, revision, busy, perform, options };
  const Fields = record.Fields;
  return (
    <>
      <div className="top">
        <h1>{heading}</h1>
        {editable && can('create') && Fields && record.allowCreate !== false && (
          <Button type="button" disabled={!data.data} onClick={() => edit(null)}>
            <Plus data-icon="inline-start" aria-hidden="true" />
            {t('action.add')}
          </Button>
        )}
        {toolbar?.(tools)}
      </div>
      {above?.(tools)}
      {error && !editor && <ErrorAlert>{error}</ErrorAlert>}
      {info && <StatusAlert>{info}</StatusAlert>}
      {detail && (
        <AdminDialog
          title={t('records.view_title', { title: record.title })}
          description={t('records.read_only_description')}
          onClose={() => setDetail(null)}
        >
          <Details items={[[t('records.name'), detail.name], ...record.details(detail, options)]} />
        </AdminDialog>
      )}
      {editor && Fields && (
        <AdminDialog
          title={
            editor.id === 'new'
              ? t('records.create_title', { title: record.title })
              : t('records.edit_title', { title: record.title })
          }
          busy={busy}
          onClose={close}
        >
          {error && <ErrorAlert>{error}</ErrorAlert>}
          <form onSubmit={save}>
            {editorReady ? (
              <Fields
                {...{ base, editor, setEditor, options: editOptions.data ?? options, grants: grants ?? [] }}
              />
            ) : (
              <FetchState resource={editOptions} />
            )}
            <div className="actions">
              <Button disabled={busy || editor.stale || !editorReady}>
                <Save data-icon="inline-start" aria-hidden="true" />
                {t('action.save')}
              </Button>
              <Button type="button" variant="outline" disabled={busy} onClick={close}>
                <X data-icon="inline-start" aria-hidden="true" />
                {editor.stale ? t('records.close_refreshed') : t('action.cancel')}
              </Button>
            </div>
          </form>
        </AdminDialog>
      )}
      {showList && (
        <>
          <RecordsTable
            name={heading}
            resource={data}
            toolbar={
              <>
                <PageSearch
                  search={search}
                  label={t('shell.search_prefix') + record.title}
                  filtered={!!(status.length || roles.length)}
                  clear={() => {
                    setStatus([]);
                    setRoles([]);
                  }}
                />
                {members && (
                  <>
                    <FacetFilter
                      label={t('records.status')}
                      options={data.data?.facets?.status ?? []}
                      selected={status}
                      onChange={(values) => {
                        setStatus(values);
                        setPage(1);
                      }}
                    />
                    <FacetFilter
                      label={t('records.role')}
                      options={data.data?.facets?.roles ?? []}
                      selected={roles}
                      onChange={(values) => {
                        setRoles(values);
                        setPage(1);
                      }}
                    />
                  </>
                )}
              </>
            }
            sort={
              members
                ? {
                    column: t('records.name'),
                    direction: sort,
                    change: (dir) => {
                      setSort(dir);
                      setPage(1);
                    },
                  }
                : undefined
            }
            headers={[t('records.name'), ...record.columns.map((c) => c.label), t('shell.actions')]}
            rows={data.data?.items ?? []}
            emptyText={
              search.params.q || roles.length || status.length
                ? t('shell.no_matching_records')
                : t('records.empty')
            }
            render={(row) => [
              <strong>{row.name}</strong>,
              ...record.columns.map((c) => c.cell(row, options)),
              <RowActions name={row.name}>
                <DropdownMenuItem onSelect={() => setDetail(row)}>
                  <Eye aria-hidden="true" />
                  {t('records.view')}
                </DropdownMenuItem>
                {rowActions?.(row, tools)}
                {editable && can('edit') && Fields && !row.owner && (
                  <DropdownMenuItem onSelect={() => edit(row)}>
                    <Pencil aria-hidden="true" />
                    {t('records.edit')}
                  </DropdownMenuItem>
                )}
              </RowActions>,
            ]}
          />
          <Pager page={page} result={data.data} select={setPage} busy={data.busy} />
        </>
      )}
    </>
  );
}
