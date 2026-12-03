import { ContentPlan } from "@/components/content/content-plan";
import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("content");

export default function Page() {
  return (
    <ModulePage module={getModule("content")}>
      <ContentPlan />
    </ModulePage>
  );
}
