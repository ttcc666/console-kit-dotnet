// 每次挂载工作区都创建独立状态，分别通知导航、语言和实时数据刷新。
import { createStore } from 'zustand/vanilla';

type WorkspaceUi = {
  navigationRevision: number;
  localeRevision: number;
  liveRevision: number;
  refreshNavigation: () => void;
  refreshLocale: () => void;
  refreshLive: () => void;
};

// New store per mounted signed-in workspace. No credentials, permissions,
// form drafts, or server query data are stored or persisted here.
/**
 * 为一次工作区挂载创建独立 Zustand 状态，避免刷新信号跨工作区传播。
 * @returns 带导航、语言及实时数据刷新操作的 store。
 */
export function createWorkspaceStore() {
  return createStore<WorkspaceUi>((set) => ({
    navigationRevision: 0,
    localeRevision: 0,
    liveRevision: 0,
    /**
     * 递增导航版本，触发订阅该版本的菜单或权限读取。
     */
    refreshNavigation: () => set((s) => ({ navigationRevision: s.navigationRevision + 1 })),
    /**
     * 递增语言版本，使词条使用方重新读取当前语言资源。
     */
    refreshLocale: () => set((s) => ({ localeRevision: s.localeRevision + 1 })),
    /**
     * 递增实时版本，使订阅页面重新拉取公告或统计。
     */
    refreshLive: () => set((s) => ({ liveRevision: s.liveRevision + 1 })),
  }));
}
