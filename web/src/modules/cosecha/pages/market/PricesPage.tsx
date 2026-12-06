import { useState, type FormEvent } from "react";
import {
  Button,
  ConfirmDialog,
  SelectField,
  StateView,
  TextField,
} from "@/core/ui";
import {
  useAddPrice,
  useDeletePrice,
  usePrices,
  type Prices,
} from "../../api/market";
import { DataTable } from "../../components/DataTable";
import { FormAlert } from "../../components/FormAlert";
import { Panel } from "../../components/Panel";
import { QueryState } from "../../components/QueryState";
import { fieldMessage } from "../../errors";
import { formatDate, formatNumber, parseDecimal, todayIso } from "../../format";
import { strings } from "../../strings";
import { ghostButton, td, tdNumber, th, thNumber } from "../../styles";
import { MarketShell, orUndefined, useCanManageMarket } from "./shared";

const t = strings.market.prices;

function AddForm() {
  const add = useAddPrice();
  const empty = {
    observedOn: todayIso(),
    channel: "",
    place: "",
    currency: "CRC",
    price: "",
    source: "",
  };
  const [data, setData] = useState(empty);
  const set =
    (key: keyof typeof empty) => (event: { target: { value: string } }) =>
      setData((current) => ({ ...current, [key]: event.target.value }));
  const error = (field: string) => fieldMessage(add.error, field);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    add.mutate(
      {
        observedOn: data.observedOn || null,
        channel: data.channel,
        place: orUndefined(data.place),
        currency: data.currency,
        pricePerKg: parseDecimal(data.price),
        source: orUndefined(data.source),
      },
      {
        onSuccess: () =>
          setData((current) => ({ ...current, price: "", place: "" })),
      },
    );
  };

  return (
    <Panel title={t.add}>
      <form
        onSubmit={submit}
        noValidate
        className="grid items-end gap-2 sm:grid-cols-3 lg:grid-cols-[repeat(6,minmax(0,1fr))_auto]"
      >
        <TextField
          label={t.observed}
          type="date"
          value={data.observedOn}
          onChange={set("observedOn")}
          error={error("observedOn")}
        />
        <TextField
          label={t.channel}
          placeholder={t.channelHint}
          value={data.channel}
          onChange={set("channel")}
          error={error("channel")}
          maxLength={80}
        />
        <TextField
          label={t.place}
          value={data.place}
          onChange={set("place")}
          maxLength={120}
        />
        <SelectField
          label={t.currency}
          value={data.currency}
          options={[
            { value: "CRC", label: "CRC" },
            { value: "USD", label: "USD" },
          ]}
          onChange={set("currency")}
        />
        <TextField
          label={t.price}
          inputMode="decimal"
          value={data.price}
          onChange={set("price")}
          error={error("pricePerKg")}
        />
        <TextField
          label={t.source}
          value={data.source}
          onChange={set("source")}
          maxLength={120}
        />
        <Button
          type="submit"
          loading={add.isPending}
          loadingLabel={strings.common.saving}
        >
          {strings.common.add}
        </Button>
      </form>
      <FormAlert error={add.error} />
    </Panel>
  );
}

function Content({ data, canManage }: { data: Prices; canManage: boolean }) {
  const remove = useDeletePrice();
  const [removing, setRemoving] = useState<string>();
  const h = t.statHeaders;
  if (data.items.length === 0)
    return <StateView status="empty" title={t.empty} />;
  return (
    <>
      <Panel title={t.stats}>
        <DataTable>
          <thead>
            <tr>
              <th className={th}>{h.channel}</th>
              <th className={thNumber}>{h.count}</th>
              <th className={thNumber}>{h.min}</th>
              <th className={thNumber}>{h.average}</th>
              <th className={thNumber}>{h.max}</th>
              <th className={thNumber}>{h.last}</th>
            </tr>
          </thead>
          <tbody>
            {data.stats.map((row) => (
              <tr key={`${row.channel}-${row.currency}`}>
                <td className={td}>
                  {row.channel} ({row.currency})
                </td>
                <td className={tdNumber}>{row.count}</td>
                <td className={tdNumber}>{formatNumber(row.min)}</td>
                <td className={tdNumber}>{formatNumber(row.average)}</td>
                <td className={tdNumber}>{formatNumber(row.max)}</td>
                <td className={tdNumber}>{formatNumber(row.last)}</td>
              </tr>
            ))}
          </tbody>
        </DataTable>
      </Panel>
      <Panel title={t.history}>
        <DataTable>
          <thead>
            <tr>
              <th className={th}>{t.observed}</th>
              <th className={th}>{t.channel}</th>
              <th className={th}>{t.place}</th>
              <th className={thNumber}>{t.price}</th>
              <th className={th}>{t.source}</th>
              {canManage ? (
                <th className={th}>{strings.market.outreach.actions}</th>
              ) : null}
            </tr>
          </thead>
          <tbody>
            {data.items.map((price) => (
              <tr key={price.id}>
                <td className={td}>{formatDate(price.observedOn)}</td>
                <td className={td}>{price.channel}</td>
                <td className={td}>{price.place ?? strings.common.none}</td>
                <td className={tdNumber}>
                  {price.currency} {formatNumber(price.pricePerKg)}
                </td>
                <td className={td}>{price.source ?? strings.common.none}</td>
                {canManage ? (
                  <td className={td}>
                    <button
                      type="button"
                      onClick={() => setRemoving(price.id)}
                      className={`${ghostButton} px-2!`}
                    >
                      {strings.common.remove}
                    </button>
                  </td>
                ) : null}
              </tr>
            ))}
          </tbody>
        </DataTable>
      </Panel>
      {removing ? (
        <ConfirmDialog
          title={t.removeTitle}
          message={t.removeBody}
          confirmLabel={strings.common.remove}
          cancelLabel={strings.common.cancel}
          pendingLabel={strings.common.saving}
          pending={remove.isPending}
          onConfirm={() =>
            remove.mutate(removing, { onSuccess: () => setRemoving(undefined) })
          }
          onClose={() => setRemoving(undefined)}
        >
          <FormAlert error={remove.error} />
        </ConfirmDialog>
      ) : null}
    </>
  );
}

/** Precios vistos en el mercado, con el rango por canal. */
export function Component() {
  const canManage = useCanManageMarket();
  const prices = usePrices();
  return (
    <MarketShell title={t.title} description={t.hint}>
      {canManage ? <AddForm /> : null}
      <QueryState query={prices}>
        {(data) => <Content data={data} canManage={canManage} />}
      </QueryState>
    </MarketShell>
  );
}
