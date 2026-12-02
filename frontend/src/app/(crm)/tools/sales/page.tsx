import { ModulePage } from "@/components/module/module-page";
import { SalesUpload } from "@/components/sales/sales-upload";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("tools-sales");

export default function Page() {
  return (
    <ModulePage module={getModule("tools-sales")}>
      <SalesUpload />
    </ModulePage>
  );
}
