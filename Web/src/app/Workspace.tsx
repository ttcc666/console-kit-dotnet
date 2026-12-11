// 组合租户选择、导航和业务页面，并响应工作区上下文的变更。
import { CommandMenu } from '@/components/command-menu';
import { ConfigDrawer } from '@/components/config-drawer';
import { ErrorAlert } from '@/components/console-fields';
import { AuthenticatedLayout } from '@/components/layout/authenticated-layout';
import { Header } from '@/components/layout/header';
import { Main } from '@/components/layout/main';
import type { NavGroup } from '@/components/layout/types';
import { NavigationProgress } from '@/components/navigation-progress';
import { ThemeSwitch } from '@/components/theme-switch';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import type { Identity } from '@/features/auth';
import type { SignedInSession } from '@/features/auth/session';
import type { ResponseMenuTreeAccessibleItemsItem, ResponseMenuTreeRoutesItem } from '@/generated/model';
import { LiveState, useConsoleHub } from '@/features/realtime/connection';
import { TenantOverview } from '@/features/tenancy/Overview';
import { getMenuTree, getPlatformMenuTree } from '@/generated/endpoints/configuration/configuration';
import { exitImpersonation, getProfile } from '@/generated/endpoints/identity/identity';
import { getIntegrationFlags } from '@/generated/endpoints/integrations/integrations';
import { getWorkspaceContext } from '@/generated/endpoints/tenancy/tenancy';
import { AdminPreferences, FetchState, Panel, useAdminPreferences } from '@/shared/admin';
import { tenantPath } from '@/shared/api/contracts';
import { operationPath } from '@/shared/api/operation';
import { useGeneratedResource } from '@/shared/api/query';
import { menuNodeLabel, useLocale } from '@/shared/locale';
import { translateApiError } from '@/shared/i18n';
import { PageActions } from '@/shared/page-actions';
import { type Translator, TranslatorProvider, WorkspaceProvider } from '@/shared/workspace-context';
import { useMatch, useNavigate } from '@tanstack/react-router';
import { ArrowLeftRight, Building2, LogOut, RefreshCw, UserRound } from 'lucide-react';
import React, { Suspense, useCallback, useEffect, useState } from 'react';
import { useStore } from 'zustand';
import { menuNavigation } from './navigation';
import { manifestVersion, platformRoutes, tenantRoutes } from './routes';
import { workspaceContextSchema } from './workspace-contracts';
import { createWorkspaceStore } from './workspace-state';

class PageBoundary extends React.Component<{
  children?: React.ReactNode;
  t: Translator;
}> {
  state = { failed: false };
  /**
   * 子树渲染抛错后标记页面边界为失败状态。
   * @returns 替换边界状态的 failed 标志。
   */
  static getDerivedStateFromError() {
    return { failed: true };
  }
  /**
   * 根据错误状态选择页面内容或附带恢复操作的错误提示。
   * @returns 当前页面子树或错误面板。
   */
  render() {
    return this.state.failed ? (
      <Panel title={this.props.t('shell.page_load_failed.title')}>
        <ErrorAlert>{this.props.t('shell.page_load_failed.description')}</ErrorAlert>
        <Button type="button" variant="outline" onClick={() => location.reload()}>
          <RefreshCw data-icon="inline-start" aria-hidden="true" />
          {this.props.t('shell.refresh')}
        </Button>
      </Panel>
    ) : (
      this.props.children
    );
  }
}
/**
 * 在进入工作区之前列出当前账号可选的租户及可访问的平台入口。
 * @param props - 由调用方提供的组件参数。
 * @param props.me - 已登录账号及其可选租户。
 * @param props.security - 当前账号的 MFA 和最近验证状态。
 * @param props.choose - 按租户标识进入对应工作区。
 * @param props.pageLink - 打开平台页面并按需携带来源租户的导航函数。
 * @returns 传给 React 渲染的界面内容。
 */
