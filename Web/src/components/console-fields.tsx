// 统一管理表单的选项、复选框及错误和状态提示。
import React, { Children, isValidElement, useEffect, useId, useRef, useState } from 'react';
import type { ComponentProps, ReactElement, ReactNode } from 'react';
import { ChevronDown, Info, TriangleAlert } from 'lucide-react';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { Checkbox } from '@/components/ui/checkbox';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { Input } from '@/components/ui/input';
import { useDirection } from '@/context/direction-provider';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';

// Describes one item for FieldSelect; the pinned shadcn SelectItem owns the rendered option.
type OptionProps = { value?: string | number | null; disabled?: boolean; children?: ReactNode };
/**
 * 作为 FieldSelect 读取的选项描述，标签和值由父组件收集。
 * @param _props - 声明选项的值、显示文本和可选状态，供父选择器读取。
 * @returns 固定返回 null。
 */
export function FieldOption(_props: OptionProps) {
  return null;
}
/**
 * 将声明式选项转换为选择菜单，与表单提交、必填校验及原生 reset 事件联动。
 * @param props - 构造 FieldSelect 的属性对象。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @param props.value - 受控模式的选中值。
 * @param props.defaultValue - 非受控模式初次显示的值。
 * @param props.name - 写入表单的隐藏字段名。
 * @param props.required - 是否必须选择非空值，默认 false。
 * @param props.disabled - 是否禁止用户操作，默认 false。
 * @param props.onChange - 接收兼容表单事件的变更处理函数。
 * @param props.onValueChange - 接收选中值的变更处理函数。
 * @param props.id - 当前操作使用的标识。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @returns 供 React 渲染的界面节点。
 */
export function FieldSelect({
  children,
  value,
  defaultValue,
  name,
  required = false,
  disabled = false,
  onChange,
  onValueChange,
  id,
  className,
}: {
  children?: ReactNode;
  value?: string | number | null;
  defaultValue?: string | number | null;
  name?: string;
  required?: boolean;
  disabled?: boolean;
  onChange?: (e: { target: { value: string } }) => void;
  onValueChange?: (value: string) => void;
  id?: string;
  className?: string;
}) {
  const empty = 'option:';
  const { dir } = useDirection();
  const choices = Children.toArray(children)
    .filter(
      (child): child is ReactElement<OptionProps> => isValidElement(child) && child.type === FieldOption,
    )
    .map((child) => ({ key: child.key, ...child.props, value: String(child.props.value ?? '') }));
  const blank = choices.find((choice) => choice.value === '');
  const first = choices.find((choice) => !choice.disabled)?.value ?? '';
  const [saved, setSaved] = useState(() => (defaultValue === undefined ? first : String(defaultValue))),
    [invalid, setInvalid] = useState(false);
  const selected = value === undefined ? saved : String(value ?? '');
  const trigger = useRef<HTMLButtonElement | null>(null);
  const fallback = useId();
  const fieldId = id || fallback;
  const hasSelection = choices.some((choice) => choice.value === selected);
  useEffect(() => {
    const form = trigger.current?.closest('form');
    if (!form) return;
    /**
     * 将非受控选择恢复到默认或首个值，并清除必填校验提示。
     */
    const reset = () => {
      if (value === undefined) setSaved(defaultValue === undefined ? first : String(defaultValue));
      setInvalid(false);
    };
    /**
     * 必填且启用的选择框缺少有效选项时拦截表单提交，将焦点移至触发器。
     * @param e - 当前控件或表单触发的事件。
     */
    const validate = (e: Event) => {
      if (required && !disabled && (!selected || !hasSelection)) {
        e.preventDefault();
        e.stopPropagation();
        setInvalid(true);
        trigger.current?.focus();
      }
    };
    form.addEventListener('reset', reset);
    form.addEventListener('submit', validate);
    return () => {
      form.removeEventListener('reset', reset);
      form.removeEventListener('submit', validate);
    };
  }, [defaultValue, first, value, required, disabled, selected, hasSelection]);
  /**
   * 去掉内部选项编码前缀，更新选择并向两种变更回调发送实际值。
   * @param option - 含内部前缀的选项值。
   */
  function select(option: string) {
    const next = option.slice(empty.length);
    setSaved(next);
    setInvalid(false);
    onValueChange?.(next);
    onChange?.({ target: { value: next } });
  }
  // Keep the optional empty choice selectable without leaking its internal value to FormData.
  const radixValue = hasSelection && (selected !== '' || !required) ? empty + selected : '';
  return (
    <>
      <Select dir={dir} value={radixValue} onValueChange={select} disabled={disabled}>
        <SelectTrigger
          id={fieldId}
          ref={trigger}
          aria-required={required || undefined}
          aria-invalid={invalid || undefined}
          aria-describedby={invalid ? fieldId + '-error' : undefined}
          className={'w-full min-w-0 ' + (className || '')}
        >
          <SelectValue placeholder={blank?.children || '请选择'} />
        </SelectTrigger>
        <SelectContent className="z-[70] max-w-[calc(100vw-1rem)]">
          {choices
            .filter((choice) => !(required && choice.value === ''))
            .map((choice) => (
              <SelectItem
                key={choice.key ?? choice.value}
                value={empty + choice.value}
                disabled={choice.disabled}
              >
                {choice.children}
              </SelectItem>
            ))}
        </SelectContent>
      </Select>
      {name && (
        <Input
          type="hidden"
          aria-hidden="true"
          name={name}
          value={hasSelection ? selected : ''}
          readOnly
          disabled={disabled}
        />
      )}
      {invalid && (
        <span id={fieldId + '-error'} className="text-xs text-destructive" role="alert">
          请选择一项。
        </span>
      )}
    </>
  );
}

