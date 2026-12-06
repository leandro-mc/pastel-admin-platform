import { useMutation, useQuery } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { useLocation } from "react-router";
import { isApiError } from "@/core/api";
import {
  Alert,
  Button,
  CheckboxField,
  SelectField,
  StateView,
  TextField,
} from "@/core/ui";
import {
  fetchPublicKit,
  sendKitRequest,
  type Local,
  type PublicKit,
} from "../../api/market";
import { DataTable } from "../../components/DataTable";
import { FormAlert } from "../../components/FormAlert";
import { Panel } from "../../components/Panel";
import { TextArea } from "../../components/TextArea";
import { fieldMessage } from "../../errors";
import { formatDate, formatKg } from "../../format";
import { strings } from "../../strings";
import { td, tdNumber, th, thNumber } from "../../styles";
import { PublicShell } from "./PublicShell";

type Lang = "es" | "en";
const texts = strings.market.publicKit;
const pick = (value: Local, lang: Lang) =>
  value?.[lang] || value?.es || value?.en || "";

function RequestForm({ token, lang }: { token: string; lang: Lang }) {
  const t = texts[lang];
  const send = useMutation({
    mutationFn: (body: Record<string, unknown>) => sendKitRequest(token, body),
  });
  const [data, setData] = useState({
    name: "",
    organization: "",
    email: "",
    phone: "",
    country: "",
    kind: "sample",
    message: "",
    website: "",
  });
  const [consent, setConsent] = useState(false);
  const set =
    (key: keyof typeof data) => (event: { target: { value: string } }) =>
      setData((current) => ({ ...current, [key]: event.target.value }));
  const error = (field: string) => fieldMessage(send.error, field);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    send.mutate({ ...data, language: lang, consent });
  };

  if (send.isSuccess) return <Alert variant="success" message={t.thanks} />;
  return (
    <Panel title={t.form}>
      <form onSubmit={submit} noValidate className="flex flex-col gap-3">
        <div className="grid gap-3 sm:grid-cols-2">
          <TextField
            label={t.name}
            autoComplete="name"
            value={data.name}
            onChange={set("name")}
            error={error("name")}
            maxLength={120}
            required
          />
          <TextField
            label={t.organization}
            autoComplete="organization"
            value={data.organization}
            onChange={set("organization")}
            error={error("organization")}
            maxLength={150}
            required
          />
          <TextField
            label={t.email}
            type="email"
            autoComplete="email"
            value={data.email}
            onChange={set("email")}
            error={error("email")}
            maxLength={200}
            required
          />
          <TextField
            label={t.phone}
            type="tel"
            autoComplete="tel"
            value={data.phone}
            onChange={set("phone")}
            error={error("phone")}
            maxLength={30}
          />
          <TextField
            label={t.country}
            autoComplete="country-name"
            value={data.country}
            onChange={set("country")}
            maxLength={60}
          />
          <SelectField
            label={t.kind}
            value={data.kind}
            options={[
              { value: "sample", label: t.sample },
              { value: "quote", label: t.quote },
            ]}
            onChange={set("kind")}
          />
        </div>
        <TextArea
          label={t.message}
          value={data.message}
          onChange={set("message")}
          error={error("message")}
          maxLength={1000}
        />
        {/* Trampa para robots: oculta y fuera del orden de tabulación; una persona no la llena. */}
        <input
          type="text"
          name="website"
          value={data.website}
          onChange={set("website")}
          tabIndex={-1}
          autoComplete="off"
          aria-hidden="true"
          className="hidden"
        />
        <CheckboxField
          label={t.consent}
          checked={consent}
          onChange={(event) => setConsent(event.target.checked)}
          error={error("consent")}
        />
        <FormAlert error={send.error} fallback={t.sendError} />
        <Button
          type="submit"
          className="self-end"
          loading={send.isPending}
          loadingLabel={t.sending}
        >
          {t.send}
        </Button>
      </form>
    </Panel>
  );
}

