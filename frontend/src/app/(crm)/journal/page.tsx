import { JournalView } from "@/components/journal/journal-view";
import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("journal");

export default function Page() {
  return (
    <ModulePage module={getModule("journal")}>
      <JournalView />
    </ModulePage>
  );
}
