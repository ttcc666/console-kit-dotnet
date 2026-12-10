// 将表单状态与 schema 校验连接起来，使字段错误能回到对应控件。
import { zodResolver } from '@hookform/resolvers/zod';
import { useForm, type DefaultValues, type FieldValues } from 'react-hook-form';
import type { z } from 'zod';

// Input and output are the same shape for these forms. Schemas that transform
// types should specify separate Input/Output generics directly with useForm.
/**
 * 使用 Zod resolver 和初始值创建 React Hook Form 表单。
 * @typeParam T - 表单字段集合的类型。
 * @param schema - 负责解析与校验数据的 Zod schema。
 * @param defaultValues - 初次构建表单的字段默认值。
 * @returns 具备关联字段类型的表单状态与操作方法。
 */
export function useSchemaForm<T extends FieldValues>(
  schema: z.ZodType<T, T>,
  defaultValues: DefaultValues<T>,
) {
  return useForm<T, unknown, T>({ resolver: zodResolver(schema), defaultValues });
}