function KitView({ kit, lang }: { kit: PublicKit; lang: Lang }) {
  const t = texts[lang];
  const facts: [string, string][] = [
    [t.variety, kit.variety ?? ""],
    [t.sizes, pick(kit.sizes, lang)],
    [t.packaging, pick(kit.packaging, lang)],
    [t.minimumOrder, pick(kit.minimumOrder, lang)],
    [t.shelfLife, pick(kit.shelfLife, lang)],
    [t.coldHandling, pick(kit.coldHandling, lang)],
    [t.incoterms, kit.incoterms.join(" · ")],
  ];
  const shown = facts.filter(([, value]) => value !== "");
  return (
    <>
      <header className="flex flex-col gap-1">
        {kit.organization ? (
          <p className="text-sm font-semibold text-muted">{kit.organization}</p>
        ) : null}
        <h1 className="text-2xl font-bold tracking-tight">
          {pick(kit.title, lang) || strings.name}
        </h1>
        {pick(kit.subtitle, lang) ? (
          <p className="text-base text-fg-secondary">
            {pick(kit.subtitle, lang)}
          </p>
        ) : null}
        {pick(kit.description, lang) ? (
          <p className="text-sm whitespace-pre-line text-fg-secondary">
            {pick(kit.description, lang)}
          </p>
        ) : null}
      </header>
      {shown.length > 0 ? (
        <Panel title={t.product}>
          <dl className="grid gap-x-4 gap-y-2 sm:grid-cols-2">
            {shown.map(([label, value]) => (
              <div key={label}>
                <dt className="text-xs font-semibold text-muted uppercase">
                  {label}
                </dt>
                <dd className="text-sm whitespace-pre-line">{value}</dd>
              </div>
            ))}
          </dl>
        </Panel>
      ) : null}
      {kit.weeks.length > 0 ? (
        <Panel title={t.availability} description={t.availabilityNote}>
          <DataTable className="md:min-w-0!">
            <thead>
              <tr>
                <th className={th}>{t.weekColumn}</th>
                <th className={thNumber}>{t.kilos}</th>
              </tr>
            </thead>
            <tbody>
              {kit.weeks.map((week) => (
                <tr key={week.weekStart}>
                  <td className={td}>{t.week(formatDate(week.weekStart))}</td>
                  <td className={tdNumber}>{formatKg(week.kg)}</td>
                </tr>
              ))}
            </tbody>
          </DataTable>
        </Panel>
      ) : null}
      {kit.certifications.length > 0 ? (
        <Panel title={t.documents}>
          <ul className="flex flex-col gap-1 text-sm">
            {kit.certifications.map((item) => (
              <li key={item.name}>
                <span className="font-medium">{item.name}</span> ·{" "}
                {t.states[item.status] ?? item.status}
                {item.validUntil ? ` · ${formatDate(item.validUntil)}` : ""}
              </li>
            ))}
          </ul>
        </Panel>
      ) : null}
      {kit.faq.length > 0 ? (
        <Panel title={t.faq}>
          {kit.faq.map((item, index) => (
            <details key={index} className="border-b border-line pb-1">
              <summary className="cursor-pointer py-1 text-sm font-medium">
                {pick(item.question, lang)}
              </summary>
              <p className="text-sm whitespace-pre-line text-fg-secondary">
                {pick(item.answer, lang)}
              </p>
            </details>
          ))}
        </Panel>
      ) : null}
    </>
  );
}

/** Kit comercial público (`/cosecha/oferta#token`): sin sesión, en español o inglés, con formulario de solicitud. */
export function Component() {
  const token = useLocation().hash.slice(1);
  const [lang, setLang] = useState<Lang>(() =>
    navigator.language.toLowerCase().startsWith("es") ? "es" : "en",
  );
  const kit = useQuery({
    queryKey: ["cosecha", "public-kit", token],
    queryFn: ({ signal }) => fetchPublicKit(token, signal),
    retry: false,
  });
  const t = texts[lang];
  const title = kit.data
    ? pick(kit.data.title, lang) || strings.name
    : strings.name;

  return (
    <PublicShell title={title} lang={lang}>
      <div role="group" aria-label={t.language} className="flex gap-1 self-end">
        {(["es", "en"] as const).map((option) => (
          <Button
            key={option}
            variant={lang === option ? "primary" : "secondary"}
            aria-pressed={lang === option}
            onClick={() => setLang(option)}
          >
            {option.toUpperCase()}
          </Button>
        ))}
      </div>
      {kit.isPending ? (
        <StateView status="loading" title={t.loading} />
      ) : kit.isError ? (
        // Ausente, sin publicar o con el enlace cambiado: el servidor responde igual y aquí también se ve igual.
        <StateView
          status={
            isApiError(kit.error) && kit.error.isNotFound ? "empty" : "error"
          }
          title={
            isApiError(kit.error) && kit.error.isNotFound
              ? t.notFound
              : t.loadFailed
          }
        />
      ) : (
        <>
          <KitView kit={kit.data} lang={lang} />
          <RequestForm token={token} lang={lang} />
        </>
      )}
    </PublicShell>
  );
}
