import type { ReactNode } from 'react';
import { useRef } from 'react';
import { ErrorAlert } from '@/components/console-fields';
import { Button } from '@/components/ui/button';
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert';
import {
  AlertDialog,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '@/components/ui/alert-dialog';
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Check, Trash2, TriangleAlert, X } from 'lucide-react';
import { useTranslator } from '@/shared/workspace-context';

type Close = () => void;

/**
 * 展示可调整宽度的管理对话框，按忙碌状态控制关闭并恢复原焦点。
 * @param props - 构造 AdminDialog 的属性对象。
 * @param props.title - 区域的可见标题。
 * @param props.description - 关联当前面板或操作的说明文本。
 * @param props.onClose - 请求关闭对话框时调用。
 * @param props.busy - 异步操作是否进行中，用于禁用重复操作，默认 false。
 * @param props.wide - 是否使用更宽的对话框布局，默认 false。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @returns 以 Dialog 为根的界面节点。
 */
export function AdminDialog({
  title,
  description,
  onClose,
  busy = false,
  wide = false,
  children,
}: {
  title: ReactNode;
  description?: ReactNode;
  onClose: Close;
  busy?: boolean;
  wide?: boolean;
  children?: ReactNode;
}) {
  const t = useTranslator();
  const originalFocus = useRef<HTMLElement | null>(null);
  if (
    originalFocus.current === null &&
    typeof document !== 'undefined' &&
    document.activeElement instanceof HTMLElement
  )
    originalFocus.current = document.activeElement;
  return (
    <Dialog
      open
      onOpenChange={(open) => {
        if (!open && !busy) onClose();
      }}
    >
      <DialogContent
        showCloseButton={false}
        className={
          'console-content admin-dialog z-[61] block overflow-y-auto overscroll-contain p-4 sm:p-6 ' +
          (wide ? 'sm:max-w-4xl' : 'sm:max-w-xl')
        }
        onInteractOutside={(e) => e.preventDefault()}
        onEscapeKeyDown={(e) => {
          if (busy) e.preventDefault();
        }}
        onCloseAutoFocus={(e) => {
          if (originalFocus.current?.isConnected) {
            e.preventDefault();
            originalFocus.current.focus({ preventScroll: true });
          }
        }}
      >
        <DialogHeader className="mb-4 flex-row items-start justify-between gap-3 text-start">
          <div className="min-w-0">
            <DialogTitle className="!mt-0 max-w-full break-words">{title}</DialogTitle>
            <DialogDescription>{description || t('shell.dialog_default_description')}</DialogDescription>
          </div>
          <DialogClose asChild>
            <Button
              type="button"
              variant="ghost"
              size="icon"
              className="-me-1 shrink-0"
              aria-label={t('shell.close_dialog')}
              disabled={busy}
            >
              <X />
            </Button>
          </DialogClose>
        </DialogHeader>
        {children}
      </DialogContent>
    </Dialog>
  );
}

/**
 * 在页面内显示待确认操作的提示和执行、取消按钮。
 * @param props - 构造 ConfirmBar 的属性对象。
 * @param props.title - 区域的可见标题。
 * @param props.confirm - 确认执行当前操作的回调。
 * @param props.close - 取消当前确认的回调。
 * @param props.busy - 异步操作是否进行中，用于禁用重复操作。
 * @param props.children - 放入该组件内容区域的 React 节点。
 * @returns 以 Alert 为根的界面节点。
 */
export function ConfirmBar({
  title,
  confirm,
  close,
  busy,
  children,
}: {
  title: ReactNode;
  confirm: Close;
  close: Close;
  busy?: boolean;
  children?: ReactNode;
}) {
  const t = useTranslator();
  return (
    <Alert variant="destructive" className="my-3">
      <TriangleAlert aria-hidden="true" />
      <AlertTitle>{title}</AlertTitle>
      <AlertDescription>
        {children && <p className="text-sm">{children}</p>}
        <div className="mt-2 flex flex-wrap gap-2">
          <Button type="button" variant="destructive" size="sm" disabled={busy} onClick={confirm}>
            <Check data-icon="inline-start" aria-hidden="true" />
            {t('shell.confirm')}
          </Button>
          <Button type="button" variant="outline" size="sm" disabled={busy} onClick={close}>
            <X data-icon="inline-start" aria-hidden="true" />
            {t('shell.cancel')}
          </Button>
        </div>
      </AlertDescription>
    </Alert>
  );
}

/**
 * 展示需要明确确认的操作，支持显示错误并在处理期间限制关闭。
 * @param props - 构造 ConfirmDialog 的属性对象。
 * @param props.title - 区域的可见标题。
 * @param props.description - 关联当前面板或操作的说明文本。
 * @param props.error - 当前操作要展示的错误消息。
 * @param props.onClose - 请求关闭对话框时调用。
 * @param props.onConfirm - 确认按钮触发的操作。
 * @param props.busy - 异步操作是否进行中，用于禁用重复操作。
 * @returns 以 AlertDialog 为根的界面节点。
 */
export function ConfirmDialog({
  title,
  description,
  error,
  onClose,
  onConfirm,
  busy,
}: {
  title: ReactNode;
  description?: ReactNode;
  error?: ReactNode;
  onClose: Close;
  onConfirm: Close;
  busy?: boolean;
}) {
  const t = useTranslator();
  const origin = useRef(document.activeElement instanceof HTMLElement ? document.activeElement : null);
  return (
    <AlertDialog
      open
      onOpenChange={(open) => {
        if (!open && !busy) onClose();
      }}
    >
      <AlertDialogContent
        className="console-content admin-dialog z-[61] overflow-y-auto"
        onEscapeKeyDown={(e) => {
          if (busy) e.preventDefault();
        }}
        onCloseAutoFocus={(e) => {
          if (origin.current?.isConnected) {
            e.preventDefault();
            origin.current.focus({ preventScroll: true });
          }
        }}
      >
        <AlertDialogHeader>
          <AlertDialogTitle>{title}</AlertDialogTitle>
          <AlertDialogDescription>{description}</AlertDialogDescription>
        </AlertDialogHeader>
        {error && <ErrorAlert>{error}</ErrorAlert>}
        <AlertDialogFooter>
          <AlertDialogCancel disabled={busy}>
            <X data-icon="inline-start" aria-hidden="true" />
            {t('shell.cancel')}
          </AlertDialogCancel>
          <Button type="button" variant="destructive" disabled={busy} onClick={onConfirm}>
            <Trash2 data-icon="inline-start" aria-hidden="true" />
            {t('shell.confirm_delete')}
          </Button>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}
