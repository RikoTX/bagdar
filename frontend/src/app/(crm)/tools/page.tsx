import Link from "next/link";
import { ArrowRight } from "lucide-react";
import { ModulePage } from "@/components/module/module-page";
import { Text } from "@/components/ui";
import { getModule, moduleMetadata, toolSlugs } from "@/config/modules";

export const metadata = moduleMetadata("tools");

export default function Page() {
  return (
    <ModulePage module={getModule("tools")}>
      <ul className="grid gap-16 sm:grid-cols-2 xl:grid-cols-3">
        {toolSlugs.map((slug) => {
          const tool = getModule(slug);
          const Icon = tool.icon;
          return (
            <li key={tool.slug}>
              <Link
                href={tool.href}
                className="group flex h-full flex-col gap-16 rounded-2xl border border-steel bg-paper p-16 shadow-card-white transition-colors duration-150 ease-standard hover:bg-cloud"
              >
                <span className="flex size-32 items-center justify-center rounded-lg bg-graphite text-paper">
                  <Icon size={16} strokeWidth={1.5} aria-hidden />
                </span>
                <span className="flex flex-col gap-4">
                  <Text as="span" variant="body-large">
                    {tool.title}
                  </Text>
                  <Text as="span" tone="slate">
                    {tool.description}
                  </Text>
                </span>
                <span className="mt-auto flex items-center gap-8 text-button-label text-ink">
                  Открыть
                  <ArrowRight size={16} strokeWidth={1.5} aria-hidden />
                </span>
              </Link>
            </li>
          );
        })}
      </ul>
    </ModulePage>
  );
}
