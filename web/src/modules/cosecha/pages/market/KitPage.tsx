import { Copy, Download, ExternalLink, Plus } from "lucide-react";
import { useState, type FormEvent } from "react";
import { useNotify } from "@/core/notifications";
import {
  Alert,
  Button,
  CheckboxField,
  ConfirmDialog,
  SelectField,
  TextField,
} from "@/core/ui";
import {
  downloadPdf,
  useKit,
  useRegenerateKit,
  useSaveKit,
  type Kit,
  type KitAdmin,
  type Local,
} from "../../api/market";
import { DataTable } from "../../components/DataTable";
import { FormAlert } from "../../components/FormAlert";
import { Panel } from "../../components/Panel";
import { QueryState } from "../../components/QueryState";
import { TextArea } from "../../components/TextArea";
import { fieldMessage } from "../../errors";
import { formatDate, formatKg, parseDecimal, toFieldText } from "../../format";
import { strings } from "../../strings";
import {
  ghostButton,
  secondaryButton,
  td,
  tdNumber,
  th,
  thNumber,
} from "../../styles";
import { MarketShell, toOptions, useCanManageMarket } from "./shared";

const t = strings.market.kit;
const localized = [
  "title",
  "subtitle",
  "description",
  "sizes",
  "packaging",
  "minimumOrder",
  "shelfLife",
  "coldHandling",
] as const;
const languages = ["es", "en"] as const;

function Share({ admin, canManage }: { admin: KitAdmin; canManage: boolean }) {
  const notify = useNotify();
  const regenerate = useRegenerateKit();
  const [confirming, setConfirming] = useState(false);
  const [pdfError, setPdfError] = useState<unknown>();
  const url = admin.url;

  const pdf = (lang: "es" | "en") => {
    setPdfError(undefined);
    downloadPdf(`/kit/pdf?lang=${lang}`, `kit-comercial-${lang}.pdf`).catch(
      setPdfError,
    );
  };

  return (
    <Panel title={t.link}>
      {url ? (
        <div className="flex flex-wrap items-start gap-4">
          <div className="flex min-w-0 flex-1 flex-col gap-2">
            <p className="rounded-lg bg-accent-soft px-3 py-2 text-sm break-all text-fg">
              {url}
            </p>
            <div className="flex flex-wrap gap-2">
              <button
                type="button"
                className={secondaryButton}
                onClick={() =>
                  void navigator.clipboard.writeText(url).then(
                    () => notify(strings.market.outreach.copied),
                    () => notify(strings.market.outreach.copyFailed),
                  )
                }
              >
                <Copy aria-hidden="true" className="size-4" />
                {t.copyLink}
              </button>
              <a
                href={url}
                target="_blank"
                rel="noopener noreferrer"
                className={secondaryButton}
              >
                <ExternalLink aria-hidden="true" className="size-4" />
                {t.open}
              </a>
              {admin.pdfAvailable
                ? languages.map((lang) => (
                    <button
                      key={lang}
                      type="button"
                      className={secondaryButton}
                      onClick={() => pdf(lang)}
                    >
                      <Download aria-hidden="true" className="size-4" />
                      {t.pdf(lang.toUpperCase())}
                    </button>
                  ))
                : null}
              {canManage ? (
                <button
                  type="button"
                  className={ghostButton}
                  onClick={() => setConfirming(true)}
                >
                  {t.regenerate}
                </button>
              ) : null}
            </div>
            {admin.pdfAvailable ? null : (
              <p className="text-xs text-muted">
                {strings.market.quotes.pdfUnavailable}
              </p>
            )}
            <FormAlert error={pdfError} />
          </div>
          {admin.qrSvg ? (
            <figure className="flex flex-col items-center gap-1">
              <img
                src={`data:image/svg+xml;charset=utf-8,${encodeURIComponent(admin.qrSvg)}`}
                alt={t.qr}
                className="size-36 rounded-lg border border-line"
              />
              <figcaption className="text-xs text-muted">{t.qr}</figcaption>
            </figure>
          ) : null}
        </div>
      ) : (
        <Alert variant="info" message={t.notPublished} />
      )}
      {confirming ? (
        <ConfirmDialog
          title={t.regenerate}
          message={t.regenerateHint}
          confirmLabel={t.regenerate}
          cancelLabel={strings.common.cancel}
          pendingLabel={strings.common.saving}
          pending={regenerate.isPending}
          onConfirm={() =>
            regenerate.mutate(undefined, {
              onSuccess: () => setConfirming(false),
            })
          }
          onClose={() => setConfirming(false)}
        >
          <FormAlert error={regenerate.error} />
        </ConfirmDialog>
      ) : null}
    </Panel>
  );
}

