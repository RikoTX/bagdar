import { AssistantChat } from "@/components/assistant/assistant-chat";
import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("assistant");

export default function Page() {
  return (
    <ModulePage module={getModule("assistant")}>
      <AssistantChat />
    </ModulePage>
  );
}