function TenantPicker({
  me,
  platformPages,
  choose,
  pageLink,
  t,
}: {
  me: Identity;
  platformPages: ResponseMenuTreeAccessibleItemsItem[];
  choose: (id: string) => void;
  pageLink: (key: string, stay?: boolean) => void;
  t: Translator;
}) {
  return (
    <section className="panel">
      <span className="eyebrow">{t('shell.workspace')}</span>
      <h1>{t('shell.select_tenant')}</h1>
      <div className="tiles">
        {(me.tenants ?? []).map((tenantItem) => (
          <Button
            type="button"
            variant="outline"
            className="tile"
            key={tenantItem.id}
            onClick={() => choose(tenantItem.id)}
          >
            <span className="flex items-center gap-2">
              <Building2 className="text-primary" aria-hidden="true" />
              <strong>{tenantItem.name}</strong>
            </span>
            <span>
              {tenantItem.owner ? t('shell.owner') : t('shell.member')} · {tenantItem.id}
            </span>
          </Button>
        ))}
      </div>
      {!me.tenants?.length && <p>{t('shell.no_tenants')}</p>}
      <div className="actions mt-3">
        {platformPages.some((node) => node.componentKey === 'profile') && (
          <Button type="button" variant="outline" onClick={() => pageLink('profile')}>
            <UserRound data-icon="inline-start" aria-hidden="true" />
            {t('auth.profile.title')}
          </Button>
        )}
        {platformPages.some((node) => node.componentKey === 'tenants') && (
          <Button type="button" variant="outline" onClick={() => pageLink('tenants')}>
            <Building2 data-icon="inline-start" aria-hidden="true" />
            {t('shell.platform_tenants')}
          </Button>
        )}
      </div>
    </section>
  );
}

/**
 * 从路由解析租户及页面，组合权限导航、页面级错误边界与实时订阅；切换租户时按新的上下文加载功能。
 * @param props - 由调用方提供的组件参数。
 * @param props.session - 当前登录身份、安全状态以及会话操作。
 * @param props.notices - 显示在工作区的认证提示内容。
 * @returns 传给 React 渲染的界面内容。
 */
