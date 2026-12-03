import { MarketPage } from "@/components/market-size/market-page";
import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("tools-market");

export default function Page() {
  return (
    <ModulePage module={getModule("tools-market")}>
      <MarketPage />
    </ModulePage>
  );
}
