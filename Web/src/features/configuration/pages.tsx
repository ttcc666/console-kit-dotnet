// 将菜单、模板和语言页面连接到配置模块的工作区入口。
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
  const { refreshNavigation, t: translate } = useWorkspace();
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
        <div className="menu-admin-tabs" role="group" aria-label={translate('configuration.menu.scope')}>
          <Button
            className="h-10 px-4"
            variant={template ? 'outline' : 'default'}
            aria-pressed={!template}
            onClick={() => setTemplate(false)}
          >
            {translate('configuration.menu.platformNavigation')}
          </Button>
          <Button
            className="h-10 px-4"
            variant={template ? 'default' : 'outline'}
            aria-pressed={template}
            onClick={() => setTemplate(true)}
          >
            {translate('configuration.menu.tenantDefault')}
          </Button>
        </div>
        {template && (
          <Button className="h-10 px-4" variant="outline" disabled={busy} onClick={() => publication(false)}>
            {translate('configuration.menu.previewPublish')}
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
          title={translate('configuration.menu.publishTenantDefault')}
          busy={busy}
          onClose={() => setPreview(null)}
        >
          {preview.tenants.map((t) => (
            <div key={t.tenant} className="border-b py-2">
              <strong>{t.tenant}</strong> · {translate('configuration.menu.addedCount')} {t.added} ·{' '}
              {translate('configuration.menu.updatedCount')} {t.updated} ·{' '}
              {translate('configuration.menu.removedCount')} {t.removed} ·{' '}
              {translate('configuration.menu.preservedCount')} {t.preserved}
              {t.roles.length > 0 && (
                <p>
                  {translate('configuration.menu.affectedRoles')}: {t.roles.join(', ')}
                </p>
              )}
              {t.conflicts.map((c) => (
                <p key={c}>{c}</p>
              ))}
            </div>
          ))}
          <Button
            disabled={busy || preview.tenants.some((t) => t.conflicts.length > 0)}
            onClick={() => publication(true)}
          >
            {translate('configuration.menu.confirmPublish')}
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
