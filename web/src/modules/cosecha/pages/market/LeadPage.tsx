import { useState } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router";
import { useAuth } from "@/core/auth";
import { useNotify } from "@/core/notifications";
import {
  Alert,
  Button,
  ConfirmDialog,
  Tab,
  TabList,
  TabPanel,
  Tabs,
} from "@/core/ui";
import { useConvertLead, useLead, type LeadDetail } from "../../api/market";
import { FormAlert } from "../../components/FormAlert";
import { Panel } from "../../components/Panel";
import { QueryState } from "../../components/QueryState";
import { formatDate, todayIso } from "../../format";
import { cosechaPaths, cosechaPermissions } from "../../paths";
import { strings } from "../../strings";
import { ContactsPanel } from "./lead/Contacts";
import { FollowUp } from "./lead/FollowUp";
import { LeadForm } from "./lead/LeadForm";
import { SalesPanel, SequencePanel, StagePanel } from "./lead/SidePanels";
import { RecordShell, StageBadge, useCanManageMarket } from "./shared";

const t = strings.market;
const f = t.lead;

function LeadView({ lead }: { lead: LeadDetail }) {
  const canManage = useCanManageMarket();
  const { hasPermission } = useAuth();
  const notify = useNotify();
  const convert = useConvertLead();
  const [converting, setConverting] = useState(false);
  const [params, setParams] = useSearchParams();
  const tab = params.get("pestana") === "datos" ? "datos" : "seguimiento";
  const canConvert =
    canManage &&
    hasPermission(cosechaPermissions.buyersManage) &&
    !lead.buyerId &&
    lead.stage !== "DoNotContact";
  const overdue = lead.nextActionOn !== null && lead.nextActionOn < todayIso();

  return (
    <RecordShell
      title={lead.organization}
      description={
        <span className="inline-flex flex-wrap items-center gap-2">
          <StageBadge stage={lead.stage} />
          <span>
            {[
              t.types[lead.type] ?? lead.type,
              lead.city,
              lead.country,
              t.rungs[lead.rung],
            ]
              .filter(Boolean)
              .join(" · ")}
          </span>
          {lead.fairName ? <span>{f.fair(lead.fairName)}</span> : null}
        </span>
      }
      actions={
        canConvert ? (
          <Button variant="secondary" onClick={() => setConverting(true)}>
            {f.convert}
          </Button>
        ) : undefined
      }
    >
      {lead.lostReason ? (
        <Alert
          variant="warning"
          message={`${f.lostReason}: ${lead.lostReason}`}
        />
      ) : null}
      {lead.nextAction || lead.nextActionOn ? (
        <Alert
          variant={overdue ? "warning" : "info"}
          message={`${f.nextAction}: ${lead.nextAction ?? strings.common.none}${lead.nextActionOn ? ` · ${formatDate(lead.nextActionOn)}` : ""}`}
        />
      ) : null}
      <Tabs
        selectedKey={tab}
        onSelectionChange={(key) =>
          setParams(key === "datos" ? { pestana: "datos" } : {}, {
            replace: true,
          })
        }
      >
        <TabList aria-label={f.tabsLabel}>
          <Tab id="seguimiento">{f.tabs.follow}</Tab>
          <Tab id="datos">{f.tabs.data}</Tab>
        </TabList>
        <TabPanel id="seguimiento">
          <div className="grid items-start gap-3 lg:grid-cols-[minmax(0,1.5fr)_minmax(0,1fr)]">
            <div className="flex min-w-0 flex-col gap-3">
              <ContactsPanel lead={lead} canManage={canManage} />
              <FollowUp key={lead.version} lead={lead} canManage={canManage} />
            </div>
            <div className="flex min-w-0 flex-col gap-3">
              <StagePanel
                key={lead.version}
                lead={lead}
                canManage={canManage}
              />
              <SalesPanel lead={lead} canManage={canManage} />
              <SequencePanel
                key={`${lead.contacts.length}`}
                lead={lead}
                canManage={canManage}
              />
            </div>
          </div>
        </TabPanel>
        <TabPanel id="datos">
          <Panel>
            <LeadForm
              key={lead.version}
              lead={lead}
              canManage={canManage}
              onSaved={() => notify(f.saved)}
            />
          </Panel>
        </TabPanel>
      </Tabs>
      {converting ? (
        <ConfirmDialog
          title={f.convert}
          message={f.convertBody}
          confirmLabel={f.convert}
          cancelLabel={strings.common.cancel}
          pendingLabel={strings.common.saving}
          pending={convert.isPending}
          onConfirm={() =>
            convert.mutate(
              { leadId: lead.id, version: lead.version },
              { onSuccess: () => setConverting(false) },
            )
          }
          onClose={() => setConverting(false)}
        >
          <FormAlert error={convert.error} />
        </ConfirmDialog>
      ) : null}
    </RecordShell>
  );
}

function NewLead() {
  const canManage = useCanManageMarket();
  const navigate = useNavigate();
  const notify = useNotify();
  return (
    <RecordShell title={t.leads.new}>
      <Panel>
        <LeadForm
          canManage={canManage}
          onSaved={(lead) => {
            notify(f.saved);
            void navigate(cosechaPaths.lead(lead.id));
          }}
        />
      </Panel>
    </RecordShell>
  );
}

/** Alta (`/mercado/prospectos/nuevo`) y ficha (`/mercado/prospectos/:id`) de un prospecto. */
export function Component() {
  const { id } = useParams();
  const lead = useLead(id);
  if (!id) return <NewLead />;
  return (
    <QueryState query={lead}>
      {(data) => <LeadView key={data.id} lead={data} />}
    </QueryState>
  );
}
