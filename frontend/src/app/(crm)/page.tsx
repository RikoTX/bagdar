import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("home");

export default function Page() {
  return <ModulePage module={getModule("home")} />;
}
