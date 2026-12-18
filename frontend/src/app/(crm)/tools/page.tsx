import { ModulePage } from "@/components/module/module-page";
import { ToolList } from "@/components/module/tool-list";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("tools");

export default function Page() {
  return (
    <ModulePage module={getModule("tools")}>
      <ToolList />
    </ModulePage>
  );
}
