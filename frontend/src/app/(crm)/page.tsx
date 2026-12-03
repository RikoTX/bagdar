import { HomeAttention } from "@/components/home/home-attention";
import { ModulePage } from "@/components/module/module-page";
import { HomeSales } from "@/components/sales/home-sales";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("home");

export default function Page() {
  return (
    <ModulePage module={getModule("home")}>
      <div className="flex flex-col gap-48">
        <HomeAttention />
        <HomeSales />
      </div>
    </ModulePage>
  );
}
