import { useWorkspace } from '@/shared/workspace-context';

export function useTenancyT() {
  const { t } = useWorkspace();
  return (key: string, args?: Record<string, unknown>) =>
    t(key.startsWith('shell.') || key.startsWith('tenancy.') ? key : `tenancy.${key}`, args);
}
