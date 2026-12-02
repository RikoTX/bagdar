import { ProfileSection } from "@/components/business/profile-section";
import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("business");

export default function Page() {
  return (
    <ModulePage module={getModule("business")}>
      <ProfileSection />
    </ModulePage>
  );
}
