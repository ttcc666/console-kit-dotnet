// 为系统配置提供记录列表、编辑字段与历史版本抽屉入口。
import { History } from 'lucide-react';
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
  const { t } = useTenantWorkspace();
  const { name, input } = recordFields(editor, setEditor, t);
  return (
    <>
      {name(t('configuration.settings.key'))}
      {input('value', t('configuration.settings.publicValue'), {
        maxLength: 300,
      })}
    </>
  );
}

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
  const configRecord = {
    key: 'config',
    title: t('configuration.settings.title'),
    Fields: ConfigurationFields,
    prepare: (r: RecordRow | null) => ({ name: r?.name ?? '', value: String(readData(r).value ?? '') }),
    columns: [
      {
        label: t('configuration.settings.value'),
        cell: (r: RecordRow) => String(readData(r).value ?? ''),
      },
    ],
    details: (r: RecordRow) => [[t('configuration.settings.publicValue'), String(readData(r).value ?? '')]],
  };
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
          <DropdownMenuItem onSelect={() => setRow(r)}>
            <History aria-hidden="true" />
            {t('configuration.common.versionHistory')}
          </DropdownMenuItem>
        )
      }
    />
  );
}
