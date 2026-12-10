import { createContext, useContext } from 'react';

export const PageActions = createContext<(key: string) => boolean>(() => false);

export function usePageActions() {
  return useContext(PageActions);
}
