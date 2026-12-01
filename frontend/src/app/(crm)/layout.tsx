import { CrmShell } from "@/components/shell/crm-shell";

export default function CrmLayout({ children }: LayoutProps<"/">) {
  return <CrmShell>{children}</CrmShell>;
}
