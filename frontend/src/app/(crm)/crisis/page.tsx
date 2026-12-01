import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("crisis");

export default function Page() {
  return <ModulePage module={getModule("crisis")} />;
}
