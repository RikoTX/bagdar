import { AgentSection } from "@/components/inbox/agent-section";
import { ChannelsSection } from "@/components/inbox/channels-section";
import { ModulePage } from "@/components/module/module-page";
import { LimitsSection } from "@/components/settings/limits-section";
import { PlaybooksSection } from "@/components/settings/playbooks-section";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("settings");

export default function Page() {
  const settings = getModule("settings");
  // Только настройки: каналы, агент, инструкции с версиями, лимиты и параметры правил
  return (
    <ModulePage module={settings}>
      <div className="flex flex-col gap-48">
        <ChannelsSection />
        <AgentSection />
        <PlaybooksSection />
        <LimitsSection />
      </div>
    </ModulePage>
  );
}
