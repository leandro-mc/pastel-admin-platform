import {
  ArrowRight,
  CircleAlert,
  CircleCheck,
  Plus,
  Wallet,
} from "lucide-react";
import { Link } from "react-router";
import { useAuth } from "@/core/auth";
import { StateView } from "@/core/ui";
import { useBalances, useToday } from "../api/queries";
import type { Today } from "../api/schemas";
import { DataTable } from "../components/DataTable";
import { PageHeader } from "../components/PageHeader";
import { Panel } from "../components/Panel";
import { QueryState } from "../components/QueryState";
import { Stat } from "../components/Stat";
import { StatusBadge } from "../components/StatusBadge";
import { formatCrc, formatDate, formatKg } from "../format";
import { cosechaPaths, cosechaPermissions } from "../paths";
import { strings } from "../strings";
import {
  pageClass,
  primaryButton,
  secondaryButton,
  td,
  tdNumber,
  th,
  thNumber,
} from "../styles";
import { nextAction, type NextAction } from "./today/nextAction";

const t = strings.today;
const link =
  "font-medium text-accent-strong underline-offset-2 hover:underline";
const tabLink = (id: string, tab: string) =>
  `${cosechaPaths.shipment(id)}?pestana=${tab}`;

/** «Hoy»: las cifras del momento, lo siguiente que conviene hacer, lo que pide atención y los envíos abiertos. */
export function TodayPage() {
  const { hasPermission } = useAuth();
  const canPlan = hasPermission(cosechaPermissions.shipmentsManage);
  const canOrder = hasPermission(cosechaPermissions.ordersManage);
  const data = useToday();

  return (
    <section data-module="cosecha" className={pageClass}>
      <PageHeader
        title={t.title}
        description={
          data.data ? t.description(formatDate(data.data.today)) : undefined
        }
        actions={
          <>
            {canPlan ? (
              <Link to={cosechaPaths.newShipment} className={primaryButton}>
                <Plus aria-hidden="true" className="size-4" />
                {t.planShipment}
              </Link>
            ) : null}
            {canOrder ? (
              <Link to={cosechaPaths.newOrder} className={secondaryButton}>
                {t.newOrder}
              </Link>
            ) : null}
          </>
        }
      />
      <QueryState query={data}>
        {(today) => <Dashboard today={today} canPlan={canPlan} />}
      </QueryState>
    </section>
  );
}

