import { TeamSection } from "@/components/members/team-section";
import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("team");

export default function Page() {
  return (
    <ModulePage module={getModule("team")}>
      <TeamSection />
    </ModulePage>
  );
}
