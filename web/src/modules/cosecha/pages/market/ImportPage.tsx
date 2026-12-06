import { useState } from "react";
import { Link } from "react-router";
import {
  Alert,
  Button,
  CheckboxField,
  SelectField,
  TextField,
  type BadgeVariant,
} from "@/core/ui";
import {
  bases,
  useImportLeads,
  type Basis,
  type ImportResult,
} from "../../api/market";
import { DataTable } from "../../components/DataTable";
import { FormAlert } from "../../components/FormAlert";
import { Panel } from "../../components/Panel";
import { TextArea } from "../../components/TextArea";
import { fieldMessage } from "../../errors";
import { cosechaPaths } from "../../paths";
import { strings } from "../../strings";
import { td, tdNumber, th, thNumber } from "../../styles";
import {
  guessColumns,
  importFields,
  parseSheet,
  toImportRows,
  type ImportField,
} from "./csv";
import { link, orUndefined, RecordShell, Tag, toOptions } from "./shared";

const t = strings.market.import;
const statusVariants: Record<string, BadgeVariant> = {
  new: "success",
  merged: "info",
  addContact: "info",
  duplicate: "neutral",
  invalid: "danger",
  suppressed: "warning",
};

function Review({ result }: { result: ImportResult }) {
  return (
    <>
      <p className="flex flex-wrap gap-2">
        {Object.entries(result.totals).map(([status, count]) => (
          <Tag key={status} variant={statusVariants[status] ?? "neutral"}>
            {t.statuses[status] ?? status}: {count}
          </Tag>
        ))}
      </p>
      <DataTable>
        <thead>
          <tr>
            <th className={thNumber}>{t.row}</th>
            <th className={th}>{t.fields.organization}</th>
            <th className={th}>{t.fields.email}</th>
            <th className={th}>{t.result}</th>
            <th className={th}>{t.notes}</th>
          </tr>
        </thead>
        <tbody>
          {result.rows.map((row) => (
            <tr key={row.row}>
              <td className={tdNumber}>{row.row}</td>
              <td className={td}>{row.organization || strings.common.none}</td>
              <td className={`${td} break-all`}>
                {row.email ?? strings.common.none}
              </td>
              <td className={td}>
                <Tag variant={statusVariants[row.status] ?? "neutral"}>
                  {t.statuses[row.status] ?? row.status}
                </Tag>
              </td>
              <td className={`${td} text-xs`}>{row.notes.join(" ")}</td>
            </tr>
          ))}
        </tbody>
      </DataTable>
    </>
  );
}

/** Importar una lista: pegar o subir, asignar columnas, revisar sin guardar y confirmar. */
export function Component() {
  const run = useImportLeads();
  const [text, setText] = useState("");
  const [manual, setManual] = useState<Partial<Record<ImportField, number>>>(
    {},
  );
  const [source, setSource] = useState("");
  const [basis, setBasis] = useState<Basis>("LegitimateInterest");
  const [country, setCountry] = useState("CR");
  const [checkMx, setCheckMx] = useState(true);
  const [fileError, setFileError] = useState(false);

  const sheet = parseSheet(text);
  const columns = { ...guessColumns(sheet.headers), ...manual };
  const result = run.data;

  const reset = (next: string) => {
    setText(next);
    setManual({});
    run.reset();
  };
  const send = (dryRun: boolean) =>
    run.mutate({
      rows: toImportRows(sheet, columns),
      source: orUndefined(source),
      basis,
      defaultCountry: country,
      language: "es",
      checkMx,
      dryRun,
    });

  return (
    <RecordShell title={t.title} description={t.description}>
      <Panel>
        <label className="flex flex-col gap-1 text-sm font-medium text-fg">
          {t.file}
          <input
            type="file"
            accept=".csv,.tsv,.txt,text/csv,text/plain"
            className="text-sm font-normal"
            onChange={(event) => {
              const file = event.target.files?.[0];
              if (!file) return;
              setFileError(file.size > 1_000_000);
              if (file.size <= 1_000_000) void file.text().then(reset);
            }}
          />
        </label>
        {fileError ? <Alert variant="error" message={t.fileTooBig} /> : null}
        <TextArea
          label={t.paste}
          value={text}
          onChange={(event) => reset(event.target.value)}
          rows={6}
          error={fieldMessage(run.error, "rows")}
          spellCheck={false}
        />
        {text.trim() !== "" && sheet.rows.length === 0 ? (
          <Alert variant="warning" message={t.noRows} />
        ) : null}
      </Panel>
      {sheet.rows.length > 0 ? (
        <Panel
          title={t.columns}
          description={`${t.columnHint} ${t.rows(sheet.rows.length)}.`}
        >
          <div className="grid gap-2 sm:grid-cols-3 lg:grid-cols-5">
            {importFields.map((field) => (
              <SelectField
                key={field}
                label={t.fields[field]}
                value={String(columns[field])}
                options={[
                  { value: "-1", label: t.ignore },
                  ...sheet.headers.map((header, index) => ({
                    value: String(index),
                    label: header || `#${index + 1}`,
                  })),
                ]}
                onChange={(event) => {
                  setManual((current) => ({
                    ...current,
                    [field]: Number(event.target.value),
                  }));
                  run.reset();
                }}
              />
            ))}
          </div>
          <div className="grid items-start gap-2 border-t border-line pt-3 sm:grid-cols-3">
            <TextField
              label={t.source}
              value={source}
              onChange={(event) => setSource(event.target.value)}
              maxLength={100}
            />
            <SelectField
              label={t.basis}
              value={basis}
              options={toOptions(
                Object.fromEntries(
                  bases.map((value) => [
                    value,
                    strings.market.bases[value] ?? value,
                  ]),
                ),
              )}
              onChange={(event) => setBasis(event.target.value as Basis)}
            />
            <TextField
              label={t.defaultCountry}
              value={country}
              maxLength={2}
              onChange={(event) => setCountry(event.target.value.toUpperCase())}
              error={fieldMessage(run.error, "defaultCountry")}
            />
          </div>
          <p className="text-xs text-muted">{strings.market.basisHelp}</p>
          <CheckboxField
            label={t.checkMx}
            description={t.checkMxHint}
            checked={checkMx}
            onChange={(event) => setCheckMx(event.target.checked)}
          />
          <FormAlert error={run.error} />
          <Button
            variant="secondary"
            className="self-end"
            loading={run.isPending}
            loadingLabel={strings.common.loading}
            onClick={() => send(true)}
          >
            {t.review}
          </Button>
        </Panel>
      ) : null}
      {result ? (
        <Panel title={result.dryRun ? t.preview : t.finished}>
          {result.dryRun ? null : (
            <>
              <Alert
                variant="success"
                message={t.done(result.created, result.contactsAdded)}
              />
              <Link
                to={`${cosechaPaths.leads}?orden=recent`}
                className={`${link} self-start`}
              >
                {t.openLeads}
              </Link>
            </>
          )}
          <Review result={result} />
          {result.dryRun &&
          result.rows.some((row) =>
            ["new", "merged", "addContact"].includes(row.status),
          ) ? (
            <Button
              className="self-end"
              loading={run.isPending}
              loadingLabel={strings.common.saving}
              onClick={() => send(false)}
            >
              {t.confirm(
                result.rows.filter((row) =>
                  ["new", "merged", "addContact"].includes(row.status),
                ).length,
              )}
            </Button>
          ) : null}
        </Panel>
      ) : null}
    </RecordShell>
  );
}
