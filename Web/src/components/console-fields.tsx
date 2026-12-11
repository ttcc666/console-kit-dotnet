// 统一管理表单的选项、复选框及错误和状态提示。
import React, { Children, isValidElement, useEffect, useId, useRef, useState } from 'react';
import type { ComponentProps, ReactElement, ReactNode } from 'react';
import { CalendarIcon, ChevronDown, Info, TriangleAlert, X } from 'lucide-react';
import { format } from 'date-fns';
import type { DateRange } from 'react-day-picker';
import { enUS, zhCN } from 'react-day-picker/locale';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { Calendar } from '@/components/ui/calendar';
import { Checkbox } from '@/components/ui/checkbox';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { Input } from '@/components/ui/input';
import { Popover, PopoverContent, PopoverTrigger } from '@/components/ui/popover';
import { Separator } from '@/components/ui/separator';
import { useDirection } from '@/context/direction-provider';
import { useTranslator, useWorkspace } from '@/shared/workspace-context';
import {
  Select,
  SelectContent,
  SelectGroup,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';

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
  const t = useTranslator();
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
          <SelectValue placeholder={blank?.children || t('shell.select_option')} />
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
          {t('shell.select_required')}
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

const HOURS = Array.from({ length: 24 }, (_, i) => String(i).padStart(2, '0'));
const MINUTES = Array.from({ length: 60 }, (_, i) => String(i).padStart(2, '0'));

function parseDateTimeValue(raw: string): { date: Date; hours: string; minutes: string } | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})/.exec(raw.trim());
  if (!match) return null;
  const year = Number(match[1]);
  const month = Number(match[2]);
  const day = Number(match[3]);
  const hour = Number(match[4]);
  const minute = Number(match[5]);
  const date = new Date(year, month - 1, day, hour, minute);
  if (Number.isNaN(date.getTime())) return null;
  return { date, hours: match[4], minutes: match[5] };
}

function formatDateTimeValue(date: Date, hours: string, minutes: string): string {
  const yyyy = String(date.getFullYear()).padStart(4, '0');
  const mm = String(date.getMonth() + 1).padStart(2, '0');
  const dd = String(date.getDate()).padStart(2, '0');
  return `${yyyy}-${mm}-${dd}T${hours}:${minutes}`;
}

function TimeFields({
  label,
  hours,
  minutes,
  onChange,
}: {
  label: string;
  hours: string;
  minutes: string;
  onChange: (part: 'hour' | 'minute', value: string) => void;
}) {
  return (
    <div className="flex items-center gap-1.5">
      <span className="text-xs text-muted-foreground">{label}</span>
      <Select value={hours} onValueChange={(v) => onChange('hour', v)}>
        <SelectTrigger size="sm" className="w-[4.25rem] tabular-nums">
          <SelectValue />
        </SelectTrigger>
        <SelectContent className="z-[80] max-h-56">
          <SelectGroup>
            {HOURS.map((h) => (
              <SelectItem key={h} value={h}>
                {h}
              </SelectItem>
            ))}
          </SelectGroup>
        </SelectContent>
      </Select>
      <span className="text-muted-foreground">:</span>
      <Select value={minutes} onValueChange={(v) => onChange('minute', v)}>
        <SelectTrigger size="sm" className="w-[4.25rem] tabular-nums">
          <SelectValue />
        </SelectTrigger>
        <SelectContent className="z-[80] max-h-56">
          <SelectGroup>
            {MINUTES.map((m) => (
              <SelectItem key={m} value={m}>
                {m}
              </SelectItem>
            ))}
          </SelectGroup>
        </SelectContent>
      </Select>
    </div>
  );
}

/**
 * 基于 shadcn Popover 与 Calendar 的日期时间选择器，输出与本地日期时间表单一致的 YYYY-MM-DDTHH:mm 值。
 */
