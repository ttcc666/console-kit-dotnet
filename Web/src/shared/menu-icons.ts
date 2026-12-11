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
