import { Tab, TabList, TabPanel, Tabs } from "@/core/ui";
import { strings } from "../../strings";
import { QueuePanel } from "./outreach/Queue";
import { SenderPanel } from "./outreach/Sender";
import { SequencesPanel } from "./outreach/Sequences";
import { SuppressionsPanel } from "./outreach/Suppressions";
import { MarketShell, useCanManageMarket, useUrlChoice } from "./shared";

const t = strings.market.outreach;
const tabs = ["hoy", "secuencias", "remitente", "supresion"] as const;

/** Contacto: la cola del día, las secuencias, el remitente y la lista de supresión. */
export function Component() {
  const canManage = useCanManageMarket();
  const [tab, setTab] = useUrlChoice("pestana", tabs, "hoy");
  return (
    <MarketShell
      title={strings.market.tabs.outreach}
      description={t.description}
    >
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
        <TabPanel id="hoy">
          <QueuePanel
            canManage={canManage}
            onSetup={() => setTab("remitente")}
          />
        </TabPanel>
        <TabPanel id="secuencias">
          <SequencesPanel canManage={canManage} />
        </TabPanel>
        <TabPanel id="remitente">
          <SenderPanel canManage={canManage} />
        </TabPanel>
        <TabPanel id="supresion">
          <SuppressionsPanel canManage={canManage} />
        </TabPanel>
      </Tabs>
    </MarketShell>
  );
}
