import {
  Activity,
  Bell,
  FileText,
  Folder,
  Home,
  type LucideIcon,
  Settings,
  Shield,
  Users,
} from 'lucide-react';

export const menuIcons: Record<string, LucideIcon> = {
  folder: Folder,
  settings: Settings,
  users: Users,
  shield: Shield,
  file: FileText,
  activity: Activity,
  home: Home,
  bell: Bell,
};
export const iconLabels: Record<string, string> = {
  folder: '目录',
  settings: '设置',
  users: '用户',
  shield: '权限',
  file: '文件',
  activity: '监控',
  home: '首页',
  bell: '通知',
};