export function Workspace({ session, notices }: { session: SignedInSession; notices: React.ReactNode }) {
  const { me, security, runtimeOptions, landingTenant, setLandingTenant, pending, leave } = session;
  const navigate = useNavigate();
  const tenantRoute = useMatch({ from: '/_console/workspace/$tenant/$', shouldThrow: false });
  const platformRoute = useMatch({ from: '/_console/platform/$', shouldThrow: false });
  const tenant = tenantRoute?.params.tenant ?? platformRoute?.search.tenant ?? '';
  const platform = !!platformRoute;
  const section = (platformRoute ?? tenantRoute)?.params._splat ?? '';
  const [store] = useState(createWorkspaceStore);
  const navigationRevision = useStore(store, (s) => s.navigationRevision);
  const localeRevision = useStore(store, (s) => s.localeRevision);
  const liveRevision = useStore(store, (s) => s.liveRevision);
  const refreshNavigation = useStore(store, (s) => s.refreshNavigation);
  const refreshLocale = useStore(store, (s) => s.refreshLocale);
  const onAnnouncement = useStore(store, (s) => s.refreshLive);
  const scope = me.tenants?.find((x) => x.id === tenant);
  const base = scope ? tenantPath(tenant) : null;
  const context = useGeneratedResource(
    scope ? operationPath('getWorkspaceContext', { tenant }) : null,
    async (signal) => workspaceContextSchema.parse(await getWorkspaceContext(tenant, { signal })),
    { revision: navigationRevision },
  );
  const nav = context.data;
  const menu = useGeneratedResource(
    scope ? operationPath('getMenuTree', { tenant }) : null,
    (signal) => getMenuTree(tenant, undefined, { signal }),
    { revision: navigationRevision },
  );
  const platformMenu = useGeneratedResource(
    operationPath('getPlatformMenuTree'),
    (signal) => getPlatformMenuTree(undefined, { signal }),
    { revision: navigationRevision },
  );
  const profile = useGeneratedResource(operationPath('getProfile'), (signal) => getProfile({ signal }), {
    staleTime: 60_000,
  });
  useEffect(() => {
    const onUpdated = () => profile.reload();
    window.addEventListener('consolekit:profile-updated', onUpdated);
    return () => window.removeEventListener('consolekit:profile-updated', onUpdated);
  }, [profile.reload]);
  const integrationResource = useGeneratedResource(
    operationPath('getIntegrationFlags'),
    (signal) => getIntegrationFlags({ signal }),
    { staleTime: 60_000 },
  );
  const flags = integrationResource.data;
  const locale = useLocale({ account: me.email, base, revision: localeRevision });
  const { t } = locale;
  const tenantPages = (menu.data?.accessibleItems ?? []).filter((node) => node.kind === 'menu');
  const platformPages = (platformMenu.data?.accessibleItems ?? []).filter((node) => node.kind === 'menu');
  const landingPage = tenantPages.find((node) => node.componentKey === 'overview') ?? tenantPages[0];
  const preferences = useAdminPreferences(me.email, tenant);
  /**
   * 将选定租户带入概览路由；清空选项时回到根路径。
   * @param id - 目标租户标识，空值代表返回租户选择页。
   */
  function choose(id: string) {
    if (!id) {
      void navigate({ to: '/' });
      return;
    }
    void navigate({ to: '/workspace/$tenant/$', params: { tenant: id, _splat: '' } });
  }
  /**
   * 打开当前租户的默认概览。
   */
  const goHome = () => choose(tenant);
  /**
   * 在当前租户下切换功能页；缺少租户时跳过导航。
   * @param key - 目标字段或资源键。
   */
  function pick(path: string) {
    if (tenant) void navigate({ to: '/workspace/$tenant/$', params: { tenant, _splat: path } });
  }
  /**
   * 打开平台区域的页面，并按需在查询参数中保留来源租户。
   * @param key - 目标字段或资源键。
   * @param stay - 是否随平台页面保留当前租户查询参数；默认值为 false。
   */
  function platformPath(path: string, stay: boolean) {
    void navigate({
      to: '/platform/$',
      params: { _splat: path },
      search: stay && tenant ? { tenant } : {},
    });
  }
  function pageLink(key: string, stay = false) {
    const node = platformPages.find((item) => item.componentKey === key);
    if (node?.routePath) platformPath(node.routePath, stay);
  }
  const landingPath = landingPage?.routePath;
  useEffect(() => {
    if (tenantRoute && !section && landingPath)
      void navigate({ to: '/workspace/$tenant/$', params: { tenant, _splat: landingPath }, replace: true });
  }, [tenantRoute, section, tenant, landingPath, navigate]);
  /**
   * 等待身份安全信息刷新，按调用方要求重载导航并返回租户首页。
   * @param reload - 是否在安全状态刷新后同步刷新导航；默认值为 false。
   * @returns 异步操作结束时完成的 Promise。
   */
  async function refreshSecurity(reload = false) {
    await session.refreshSecurity();
    if (reload) {
      if (!platform) goHome();
      refreshNavigation();
    }
  }
  // 首次取得入驻目标租户时替换当前路由，然后消费该标识，避免重复跳转。
  useEffect(() => {
    if (!landingTenant) return;
    void navigate({
      to: '/workspace/$tenant/$',
      params: { tenant: landingTenant, _splat: '' },
      replace: true,
    });
    setLandingTenant('');
  }, [landingTenant, setLandingTenant, navigate]);
  /**
   * 将服务端强制下线通知转发为会话结束事件，由认证上下文清空当前身份。
   * @returns 事件是否未被取消。
   */
  const onForcedOut = useCallback(
    () =>
      window.dispatchEvent(
        new CustomEvent('ck:session-ended', { detail: translateApiError('session_revoked', 401) }),
      ),
    [],
  );
  const liveState = useConsoleHub({
    tenant,
    active: !!scope,
    onAnnouncement,
    onForcedOut,
    heartbeatSeconds: runtimeOptions.heartbeatSeconds,
  });

  const tree = platform ? platformMenu : menu;
  const activeMenu = (platform ? platformPages : tenantPages).find((node) => node.routePath === section);
  const kind = activeMenu?.componentKey ?? '';
  const entry = nav?.modules?.find((m) => m.key === kind);
  const current = (platform ? platformRoutes : tenantRoutes)[kind];
  const menuTitle = (row: {
    labelKey?: string | null;
    label?: string;
    labels?: Record<string, string> | null;
  }) =>
    menuNodeLabel(
      { label: row.label ?? '', labelKey: row.labelKey, labels: row.labels },
      locale.activeLocale,
      t,
    );
  const heading = activeMenu ? menuTitle(activeMenu) : section;
  const View = current?.View;
  const catalog = (tree.data?.routes ?? []).find((item: ResponseMenuTreeRoutesItem) => item.key === kind);
  const configured = (tree.data?.accessibleItems ?? []).filter(
    (item) => item.kind === 'button' && item.visible && item.parentId === activeMenu?.id,
  );
  const historical = new Set(tree.data?.legacyOperationIds || []);
  function canUseAction(key: string) {
    if (platform || nav?.owner) return true;
    if (configured.some((item) => item.actionKey === key)) return true;
    const action = (catalog?.actions ?? []).find((item) => item.key === key);
    return (
      !!action &&
      ((kind === 'inbox' && key === 'read') || action.operationIds.every((id: string) => historical.has(id)))
    );
  }
  const tenantPageHref = useCallback(
    (key: string) => {
      const node = tenantPages.find((page) => page.componentKey === key);
      return node?.routePath ? '/workspace/' + encodeURIComponent(tenant) + '/' + node.routePath : undefined;
    },
    [tenant, tenantPages],
  );
  // Tenant/route switches unmount the page: pending requests, drafts and
  // pagination belong to that page instance, never to another tenant.
  const routeKey = (base || 'global') + ':' + (platform ? 'platform:' : 'tenant:') + activeMenu?.id;
  let screen;
  if ((!platform && !tenantRoute) || (platform && kind === 'tenant-picker'))
    screen = <TenantPicker {...{ me, platformPages, choose, pageLink, t }} />;
  else if (!platform && !scope) screen = <ErrorAlert>{t('shell.no_tenant_access')}</ErrorAlert>;
  else if (!platform && context.error)
    screen = (
      <Panel title={t('shell.tenant_open_failed')}>
        <FetchState resource={context} />
        <Button type="button" variant="outline" className="mt-3" onClick={() => choose('')}>
          <ArrowLeftRight data-icon="inline-start" aria-hidden="true" />
          {t('shell.switch_tenant')}
        </Button>
      </Panel>
    );
  else if (!platform && !nav) screen = <p role="status">{t('shell.loading_tenant')}</p>;
  else if (!tree.data || tree.error) screen = <FetchState resource={tree} />;
  else if (tree.data.manifestVersion && tree.data.manifestVersion !== manifestVersion)
    screen = <ErrorAlert>{t('shell.manifest_updated')}</ErrorAlert>;
  else if (platform && (kind === 'docs' || kind === 'integrations') && !flags)
    screen = <FetchState resource={integrationResource} />;
  else if (!View || !current.allowed(platform ? security : nav!, flags))
    screen = <ErrorAlert>{t('shell.no_page_access')}</ErrorAlert>;
  else
    screen = (
      <PageBoundary key={routeKey} t={t}>
        <Suspense fallback={<NavigationProgress />}>
          <WorkspaceProvider
            value={{
              base,
              tenant,
              nav: nav ?? null,
              heading,
              editable: !!entry?.editable,
              t,
              liveRevision,
              security,
              refreshSecurity,
              refreshNavigation,
              refreshLocale,
              goHome,
              session,
              locale,
              tenantPageHref,
              integrationStatus: integrationResource,
            }}
          >
            {!platform && scope && kind === 'overview' && (
              <TenantOverview {...{ scope, security, pick }} pages={tenantPages} />
            )}
            {!platform && kind !== 'overview' && !current.ownHeading && (
              <div className="top">
                <h1>{heading}</h1>
              </div>
            )}
            <PageActions.Provider value={canUseAction}>
              <View />
            </PageActions.Provider>
          </WorkspaceProvider>
        </Suspense>
      </PageBoundary>
    );

  const teams = (me.tenants ?? []).map((tenantItem) => ({
    id: tenantItem.id,
    name: tenantItem.name,
    logo: Building2,
    plan: tenantItem.owner ? t('shell.owner') : t('shell.member'),
  }));
  const navigation: NavGroup[] = [];
  if (scope && nav && menu.data) {
    navigation.push({
      id: scope.id,
      title: scope.name,
      items: menuNavigation(menu.data.items, pick, () => true, menuTitle, false),
    });
  }
  if (platformMenu.data)
    navigation.push({
      id: ':platform',
      title: t('nav.workspace'),
      items: menuNavigation(
        platformMenu.data.items,
        (path, key) => platformPath(path, ['integrations', 'docs', 'profile'].includes(key)),
        (key) => (key === 'tenant-picker' ? !scope : !!platformRoutes[key]?.allowed(security, flags)),
        menuTitle,
        true,
      ),
    });
  return (
    <TranslatorProvider value={t}>
      <AdminPreferences value={preferences}>
        <AuthenticatedLayout
          sidebar={{
            teams,
            teamId: tenant,
            chooseTeam: choose,
            groups: navigation,
            active: (platform ? 'platform/' : 'tenant/') + section,
            footer: (
              <div className="px-2 pb-1 text-xs text-muted-foreground group-data-[collapsible=icon]:hidden">
                Console Kit · {t('shell.admin_console')}
              </div>
            ),
            t,
          }}
        >
          <Header fixed className="border-b border-border bg-background/95">
            <CommandMenu groups={navigation} t={t} />
            <span className="min-w-0 flex-1 truncate text-sm font-medium">
              {scope && <span className="hidden text-muted-foreground sm:inline">{scope.name} / </span>}
              {platform || scope ? heading : t('shell.select_tenant')}
            </span>
            <div className="flex shrink-0 items-center gap-1 sm:gap-2">
              {(me as { impersonatedBy?: string | null }).impersonatedBy && (
                <div className="flex items-center gap-2 rounded-md border border-amber-500/50 bg-amber-500/10 px-2 py-1 text-xs text-amber-700 dark:text-amber-300">
                  <span>
                    {t('shell.impersonating', {
                      email: (me as { impersonatedBy?: string | null }).impersonatedBy ?? '',
                    })}
                  </span>
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    className="h-6 px-2 text-xs"
                    onClick={async () => {
                      await exitImpersonation();
                      location.reload();
                    }}
                  >
                    <LogOut data-icon="inline-start" aria-hidden="true" />
                    {t('shell.exit_impersonation')}
                  </Button>
                </div>
              )}
              <LiveState state={liveState} />
              <ThemeSwitch t={t} />
              <ConfigDrawer t={t} />
              <DropdownMenu>
                <DropdownMenuTrigger asChild>
                  <Button
                    type="button"
                    variant="outline"
                    size="icon"
                    className="overflow-hidden rounded-full p-0"
                    aria-label={t('shell.account_menu')}
                  >
                    {profile.data?.avatarUrl ? (
                      <img
                        src={String(profile.data.avatarUrl)}
                        alt={t('shell.account_avatar')}
                        className="size-full rounded-full object-cover"
                      />
                    ) : (
                      <span aria-hidden="true" className="text-xs font-semibold">
                        {Array.from(me.email.split('@')[0]).slice(0, 2).join('').toLocaleUpperCase()}
                      </span>
                    )}
                  </Button>
                </DropdownMenuTrigger>
                <DropdownMenuContent align="end" className="w-56">
                  <DropdownMenuLabel>
                    {profile.data?.displayName ? (
                      <span className="block truncate font-semibold">{String(profile.data.displayName)}</span>
                    ) : null}
                    <span
                      className="block truncate text-xs font-normal text-muted-foreground"
                      title={me.email}
                    >
                      {me.email}
                    </span>
                  </DropdownMenuLabel>
                  <DropdownMenuSeparator />
                  {platformPages.some((node) => node.componentKey === 'profile') && (
                    <DropdownMenuItem onSelect={() => pageLink('profile', true)}>
                      <UserRound />
                      {t('auth.profile.title')}
                    </DropdownMenuItem>
                  )}
                  <DropdownMenuItem onSelect={() => choose('')}>
                    <Building2 />
                    {t('shell.select_tenant')}
                  </DropdownMenuItem>
                  <DropdownMenuSeparator />
                  <DropdownMenuItem disabled={pending} onSelect={() => leave()}>
                    <LogOut />
                    {t('shell.logout')}
                  </DropdownMenuItem>
                </DropdownMenuContent>
              </DropdownMenu>
            </div>
          </Header>
          <Main id="content" className="console-content w-full min-w-0">
            {(!platformMenu.data || platformMenu.error) && <FetchState resource={platformMenu} />}
            {scope && (!menu.data || menu.error) && <FetchState resource={menu} />}
            {notices}
            {screen}
          </Main>
        </AuthenticatedLayout>
      </AdminPreferences>
    </TranslatorProvider>
  );
}