export function DateTimePicker({
  name,
  value,
  defaultValue = '',
  onValueChange,
  id,
  placeholder,
  disabled = false,
  className,
}: {
  name?: string;
  value?: string;
  defaultValue?: string;
  onValueChange?: (value: string) => void;
  id?: string;
  placeholder?: string;
  disabled?: boolean;
  className?: string;
}) {
  const { t, locale } = useWorkspace();
  const [open, setOpen] = useState(false);
  const [saved, setSaved] = useState(() => defaultValue);
  const triggerRef = useRef<HTMLButtonElement | null>(null);
  const current = value === undefined ? saved : value;
  const parsed = current ? parseDateTimeValue(current) : null;
  const rdpLocale = locale.activeLocale.toLowerCase().startsWith('zh') ? zhCN : enUS;

  useEffect(() => {
    const form = triggerRef.current?.closest('form');
    if (!form) return;
    const reset = () => {
      if (value === undefined) setSaved(defaultValue);
    };
    form.addEventListener('reset', reset);
    return () => form.removeEventListener('reset', reset);
  }, [defaultValue, value]);

  function commit(next: string) {
    if (value === undefined) setSaved(next);
    onValueChange?.(next);
  }

  function handleDaySelect(day: Date | undefined) {
    if (!day) {
      commit('');
      return;
    }
    const hours = parsed?.hours ?? '00';
    const minutes = parsed?.minutes ?? '00';
    commit(formatDateTimeValue(day, hours, minutes));
  }

  function handleTimeChange(part: 'hour' | 'minute', nextPart: string) {
    const baseDate = parsed?.date ?? new Date();
    const hours = part === 'hour' ? nextPart : (parsed?.hours ?? '00');
    const minutes = part === 'minute' ? nextPart : (parsed?.minutes ?? '00');
    commit(formatDateTimeValue(baseDate, hours, minutes));
  }

  return (
    <>
      <Popover modal open={open} onOpenChange={setOpen}>
        <PopoverTrigger asChild>
          <Button
            id={id}
            ref={triggerRef}
            data-field-control="true"
            type="button"
            variant="outline"
            disabled={disabled}
            className={'w-full min-w-0 justify-start font-normal tabular-nums ' + (className || '')}
          >
            <CalendarIcon data-icon="inline-start" aria-hidden="true" />
            {parsed ? (
              format(parsed.date, 'yyyy-MM-dd HH:mm')
            ) : (
              <span className="truncate text-muted-foreground">
                {placeholder ?? t('shell.pick_datetime')}
              </span>
            )}
          </Button>
        </PopoverTrigger>
        <PopoverContent align="start" className="z-[70] w-auto p-0">
          <Calendar
            mode="single"
            locale={rdpLocale}
            captionLayout="dropdown"
            selected={parsed?.date}
            defaultMonth={parsed?.date}
            onSelect={handleDaySelect}
          />
          <Separator />
          <div className="flex items-center justify-between gap-2 p-3">
            <TimeFields
              label={t('shell.time')}
              hours={parsed?.hours ?? '00'}
              minutes={parsed?.minutes ?? '00'}
              onChange={handleTimeChange}
            />
            {current && (
              <Button
                type="button"
                variant="ghost"
                size="sm"
                onClick={() => {
                  commit('');
                  setOpen(false);
                }}
              >
                <X data-icon="inline-start" aria-hidden="true" />
                {t('shell.clear')}
              </Button>
            )}
          </div>
        </PopoverContent>
      </Popover>
      {name && (
        <Input type="hidden" aria-hidden="true" name={name} value={current} readOnly disabled={disabled} />
      )}
    </>
  );
}

/**
 * 基于 shadcn Popover 与双月范围 Calendar 的成对起止时间选择器，向表单输出两个 YYYY-MM-DDTHH:mm 隐藏字段。
 */
