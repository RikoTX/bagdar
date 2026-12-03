import { AnalysisPanel } from "@/components/analysis/analysis-panel";
import { ButtonLink, Heading, Text } from "@/components/ui";

/**
 * Рентабельность по товарам (FR-1001): прибыль с продажи, маржа и предельный CPA считает код по ценам и прямым
 * затратам каталога. Любая цифра открывает формулу. Изменение цены или затрат делает подтверждение неактуальным
 */
export function UnitEconomicsPage() {
  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Рентабельность по товарам
        </Heading>
        <Text tone="slate">
          Прибыль с продажи, маржа и предельный CPA — сколько можно потратить на привлечение одной продажи и не уйти в минус. Считает
          код по ценам и прямым затратам из каталога. Скачать можно после проверки специалистом
        </Text>
        <div>
          <ButtonLink variant="graphite" href="/catalog">
            Цены и затраты в каталоге
          </ButtonLink>
        </div>
      </div>

      <AnalysisPanel
        tool="unitEconomics"
        runLabel="Посчитать"
        showTables
        emptyHint="Расчёта ещё нет. Проверьте, что у товаров в каталоге указаны цена и прямые затраты, и нажмите «Посчитать»"
      />
    </section>
  );
}