function Editor({ admin, canManage }: { admin: KitAdmin; canManage: boolean }) {
  const notify = useNotify();
  const save = useSaveKit();
  const [kit, setKit] = useState<Kit>(admin.kit);
  const [reliability, setReliability] = useState(
    toFieldText(Math.round(admin.kit.reliabilityFactor * 100)),
  );
  const certifications = kit.certifications ?? [];
  const faq = kit.faq ?? [];
  const set = (patch: Partial<Kit>) =>
    setKit((current) => ({ ...current, ...patch }));
  const setLocal = (value: Local, lang: "es" | "en", text: string): Local => ({
    ...(value ?? {}),
    [lang]: text,
  });

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const percent = parseDecimal(reliability);
    save.mutate(
      {
        kit: {
          ...kit,
          reliabilityFactor:
            percent === null ? kit.reliabilityFactor : percent / 100,
          certifications: certifications.filter(
            (item) => item.name.trim() !== "",
          ),
          faq: faq.filter(
            (item) =>
              (item.question?.es ?? item.question?.en ?? "").trim() !== "",
          ),
        },
        version: admin.version,
      },
      { onSuccess: () => notify(strings.market.lead.saved) },
    );
  };

  return (
    <form onSubmit={submit} noValidate>
      <fieldset disabled={!canManage} className="flex flex-col gap-3">
        <Panel title={t.content}>
          <CheckboxField
            label={t.publish}
            description={t.publishHint}
            checked={kit.published}
            onChange={(event) => set({ published: event.target.checked })}
          />
          {localized.map((field) => (
            <div key={field} className="grid gap-2 sm:grid-cols-2">
              {languages.map((lang) => {
                const label = `${t.fields[field]} · ${t[lang]}`;
                const value = kit[field]?.[lang] ?? "";
                const change = (event: { target: { value: string } }) =>
                  set({
                    [field]: setLocal(kit[field], lang, event.target.value),
                  });
                return field === "description" ? (
                  <TextArea
                    key={lang}
                    label={label}
                    value={value}
                    onChange={change}
                    maxLength={1500}
                    lang={lang}
                  />
                ) : (
                  <TextField
                    key={lang}
                    label={label}
                    value={value}
                    onChange={change}
                    maxLength={300}
                    lang={lang}
                  />
                );
              })}
            </div>
          ))}
          <TextField
            label={t.fields.variety}
            value={kit.variety ?? ""}
            onChange={(event) => set({ variety: event.target.value })}
            maxLength={150}
          />
          <fieldset className="flex flex-wrap gap-x-4">
            <legend className="text-sm font-medium text-fg">
              {t.incoterms}
            </legend>
            {Object.keys(strings.market.quotes.incoterms).map((code) => (
              <CheckboxField
                key={code}
                label={code}
                checked={(kit.incoterms ?? []).includes(code)}
                onChange={(event) =>
                  set({
                    incoterms: event.target.checked
                      ? [...(kit.incoterms ?? []), code]
                      : (kit.incoterms ?? []).filter((item) => item !== code),
                  })
                }
              />
            ))}
          </fieldset>
        </Panel>
        <Panel title={t.certifications}>
          {certifications.map((item, index) => {
            const patch = (next: Partial<(typeof certifications)[number]>) =>
              set({
                certifications: certifications.map((other, i) =>
                  i === index ? { ...other, ...next } : other,
                ),
              });
            return (
              <div
                key={index}
                className="grid items-end gap-2 sm:grid-cols-[minmax(0,2fr)_minmax(0,1fr)_minmax(0,1fr)_auto]"
              >
                <TextField
                  label={t.certName}
                  value={item.name}
                  onChange={(event) => patch({ name: event.target.value })}
                  maxLength={120}
                />
                <SelectField
                  label={t.certStatus}
                  value={item.status}
                  options={toOptions(t.certStates)}
                  onChange={(event) => patch({ status: event.target.value })}
                />
                <TextField
                  label={t.certUntil}
                  type="date"
                  value={item.validUntil ?? ""}
                  onChange={(event) =>
                    patch({ validUntil: event.target.value || null })
                  }
                />
                <button
                  type="button"
                  className={`${ghostButton} px-2!`}
                  onClick={() =>
                    set({
                      certifications: certifications.filter(
                        (_, i) => i !== index,
                      ),
                    })
                  }
                >
                  {strings.common.remove}
                </button>
              </div>
            );
          })}
          <button
            type="button"
            className={`${secondaryButton} self-start`}
            onClick={() =>
              set({
                certifications: [
                  ...certifications,
                  { name: "", status: "ToVerify", validUntil: null },
                ],
              })
            }
          >
            <Plus aria-hidden="true" className="size-4" />
            {t.addCert}
          </button>
        </Panel>
        <Panel title={t.faq}>
          {faq.map((item, index) => {
            const patch = (next: Partial<(typeof faq)[number]>) =>
              set({
                faq: faq.map((other, i) =>
                  i === index ? { ...other, ...next } : other,
                ),
              });
            return (
              <div
                key={index}
                className="flex flex-col gap-2 border-b border-line pb-2"
              >
                <div className="grid gap-2 sm:grid-cols-2">
                  {languages.map((lang) => (
                    <div key={lang} className="flex flex-col gap-2">
                      <TextField
                        label={`${t.question} · ${t[lang]}`}
                        value={item.question?.[lang] ?? ""}
                        onChange={(event) =>
                          patch({
                            question: setLocal(
                              item.question,
                              lang,
                              event.target.value,
                            ),
                          })
                        }
                        maxLength={200}
                        lang={lang}
                      />
                      <TextArea
                        label={`${t.answer} · ${t[lang]}`}
                        value={item.answer?.[lang] ?? ""}
                        onChange={(event) =>
                          patch({
                            answer: setLocal(
                              item.answer,
                              lang,
                              event.target.value,
                            ),
                          })
                        }
                        maxLength={800}
                        rows={2}
                        lang={lang}
                      />
                    </div>
                  ))}
                </div>
                <button
                  type="button"
                  className={`${ghostButton} self-end px-2!`}
                  onClick={() =>
                    set({ faq: faq.filter((_, i) => i !== index) })
                  }
                >
                  {strings.common.remove}
                </button>
              </div>
            );
          })}
          <button
            type="button"
            className={`${secondaryButton} self-start`}
            onClick={() => set({ faq: [...faq, { question: {}, answer: {} }] })}
          >
            <Plus aria-hidden="true" className="size-4" />
            {t.addFaq}
          </button>
        </Panel>
        <Panel title={t.availability} description={t.availabilityHint}>
          <div className="grid gap-2 sm:grid-cols-2">
            <TextField
              label={t.reliability}
              inputMode="numeric"
              value={reliability}
              onChange={(event) => setReliability(event.target.value)}
              error={fieldMessage(save.error, "reliabilityFactor")}
            />
            <TextField
              label={t.weeks}
              type="number"
              min={4}
              max={16}
              value={kit.weeks}
              onChange={(event) => set({ weeks: Number(event.target.value) })}
              error={fieldMessage(save.error, "weeks")}
            />
          </div>
          <DataTable className="md:min-w-0!">
            <thead>
              <tr>
                <th className={th}>{t.week}</th>
                <th className={thNumber}>{t.kilos}</th>
              </tr>
            </thead>
            <tbody>
              {admin.weeks.map((week) => (
                <tr key={week.weekStart}>
                  <td className={td}>{formatDate(week.weekStart)}</td>
                  <td className={tdNumber}>{formatKg(week.kg)}</td>
                </tr>
              ))}
            </tbody>
          </DataTable>
        </Panel>
        <FormAlert error={save.error} />
        {canManage ? (
          <Button
            type="submit"
            className="self-end"
            loading={save.isPending}
            loadingLabel={strings.common.saving}
          >
            {strings.common.save}
          </Button>
        ) : null}
      </fieldset>
    </form>
  );
}

/** Kit comercial: enlace, QR, PDF y el contenido público en español e inglés. */
export function Component() {
  const canManage = useCanManageMarket();
  const kit = useKit();
  return (
    <MarketShell title={t.title} description={t.hint}>
      <QueryState query={kit}>
        {(admin) => (
          <>
            <Share admin={admin} canManage={canManage} />
            <Editor key={admin.version} admin={admin} canManage={canManage} />
          </>
        )}
      </QueryState>
    </MarketShell>
  );
}