export function DateTimeRangePicker({
  fromName,
  toName,
  defaultFrom = '',
  defaultTo = '',
  id,
  placeholder,
  disabled = false,
  className,
}: {
  fromName?: string;
  toName?: string;
  defaultFrom?: string;
  defaultTo?: string;
  id?: string;
  placeholder?: string;
  disabled?: boolean;
  className?: string;
}) {
  const { t, locale } = useWorkspace();
  const [open, setOpen] = useState(false);
  const [rangeState, setRangeState] = useState(() => ({ from: defaultFrom, to: defaultTo }));
  const triggerRef = useRef<HTMLButtonElement | null>(null);
  const parsedFrom = rangeState.from ? parseDateTimeValue(rangeState.from) : null;
  const parsedTo = rangeState.to ? parseDateTimeValue(rangeState.to) : null;
  const rdpLocale = locale.activeLocale.toLowerCase().startsWith('zh') ? zhCN : enUS;

  useEffect(() => {
    const form = triggerRef.current?.closest('form');
    if (!form) return;
    const reset = () => setRangeState({ from: defaultFrom, to: defaultTo });
    form.addEventListener('reset', reset);
    return () => form.removeEventListener('reset', reset);
  }, [defaultFrom, defaultTo]);

  function handleRangeSelect(selected: DateRange | undefined) {
    if (!selected?.from) {
      setRangeState({ from: '', to: '' });
      return;
    }
    const nextFrom = formatDateTimeValue(
      selected.from,
      parsedFrom?.hours ?? '00',
      parsedFrom?.minutes ?? '00',
    );
    const nextTo = selected.to
      ? formatDateTimeValue(selected.to, parsedTo?.hours ?? '23', parsedTo?.minutes ?? '59')
      : '';
    setRangeState({ from: nextFrom, to: nextTo });
  }

  function handleTimeChange(edge: 'from' | 'to', part: 'hour' | 'minute', nextPart: string) {
    if (edge === 'from') {
      const baseDate = parsedFrom?.date ?? new Date();
      const hours = part === 'hour' ? nextPart : (parsedFrom?.hours ?? '00');
      const minutes = part === 'minute' ? nextPart : (parsedFrom?.minutes ?? '00');
      setRangeState((prev) => ({ ...prev, from: formatDateTimeValue(baseDate, hours, minutes) }));
      return;
    }
    const baseDate = parsedTo?.date ?? parsedFrom?.date ?? new Date();
    const hours = part === 'hour' ? nextPart : (parsedTo?.hours ?? '23');
    const minutes = part === 'minute' ? nextPart : (parsedTo?.minutes ?? '59');
    setRangeState((prev) => ({
      from: prev.from || formatDateTimeValue(baseDate, '00', '00'),
      to: formatDateTimeValue(baseDate, hours, minutes),
    }));
  }

  return (
    <>
      <Popover modal open={open} onOpenChange={setOpen}>
        <PopoverTrigger asChild>
          <Button
            id={id}
            ref={triggerRef}
            data-field-control="true"
            type="button"
            variant="outline"
            disabled={disabled}
            className={'w-full min-w-0 justify-start font-normal tabular-nums ' + (className || '')}
          >
            <CalendarIcon data-icon="inline-start" aria-hidden="true" />
            {parsedFrom ? (
              <span className="truncate">
                {format(parsedFrom.date, 'yyyy-MM-dd HH:mm')}
                {' — '}
                {parsedTo ? format(parsedTo.date, 'yyyy-MM-dd HH:mm') : '…'}
              </span>
            ) : (
              <span className="truncate text-muted-foreground">
                {placeholder ?? t('shell.pick_datetime_range')}
              </span>
            )}
          </Button>
        </PopoverTrigger>
        <PopoverContent align="start" className="z-[70] w-auto max-w-[calc(100vw-2rem)] p-0">
          <Calendar
            mode="range"
            numberOfMonths={2}
            locale={rdpLocale}
            captionLayout="dropdown"
            selected={{ from: parsedFrom?.date, to: parsedTo?.date }}
            defaultMonth={parsedFrom?.date}
            onSelect={handleRangeSelect}
          />
          <Separator />
          <div className="flex flex-wrap items-center justify-between gap-3 p-3">
            <div className="flex flex-wrap items-center gap-3">
              <TimeFields
                label={t('shell.start_time')}
                hours={parsedFrom?.hours ?? '00'}
                minutes={parsedFrom?.minutes ?? '00'}
                onChange={(part, val) => handleTimeChange('from', part, val)}
              />
              <TimeFields
                label={t('shell.end_time')}
                hours={parsedTo?.hours ?? '23'}
                minutes={parsedTo?.minutes ?? '59'}
                onChange={(part, val) => handleTimeChange('to', part, val)}
              />
            </div>
            {(rangeState.from || rangeState.to) && (
              <Button
                type="button"
                variant="ghost"
                size="sm"
                onClick={() => {
                  setRangeState({ from: '', to: '' });
                  setOpen(false);
                }}
              >
                <X data-icon="inline-start" aria-hidden="true" />
                {t('shell.clear')}
              </Button>
            )}
          </div>
        </PopoverContent>
      </Popover>
      {fromName && (
        <Input
          type="hidden"
          aria-hidden="true"
          name={fromName}
          value={rangeState.from}
          readOnly
          disabled={disabled}
        />
      )}
      {toName && (
        <Input
          type="hidden"
          aria-hidden="true"
          name={toName}
          value={rangeState.to}
          readOnly
          disabled={disabled}
        />
      )}
    </>
  );
}
