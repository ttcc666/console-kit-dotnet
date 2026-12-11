// 为分栏登录页面提供随主题切换的控制台界面预览装饰。
import {
  Activity,
  ChevronLeft,
  ChevronsUpDown,
  FileText,
  FolderOpen,
  LayoutDashboard,
  PanelLeft,
  Settings,
  Shield,
  Users,
} from 'lucide-react';
import { Logo } from '@/assets/logo';
import { cn } from '@/lib/utils';
import type { Translator } from '@/shared/workspace-context';

const chartBars = [24, 34, 28, 72, 32, 78, 86, 52, 64, 48, 74, 58];

/**
 * 渲染右侧分栏内的控制台浏览器窗口预览，仅作视觉展示且跟随明暗主题。
 */
export function AuthPreview({ t }: { t: Translator }) {
  const productName = t('auth.product_name');

  return (
    <div
      aria-hidden="true"
      className="absolute top-[15%] start-20 w-[64rem] select-none overflow-hidden rounded-xl border border-border bg-background text-foreground shadow-2xl"
    >
      <div className="flex h-11 items-center gap-4 border-b border-border bg-muted/40 px-4">
        <div className="flex items-center gap-1.5">
          <span className="size-2.5 rounded-full bg-destructive/75" />
          <span className="size-2.5 rounded-full bg-chart-4/85" />
          <span className="size-2.5 rounded-full bg-chart-2/80" />
        </div>
        <div className="flex items-center gap-2 text-muted-foreground">
          <PanelLeft className="size-3.5" />
          <ChevronLeft className="size-3.5" />
        </div>
        <div className="mx-auto flex w-80 items-center justify-center gap-1.5 rounded-md border border-border/70 bg-muted/70 px-3 py-1 text-xs text-muted-foreground">
          <Logo className="size-3.5" />
          <span className="truncate">{productName}</span>
        </div>
      </div>

      <div className="grid min-h-[38rem] grid-cols-[13.5rem_1fr]">
        <div className="flex flex-col gap-5 border-e border-border bg-sidebar p-3.5 text-sidebar-foreground">
          <div className="flex items-center gap-2.5 rounded-lg px-2 py-1.5">
            <div className="flex size-8 shrink-0 items-center justify-center rounded-lg bg-primary text-primary-foreground">
              <Logo className="size-4" />
            </div>
            <div className="min-w-0 flex-1">
              <div className="truncate text-xs font-semibold">{productName}</div>
              <div className="truncate text-[11px] text-muted-foreground">{t('shell.admin_console')}</div>
            </div>
            <ChevronsUpDown className="size-3.5 text-muted-foreground" />
          </div>

          <div className="flex flex-col gap-1">
            <div className="px-2 pb-1 text-[11px] font-medium text-muted-foreground">
              {t('shell.workspace')}
            </div>
            {[
              { icon: LayoutDashboard, label: t('nav.dashboard'), active: true },
              { icon: Users, label: t('nav.members') },
              { icon: Shield, label: t('nav.roles') },
              { icon: FolderOpen, label: t('nav.files') },
              { icon: Settings, label: t('nav.config') },
            ].map((item) => (
              <div
                key={item.label}
                className={cn(
                  'flex items-center gap-2 rounded-md px-2 py-1.5 text-xs',
                  item.active
                    ? 'bg-sidebar-accent font-medium text-sidebar-accent-foreground'
                    : 'text-muted-foreground',
                )}
              >
                <item.icon className="size-3.5 shrink-0" />
                <span className="truncate">{item.label}</span>
              </div>
            ))}
          </div>

          <div className="flex flex-col gap-1">
            <div className="px-2 pb-1 text-[11px] font-medium text-muted-foreground">
              {t('nav.group-operations')}
            </div>
            {[
              { icon: FileText, label: t('nav.audit') },
              { icon: Activity, label: t('nav.online') },
            ].map((item) => (
              <div
                key={item.label}
                className="flex items-center gap-2 rounded-md px-2 py-1.5 text-xs text-muted-foreground"
              >
                <item.icon className="size-3.5 shrink-0" />
                <span className="truncate">{item.label}</span>
              </div>
            ))}
          </div>
        </div>

        <div className="flex flex-col gap-5 p-6">
          <div className="flex items-center gap-5 border-b border-border pb-3 text-xs">
            <PanelLeft className="size-3.5 text-muted-foreground" />
            <span className="font-medium text-foreground">{t('nav.dashboard')}</span>
            <span className="text-muted-foreground">{t('nav.members')}</span>
            <span className="text-muted-foreground">{t('nav.roles')}</span>
            <span className="text-muted-foreground">{t('nav.config')}</span>
          </div>

          <div className="flex flex-col gap-3">
            <div className="text-lg font-bold tracking-tight">{t('nav.dashboard')}</div>
            <div className="inline-flex w-fit items-center gap-1 rounded-lg bg-muted p-1 text-xs">
              <span className="rounded-md bg-background px-2.5 py-1 font-medium text-foreground shadow-xs">
                {t('nav.dashboard')}
              </span>
              <span className="px-2.5 py-1 text-muted-foreground">{t('nav.audit')}</span>
              <span className="px-2.5 py-1 text-muted-foreground">{t('nav.online')}</span>
              <span className="px-2.5 py-1 text-muted-foreground">{t('nav.inbox')}</span>
            </div>
          </div>

          <div className="grid grid-cols-2 gap-4">
            <div className="flex flex-col gap-2 rounded-xl border border-border bg-card p-4 shadow-xs">
              <div className="flex items-center justify-between text-xs text-muted-foreground">
                <span>{t('nav.online')}</span>
                <Activity className="size-3.5" />
              </div>
              <div className="text-xl font-bold tabular-nums">1,284</div>
              <div className="text-[11px] text-muted-foreground">+12.4%</div>
            </div>
            <div className="flex flex-col gap-2 rounded-xl border border-border bg-card p-4 shadow-xs">
              <div className="flex items-center justify-between text-xs text-muted-foreground">
                <span>{t('nav.members')}</span>
                <Users className="size-3.5" />
              </div>
              <div className="text-xl font-bold tabular-nums">+2,350</div>
              <div className="text-[11px] text-muted-foreground">+18.2%</div>
            </div>
          </div>

          <div className="flex flex-1 flex-col gap-4 rounded-xl border border-border bg-card p-5 shadow-xs">
            <div className="text-sm font-semibold">{t('nav.access-logs')}</div>
            <div className="flex flex-1 items-end gap-4 pt-2">
              <div className="flex h-44 flex-col justify-between pb-1 text-[10px] text-muted-foreground tabular-nums">
                <span>6000</span>
                <span>4500</span>
                <span>3000</span>
                <span>1500</span>
                <span>0</span>
              </div>
              <div className="grid h-44 flex-1 grid-cols-12 items-end gap-3">
                {chartBars.map((height, index) => (
                  <div key={index} className="rounded-t-sm bg-primary" style={{ height: `${height}%` }} />
                ))}
              </div>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}
