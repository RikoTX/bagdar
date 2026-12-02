import { ModuleNotConnected, ModulePage } from "@/components/module/module-page";
import { HomeSales } from "@/components/sales/home-sales";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("home");

export default function Page() {
  const home = getModule("home");
  return (
    <ModulePage module={home}>
      <div className="flex flex-col gap-32">
        <HomeSales />
        <ModuleNotConnected module={home} />
      </div>
    </ModulePage>
  );
}
