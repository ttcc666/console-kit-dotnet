// 为密码输入框提供可见性切换按钮。
import { Eye, EyeOff } from 'lucide-react';
import { type ComponentProps, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { cn } from '@/lib/utils';

type PasswordInputProps = Omit<ComponentProps<typeof Input>, 'type'> & {
  showLabel: string;
  hideLabel: string;
};

/**
 * 封装带明文/密文切换按钮的密码输入框，保留原生表单与校验属性。
 */
export function PasswordInput({ className, disabled, showLabel, hideLabel, ...props }: PasswordInputProps) {
  const [showPassword, setShowPassword] = useState(false);

  return (
    <div className="relative rounded-md">
      <Input
        type={showPassword ? 'text' : 'password'}
        className={cn('pe-9', className)}
        disabled={disabled}
        {...props}
      />
      <Button
        type="button"
        size="icon"
        variant="ghost"
        disabled={disabled}
        aria-label={showPassword ? hideLabel : showLabel}
        aria-pressed={showPassword}
        className="absolute end-1 top-1/2 size-7 -translate-y-1/2 rounded-md text-muted-foreground"
        onClick={() => setShowPassword((prev) => !prev)}
      >
        {showPassword ? <Eye aria-hidden="true" /> : <EyeOff aria-hidden="true" />}
      </Button>
    </div>
  );
}
