import { Suspense } from "react";
import { ModulePage } from "@/components/module/module-page";
import { ReviewQueue } from "@/components/review/review-queue";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("review");

export default function Page() {
  return (
    <ModulePage module={getModule("review")}>
      {/* useSearchParams: открыть анализ из очереди по ссылке ?analysis=… */}
      <Suspense>
        <ReviewQueue />
      </Suspense>
    </ModulePage>
  );
}
