// 将菜单、模板和语言页面连接到配置模块的工作区入口。
import { Check, Compass, Eye, ListTree } from 'lucide-react';
import { useState } from 'react';
import { Button } from '@/components/ui/button';
import { ErrorAlert } from '@/components/console-fields';
import { AdminDialog } from '@/shared/admin';
import { asError } from '@/shared/api/client';
import { useTenantWorkspace, useWorkspace } from '@/shared/workspace-context';
import { fetchMenuTemplatePreview, type MenuPublicationPreview, publishMenuTemplate } from './api';
import { ContentTemplates } from './ContentTemplates';
import { LanguageOverrides } from './LocalizationOverrides';
import { ManageMenuTree } from './MenuTreeManager';

export { ConfigPage } from './ConfigSettingsPage';
export { DictionaryPage } from './DictionaryPage';

/**
 * 将平台菜单和租户默认菜单模板接入工作区，保存后通知导航刷新。
 */
export function PlatformMenusPage() {
  const { refreshNavigation, t } = useWorkspace();
  const [template, setTemplate] = useState(false);
  const [preview, setPreview] = useState<MenuPublicationPreview | null>(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  async function publication(publish: boolean) {
    setBusy(true);
    setError('');
    try {
      if (publish && preview) {
        await publishMenuTemplate({ version: preview.version });
        setPreview(null);
        refreshNavigation();
      } else {
        setPreview(await fetchMenuTemplatePreview());
      }
    } catch (err: unknown) {
      setError(asError(err).message);
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="menu-admin-page">
      <div className="menu-admin-toolbar">
        <div className="menu-admin-tabs" role="group" aria-label={t('configuration.menu.scope')}>
          <Button
            className="h-10 px-4"
            variant={template ? 'outline' : 'default'}
            aria-pressed={!template}
            onClick={() => setTemplate(false)}
          >
            <Compass data-icon="inline-start" aria-hidden="true" />
            {t('configuration.menu.platformNavigation')}
          </Button>
          <Button
            className="h-10 px-4"
            variant={template ? 'default' : 'outline'}
            aria-pressed={template}
            onClick={() => setTemplate(true)}
          >
            <ListTree data-icon="inline-start" aria-hidden="true" />
            {t('configuration.menu.tenantDefault')}
          </Button>
        </div>
        {template && (
          <Button className="h-10 px-4" variant="outline" disabled={busy} onClick={() => publication(false)}>
            <Eye data-icon="inline-start" aria-hidden="true" />
            {t('configuration.menu.previewPublish')}
          </Button>
        )}
      </div>
      {error && <ErrorAlert>{error}</ErrorAlert>}
      <div className="menu-admin-content">
        <ManageMenuTree
          key={String(template)}
          base="/api/platform"
          editable
          template={template}
          changed={() => {
            setPreview(null);
            refreshNavigation();
          }}
        />
      </div>
      {preview && (
        <AdminDialog
          title={t('configuration.menu.publishTenantDefault')}
          busy={busy}
          onClose={() => setPreview(null)}
        >
          {preview.tenants.map((tenant) => (
            <div key={tenant.tenant} className="border-b py-2">
              <strong>{tenant.tenant}</strong> · {t('configuration.menu.addedCount')} {tenant.added} ·{' '}
              {t('configuration.menu.updatedCount')} {tenant.updated} · {t('configuration.menu.removedCount')}{' '}
              {tenant.removed} · {t('configuration.menu.preservedCount')} {tenant.preserved}
              {tenant.roles.length > 0 && (
                <p>
                  {t('configuration.menu.affectedRoles')}: {tenant.roles.join(', ')}
                </p>
              )}
              {tenant.conflicts.map((c) => (
                <p key={c}>{c}</p>
              ))}
            </div>
          ))}
          <Button
            disabled={busy || preview.tenants.some((tenant) => tenant.conflicts.length > 0)}
            onClick={() => publication(true)}
          >
            <Check data-icon="inline-start" aria-hidden="true" />
            {t('configuration.menu.confirmPublish')}
          </Button>
        </AdminDialog>
      )}
    </div>
  );
}

export function MenusPage() {
  const { base, editable, refreshNavigation } = useTenantWorkspace();
  return (
    <div className="menu-admin-page">
      <div className="menu-admin-content">
        <ManageMenuTree base={base} editable={editable} changed={refreshNavigation} />
      </div>
    </div>
  );
}

export function TemplatesPage() {
  const { base } = useTenantWorkspace();
  return <ContentTemplates base={base} />;
}

export function LocalesPage() {
  const { base, refreshLocale } = useTenantWorkspace();
  return <LanguageOverrides base={base} changed={refreshLocale} />;
}
