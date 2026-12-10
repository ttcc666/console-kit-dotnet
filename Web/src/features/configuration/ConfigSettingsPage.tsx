// 为系统配置提供记录列表、编辑字段与历史版本抽屉入口。
import { useState } from 'react';
import { DropdownMenuItem } from '@/components/ui/dropdown-menu';
import { usePageActions } from '@/shared/page-actions';
import { readData, type RecordRow } from '@/shared/records/api';
import { recordFields } from '@/shared/records/fields';
import { type RecordFieldsProps, RecordsPage } from '@/shared/records/RecordsPage';
import { useTenantWorkspace } from '@/shared/workspace-context';
import { ConfigHistory } from './history';

/**
 * 渲染系统配置名称和值的编辑字段。
 */
function ConfigurationFields({ editor, setEditor }: RecordFieldsProps) {
  const { name, input } = recordFields(editor, setEditor);
  return (
    <>
      {name('配置键')}
      {input('value', '非机密配置值', { maxLength: 300 })}
    </>
  );
}

const configRecord = {
  key: 'config',
  title: '配置项',
  Fields: ConfigurationFields,
  prepare: (r: RecordRow | null) => ({ name: r?.name ?? '', value: String(readData(r).value ?? '') }),
  columns: [{ label: '配置值', cell: (r: RecordRow) => String(readData(r).value ?? '') }],
  details: (r: RecordRow) => [['非机密配置值', String(readData(r).value ?? '')]],
};

/**
 * 接入系统配置记录列表、编辑和版本查看操作。
 */
export function ConfigPage({
  readOnly = false,
  historyPage = false,
}: {
  readOnly?: boolean;
  historyPage?: boolean;
} = {}) {
  const { base, heading, editable: workspaceEditable, t } = useTenantWorkspace();
  const editable = readOnly ? false : workspaceEditable;
  const can = usePageActions();
  const [row, setRow] = useState<RecordRow | null>(null);
  return (
    <RecordsPage
      base={base}
      heading={heading}
      editable={editable}
      t={t}
      record={configRecord}
      toolbar={({ revision, refresh }) =>
        row && (
          <ConfigHistory
            key={row.id}
            base={base}
            row={row}
            editable={editable && can('rollback')}
            refreshKey={revision}
            onClose={() => setRow(null)}
            onSaved={refresh}
          />
        )
      }
      rowActions={(r) =>
        (historyPage || can('history') || can('rollback')) && (
          <DropdownMenuItem onSelect={() => setRow(r)}>版本历史</DropdownMenuItem>
        )
      }
    />
  );
}
