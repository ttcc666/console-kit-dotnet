// 将文件管理和数据传输界面挂接到工作区页面。
import { useTenantWorkspace } from '@/shared/workspace-context';
import { Files } from './files';
import { TransferCenter } from './transfers';

export function FilesPage() {
  const { base, editable } = useTenantWorkspace();
  return <Files base={base} editable={editable} />;
}

export function TransfersPage() {
  const { base, refreshLocale } = useTenantWorkspace();
  return (
    <TransferCenter
      base={base}
      onCommitted={(provider: string) => {
        if (provider === 'localization') refreshLocale();
      }}
    />
  );
}
