// 按资源类型组装编辑字段，保留已有但已停用的关联选项。
import type { ComponentProps } from 'react';
import type { RecordFieldsProps } from './RecordsPage';
import { Label } from '@/components/ui/label';
import { Input } from '@/components/ui/input';
import { FieldCheckbox, FieldSelect, FieldOption } from '@/components/console-fields';
import { splitIds } from './api';

/**
 * 将字段控件绑定到当前记录草稿和状态更新器。
 */
export function recordFields(editor: RecordFieldsProps['editor'], setEditor: RecordFieldsProps['setEditor']) {
  const set = (key: string, value: unknown) => setEditor((e) => (e ? { ...e, [key]: value } : null));

  const input = (key: string, label: string, props: ComponentProps<typeof Input> = {}) => {
    const raw = editor[key];
    const value = typeof raw === 'string' || typeof raw === 'number' ? raw : '';
    return (
      <Label key={key}>
        {label}
        <Input
          value={value}
          onChange={(e) => set(key, props.type === 'number' ? Number(e.target.value) : e.target.value)}
          {...props}
        />
      </Label>
    );
  };

  const name = (label = '名称') => input('name', label, { required: true, maxLength: 120 });

  const check = (key: string, label: string) => (
    <Label className="check">
      <FieldCheckbox checked={!!editor[key]} onChange={(e) => set(key, e.target.checked)} />
      {label}
    </Label>
  );

  const select = (key: string, label: string, choices: { id: string; name: string }[], required = false) => {
    const raw = editor[key];
    const value = typeof raw === 'string' || typeof raw === 'number' ? String(raw) : '';
    return (
      <Label>
        {label}
        <FieldSelect required={required} value={value} onChange={(e) => set(key, e.target.value)}>
          <FieldOption value="">请选择</FieldOption>
          {choices.map((x) => (
            <FieldOption key={x.id} value={x.id}>
              {x.name}
            </FieldOption>
          ))}
        </FieldSelect>
      </Label>
    );
  };

  const multi = (key: string, label: string, choices: { id?: string; name?: string; active?: number }[]) => {
    const selectedIds = splitIds(editor[key]);
    return (
      <fieldset>
        <legend>{label}</legend>
        {choices.length === 0 ? (
          <p className="text-sm text-muted-foreground">没有可选项。</p>
        ) : (
          choices.map((x) => {
            const id = x.id ?? '';
            return (
              <Label className="check" key={id}>
                <FieldCheckbox
                  disabled={x.active === 0 && !selectedIds.includes(id)}
                  checked={selectedIds.includes(id)}
                  onChange={(e) =>
                    set(key, e.target.checked ? [...selectedIds, id] : selectedIds.filter((v) => v !== id))
                  }
                />
                {x.name}
                {x.active === 0 && '（已停用）'}
              </Label>
            );
          })
        )}
      </fieldset>
    );
  };

  return { set, input, name, check, select, multi };
}
