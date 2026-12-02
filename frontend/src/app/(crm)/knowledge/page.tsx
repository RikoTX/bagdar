import { FaqSection } from "@/components/business/faq-section";
import { PromotionsSection } from "@/components/business/promotions-section";
import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("knowledge");

export default function Page() {
  return (
    <ModulePage module={getModule("knowledge")}>
      <div className="flex flex-col gap-48">
        <FaqSection />
        <PromotionsSection />
      </div>
    </ModulePage>
  );
}
