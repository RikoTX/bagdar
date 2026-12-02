import type { ComponentProps, ReactNode } from "react";
import { cn } from "@/lib/cn";
import { Text } from "./text";

/** Общий вид полей ввода: высота 40, радиус 12, тонкая линия steel. */
export const fieldClass =
  "rounded-xl border border-steel bg-paper px-12 text-body text-ink placeholder:text-slate disabled:bg-cloud aria-invalid:border-danger";

type LabelProps = {
  label: string;
  /** Подсказка под полем или дата изменения */
  hint?: ReactNode;
  className?: string;
  children: ReactNode;
};

/** Подпись над полем и подсказка под ним. */
export function FieldLabel({ label, hint, className, children }: LabelProps) {
  return (
    <label className={cn("flex flex-col gap-8", className)}>
      <Text as="span" variant="small" tone="slate">
        {label}
      </Text>
      {children}
      {hint && (
        <Text as="span" variant="small" tone="slate">
          {hint}
        </Text>
      )}
    </label>
  );
}

type InputFieldProps = ComponentProps<"input"> & { label: string; hint?: ReactNode };

export function InputField({ label, hint, className, ...props }: InputFieldProps) {
  return (
    <FieldLabel label={label} hint={hint} className={className}>
      <input className={cn(fieldClass, "h-40")} {...props} />
    </FieldLabel>
  );
}

type TextAreaFieldProps = ComponentProps<"textarea"> & { label: string; hint?: ReactNode };

export function TextAreaField({ label, hint, className, rows = 3, ...props }: TextAreaFieldProps) {
  return (
    <FieldLabel label={label} hint={hint} className={className}>
      <textarea rows={rows} className={cn(fieldClass, "py-8")} {...props} />
    </FieldLabel>
  );
}

type SelectFieldProps = ComponentProps<"select"> & { label: string; hint?: ReactNode };

export function SelectField({ label, hint, className, children, ...props }: SelectFieldProps) {
  return (
    <FieldLabel label={label} hint={hint} className={className}>
      <select className={cn(fieldClass, "h-40")} {...props}>
        {children}
      </select>
    </FieldLabel>
  );
}