/**
 * 将底层复选框三态通知传给调用方，同时提供带布尔 checked 的表单事件。
 * @param props - 构造 FieldCheckbox 的属性对象。 转交给 Checkbox 的其余属性，包括该元素支持的事件与可访问性属性。
 * @param props.onCheckedChange - 接收底层复选框三态值的回调。
 * @param props.onChange - 接收兼容表单事件的变更处理函数。
 * @returns 以 Checkbox 为根的界面节点。
 */
export function FieldCheckbox({
  onCheckedChange,
  onChange,
  ...props
}: Omit<ComponentProps<typeof Checkbox>, 'onChange'> & {
  onChange?: (e: { target: { checked: boolean } }) => void;
}) {
  return (
    <Checkbox
      {...props}
      onCheckedChange={(state) => {
        // 分别通知三态复选框和需要布尔 checked 的表单调用方。
        onCheckedChange?.(state);
        onChange?.({ target: { checked: state === true } });
      }}
    />
  );
}
/**
 * 以错误样式显示可换行的诊断消息，允许较长的字段或服务端错误完整呈现。
 * @param props - 构造 ErrorAlert 的属性对象。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @returns 以 Alert 为根的界面节点。
 */
export function ErrorAlert({ children }: { children?: ReactNode }) {
  return (
    <Alert variant="destructive" className="mb-3 [overflow-wrap:anywhere]">
      <TriangleAlert aria-hidden="true" />
      <AlertDescription>{children}</AlertDescription>
    </Alert>
  );
}
/**
 * 使用 status 角色发布操作反馈，辅助技术可在状态更新时朗读内容。
 * @param props - 构造 StatusAlert 的属性对象。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @returns 以 Alert 为根的界面节点。
 */
export function StatusAlert({ children }: { children?: ReactNode }) {
  return (
    <Alert role="status" className="mb-3">
      <Info aria-hidden="true" />
      <AlertDescription className="[overflow-wrap:anywhere]">{children}</AlertDescription>
    </Alert>
  );
}

/**
 * 把辅助内容放在可收起区域中，由带文字的按钮切换展开状态。
 * @param props - 构造 Disclosure 的属性对象。
 * @param props.label - 界面显示或验收使用的标签文本。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @param props.className - 附加到根元素的样式类，将与组件内置样式合并。
 * @param props.defaultOpen - 非受控模式的初始展开状态，默认 false。
 * @returns 以 Collapsible 为根的界面节点。
 */
export function Disclosure({
  label,
  children,
  className,
  defaultOpen = false,
}: {
  label: ReactNode;
  children?: ReactNode;
  className?: string;
  defaultOpen?: boolean;
}) {
  return (
    <Collapsible className={className} defaultOpen={defaultOpen}>
      <CollapsibleTrigger asChild>
        <Button
          type="button"
          variant="ghost"
          size="sm"
          className="group/disclosure h-auto min-h-8 justify-start whitespace-normal text-start"
        >
          <ChevronDown
            className="transition-transform group-data-[state=closed]/disclosure:-rotate-90"
            aria-hidden="true"
          />
          {label}
        </Button>
      </CollapsibleTrigger>
      <CollapsibleContent className="pt-2">{children}</CollapsibleContent>
    </Collapsible>
  );
}
