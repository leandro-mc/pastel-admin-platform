import { Tab, TabList, TabPanel, Tabs } from "@/core/ui";
import { strings } from "../../strings";
import { ScriptsPanel, SourcesPanel } from "./route/Knowledge";
import { CostsPanel, WeightsPanel } from "./route/Numbers";
import { RoadmapPanel } from "./route/Roadmap";
import { MarketShell, useCanManageMarket, useUrlChoice } from "./shared";

const t = strings.market.route;
const tabs = ["ruta", "fuentes", "guiones", "costos", "encaje"] as const;

/** Ruta de arranque: tareas por fase, dónde buscar, guiones de llamada, costos y pesos del encaje. */
export function Component() {
  const canManage = useCanManageMarket();
  const [tab, setTab] = useUrlChoice("pestana", tabs, "ruta");
  return (
    <MarketShell title={t.title} description={t.hint}>
      <Tabs
        selectedKey={tab}
        onSelectionChange={(key) => setTab(key as (typeof tabs)[number])}
      >
        <TabList aria-label={t.tabsLabel}>
          {tabs.map((id) => (
            <Tab key={id} id={id}>
              {t.tabs[id]}
            </Tab>
          ))}
        </TabList>
        <TabPanel id="ruta">
          <RoadmapPanel canManage={canManage} />
        </TabPanel>
        <TabPanel id="fuentes">
          <SourcesPanel canManage={canManage} />
        </TabPanel>
        <TabPanel id="guiones">
          <ScriptsPanel canManage={canManage} />
        </TabPanel>
        <TabPanel id="costos">
          <CostsPanel />
        </TabPanel>
        <TabPanel id="encaje">
          <WeightsPanel canManage={canManage} />
        </TabPanel>
      </Tabs>
    </MarketShell>
  );
}
