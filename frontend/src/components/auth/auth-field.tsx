import type { ComponentProps } from "react";
import { Text } from "@/components/ui";

const fieldClass =
  "h-40 rounded-xl border border-steel bg-paper px-12 text-body text-ink placeholder:text-slate disabled:bg-cloud";

type AuthFieldProps = ComponentProps<"input"> & { label: string };

/** Поле формы входа и регистрации: подпись и ввод */
export function AuthField({ label, ...props }: AuthFieldProps) {
  return (
    <label className="flex flex-col gap-8">
      <Text as="span" variant="small" tone="slate">
        {label}
      </Text>
      <input className={fieldClass} {...props} />
    </label>
  );
}
