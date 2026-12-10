// 配置 Orval 的输入契约、输出位置和网络请求适配器。
import { defineConfig } from 'orval';

export default defineConfig({
  consoleKit: {
    input: { target: './contracts/openapi.json' },
    output: {
      mode: 'tags-split',
      target: './src/generated/endpoints',
      schemas: './src/generated/model',
      client: 'axios-functions',
      httpClient: 'axios',
      clean: true,
      headers: false,
      indexFiles: true,
      urlEncodeParameters: true,
      override: {
        /**
         * 返回生成文件的来源标记，供 Orval 写入文件头。
         * @returns 包含生成声明的文本行数组。
         */
        header: () => ['Generated from ASP.NET Core OpenAPI by Orval. Do not edit.'],
        mutator: { path: './src/shared/api/orval.ts', name: 'orvalRequest' },
      },
    },
  },
});
