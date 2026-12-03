import { ModulePage } from "@/components/module/module-page";
import { SegmentsPage } from "@/components/segments/segments-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("tools-segments");

export default function Page() {
  return (
    <ModulePage module={getModule("tools-segments")}>
      <SegmentsPage />
    </ModulePage>
  );
}
