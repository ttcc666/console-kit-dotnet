// 在 HTML 挂载节点启动 React 应用并接入所需的上下文。
import { QueryClientProvider } from '@tanstack/react-query';
import { queryClient } from '@/shared/api/query';
import { createRoot } from 'react-dom/client';
import { ThemeProvider } from '@/context/theme-provider';
import { DirectionProvider } from '@/context/direction-provider';
import { RouterProvider } from '@tanstack/react-router';
import { router } from '@/app/router';
import './styles/index.css';
import './style.css';

const root = document.querySelector('#root');
if (!root) throw new Error('缺少应用挂载点。');
createRoot(root).render(
  <QueryClientProvider client={queryClient}>
    <ThemeProvider>
      <DirectionProvider>
        <RouterProvider router={router} />
      </DirectionProvider>
    </ThemeProvider>
  </QueryClientProvider>,
);
