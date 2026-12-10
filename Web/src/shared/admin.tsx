// 保留旧导入路径，将管理 UI 组件按职责转发到独立模块。
export { AdminDialog, ConfirmBar, ConfirmDialog } from './admin/dialogs';
export { Details, FetchState, Panel, RowActions } from './admin/presentation';
export { FacetFilter, RecordsTable } from './admin/records-table';
export { asArray, esc, timestamp } from './admin/utils';
export {
  AdminPreferences,
  TableDensity,
  Pager,
  PageSearch,
  useAdminPreferences,
  usePageSearch,
  useTablePreferences,
} from './table-pagination';
