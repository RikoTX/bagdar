import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("settings");

export default function Page() {
  // Только настройки: каналы, инструкции, этап агента, лимиты. Пока не реализованы — честное пустое состояние.
  return <ModulePage module={getModule("settings")} />;
}
