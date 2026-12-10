import { lazy } from 'react';
import { pages } from 'virtual:console-pages';

export { manifestVersion } from 'virtual:console-pages';

function routes(scope: 'tenant' | 'platform') {
  return Object.freeze(
    Object.fromEntries(
      pages
        .filter((page) => page.scope === scope)
        .map(
          (page) =>
            [
              page.key,
              {
                label: page.label,
                icon: page.icon,
                ownHeading: page.ownHeading,
                View: lazy(page.load),
                allowed: (
                  user: { owner?: boolean; platformAdmin?: boolean },
                  flags?: { docs?: boolean } | null,
                ) => {
                  switch (page.policy) {
                    case '@admin':
                      return !!user.platformAdmin;
                    case '@owner':
                      return !!user.owner;
                    case '@docs':
                      return !!flags?.docs;
                    case '@flags':
                      return !!flags;
                    default:
                      return true;
                  }
                },
              },
            ] as const,
        ),
    ),
  );
}

export const tenantRoutes = routes('tenant');
export const platformRoutes = routes('platform');
export const dashboardRoute = tenantRoutes.overview;
