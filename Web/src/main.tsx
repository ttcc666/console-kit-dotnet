// 在 HTML 挂载节点启动 React 应用并接入所需的上下文。
import { QueryClientProvider } from '@tanstack/react-query';
import { queryClient } from '@/shared/api/query';
import { createRoot } from 'react-dom/client';
import { ThemeProvider } from '@/context/theme-provider';
import { DirectionProvider } from '@/context/direction-provider';
import { RouterProvider } from '@tanstack/react-router';
import { router } from '@/app/router';
import { createTranslator, detectLocale } from '@/shared/i18n';
import { TranslatorProvider } from '@/shared/workspace-context';
import './styles/index.css';
import './style.css';

const root = document.querySelector('#root');
if (!root) throw new Error('缺少应用挂载点。');
const rootTranslator = createTranslator(detectLocale());
createRoot(root).render(
  <QueryClientProvider client={queryClient}>
    <ThemeProvider>
      <DirectionProvider>
        <TranslatorProvider value={rootTranslator}>
          <RouterProvider router={router} />
        </TranslatorProvider>
      </DirectionProvider>
    </ThemeProvider>
  </QueryClientProvider>,
);
