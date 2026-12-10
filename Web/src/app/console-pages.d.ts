declare module 'virtual:console-pages' {
  export const manifestVersion: string;
  export const pages: ReadonlyArray<{
    key: string;
    label: string;
    scope: 'tenant' | 'platform';
    policy: string;
    icon: typeof import('lucide-react').Users;
    ownHeading: boolean;
    load: () => Promise<{ default: import('react').ComponentType }>;
  }>;
}
