import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("crm");

export default function Page() {
  return <ModulePage module={getModule("crm")} />;
}