function Dashboard({ today, canPlan }: { today: Today; canPlan: boolean }) {
  const { hasPermission } = useAuth();
  const shipments = [...today.shipments].sort((a, b) =>
    a.shipmentDate.localeCompare(b.shipmentDate),
  );
  const upcoming = shipments.find(
    (shipment) => shipment.shipmentDate >= today.today,
  );
  const sum = (pick: (shipment: (typeof shipments)[number]) => number) =>
    shipments.reduce((total, s) => total + pick(s), 0);
  const unconfirmed = sum((s) => s.unconfirmedProducers);
  const due = shipments.filter(
    (shipment) => shipment.shipmentDate <= today.today,
  );
  const receptions = due.reduce((total, s) => total + s.pendingReceptions, 0);
  const deliveries = due.reduce((total, s) => total + s.pendingDeliveries, 0);

  return (
    <>
      <div className="grid grid-cols-2 gap-2 lg:grid-cols-4">
        <Stat
          label={t.kpis.next}
          value={upcoming ? formatKg(upcoming.targetKg) : strings.common.none}
          hint={upcoming ? formatDate(upcoming.shipmentDate) : t.kpis.none}
        />
        <Stat
          label={t.kpis.unconfirmed}
          value={unconfirmed}
          hint={t.kpis.unconfirmedHint(unconfirmed)}
        />
        <Stat
          label={t.kpis.pending}
          value={receptions + deliveries}
          hint={t.kpis.pendingHint(receptions, deliveries)}
          tone={receptions + deliveries > 0 ? "danger" : "default"}
        />
        {hasPermission(cosechaPermissions.settlementsRead) ? (
          <OwedStat />
        ) : null}
      </div>

      <div className="grid items-start gap-3 lg:grid-cols-[minmax(0,1.7fr)_minmax(0,1fr)]">
        <div className="flex min-w-0 flex-col gap-3">
          <NextStep
            action={nextAction(shipments, today.today)}
            canPlan={canPlan}
          />
          <Panel title={t.shipmentsTitle}>
            {shipments.length === 0 ? (
              <StateView status="empty" title={t.shipmentsEmpty} />
            ) : (
              <DataTable className="md:min-w-[34rem]">
                <thead>
                  <tr>
                    <th className={th}>{t.columns.date}</th>
                    <th className={th}>{t.columns.status}</th>
                    <th className={thNumber}>{t.columns.target}</th>
                    <th className={thNumber}>{t.columns.difference}</th>
                    <th className={th}>{t.columns.pending}</th>
                  </tr>
                </thead>
                <tbody>
                  {shipments.map((shipment) => (
                    <tr key={shipment.id}>
                      <td className={td}>
                        <Link
                          to={cosechaPaths.shipment(shipment.id)}
                          className={link}
                        >
                          {formatDate(shipment.shipmentDate)}
                        </Link>
                      </td>
                      <td className={td}>
                        <StatusBadge kind="shipment" value={shipment.status} />
                      </td>
                      <td className={tdNumber}>
                        {formatKg(shipment.targetKg)}
                      </td>
                      <td
                        className={`${tdNumber} ${shipment.differenceKg < 0 ? "text-danger!" : ""}`}
                      >
                        {formatKg(shipment.differenceKg)}
                      </td>
                      <td className={td}>
                        {t.pendingSummary(
                          shipment.unconfirmedProducers,
                          shipment.pendingReceptions,
                          shipment.pendingDeliveries,
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </DataTable>
            )}
          </Panel>
        </div>
        <Attention today={today} />
      </div>
    </>
  );
}

function OwedStat() {
  const balances = useBalances("");
  const owing = (balances.data ?? []).filter((row) => row.balanceCrc > 0);
  return (
    <Stat
      label={t.kpis.owed}
      value={
        balances.data
          ? formatCrc(owing.reduce((total, row) => total + row.balanceCrc, 0))
          : strings.common.none
      }
      hint={balances.data ? t.kpis.owedHint(owing.length) : undefined}
    />
  );
}

function stepText(action: NextAction) {
  const { shipment } = action;
  const date = formatDate(shipment.shipmentDate);
  if (action.step === "receive")
    return t.next.receive(date, shipment.pendingReceptions);
  if (action.step === "deliver")
    return t.next.deliver(date, shipment.pendingDeliveries);
  if (action.step === "close") return t.next.close(date);
  if (action.step === "allocate")
    return t.next.allocate(date, formatKg(shipment.targetKg));
  if (action.step === "complete")
    return t.next.complete(date, formatKg(-shipment.differenceKg));
  return t.next.call(date, shipment.unconfirmedProducers);
}

function NextStep({
  action,
  canPlan,
}: {
  action: NextAction | null;
  canPlan: boolean;
}) {
  const text = action ? stepText(action) : null;
  return (
    <section
      aria-label={t.next.title}
      className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-l-4 border-line border-l-accent-strong bg-surface px-4 py-3"
    >
      <div className="min-w-0">
        <p className="text-[0.68rem] font-bold tracking-widest text-accent-strong uppercase">
          {t.next.title}
        </p>
        <h2 className="text-base font-bold text-fg">
          {text?.title ?? t.next.idle}
        </h2>
        <p className="text-xs text-muted">{text?.why ?? t.next.idleHint}</p>
      </div>
      {action && text ? (
        <Link
          to={tabLink(action.shipment.id, action.tab)}
          className={primaryButton}
        >
          {text.button}
          <ArrowRight aria-hidden="true" className="size-4" />
        </Link>
      ) : canPlan ? (
        <Link to={cosechaPaths.newShipment} className={primaryButton}>
          {t.planShipment}
        </Link>
      ) : (
        <CircleCheck aria-hidden="true" className="size-6 text-success" />
      )}
    </section>
  );
}

/** Lo que no puede esperar: envíos atrasados, kilos sin pedir y pagos de los próximos siete días. */
function Attention({ today }: { today: Today }) {
  const items = [
    ...today.shipments
      .filter((s) => s.shipmentDate < today.today)
      .map((s) => ({
        key: `late-${s.id}`,
        to: cosechaPaths.shipment(s.id),
        text: t.attention.overdue(formatDate(s.shipmentDate)),
        money: false,
      })),
    ...today.shipments
      .filter(
        (s) =>
          s.shipmentDate >= today.today &&
          s.differenceKg < 0 &&
          s.requestedKg > 0,
      )
      .map((s) => ({
        key: `short-${s.id}`,
        to: tabLink(s.id, "producers"),
        text: t.attention.shortfall(
          formatDate(s.shipmentDate),
          formatKg(-s.differenceKg),
        ),
        money: false,
      })),
    ...today.paymentsDueSoon.map((p) => ({
      key: `pay-${p.producerId}`,
      to: cosechaPaths.settlement(p.producerId),
      text: t.attention.payment(
        p.producerName,
        formatCrc(p.outstandingCrc),
        p.dueOn ? formatDate(p.dueOn) : "",
      ),
      money: true,
    })),
  ];
  return (
    <Panel title={t.attention.title}>
      {items.length === 0 ? (
        <p className="text-muted">{t.attention.none}</p>
      ) : (
        <ul className="flex flex-col gap-1.5">
          {items.map((item) => {
            const Icon = item.money ? Wallet : CircleAlert;
            return (
              <li key={item.key}>
                <Link
                  to={item.to}
                  className="flex items-start gap-2 border border-line bg-warning-soft/60 px-3 py-2 text-fg hover:border-accent"
                >
                  <Icon
                    aria-hidden="true"
                    className="mt-0.5 size-4 shrink-0 text-warning"
                  />
                  <span>{item.text}</span>
                </Link>
              </li>
            );
          })}
        </ul>
      )}
    </Panel>
  );
}
