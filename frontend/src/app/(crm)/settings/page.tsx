import { AgentSection } from "@/components/inbox/agent-section";
import { ChannelsSection } from "@/components/inbox/channels-section";
import { ModuleNotConnected, ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("settings");

export default function Page() {
  const settings = getModule("settings");
  // Только настройки: каналы, агент, инструкции, лимиты. Готовы каналы и этап агента, остальное — честное пустое состояние.
  return (
    <ModulePage module={settings}>
      <div className="flex flex-col gap-48">
        <ChannelsSection />
        <AgentSection />
        <ModuleNotConnected module={settings} />
      </div>
    </ModulePage>
  );
}
