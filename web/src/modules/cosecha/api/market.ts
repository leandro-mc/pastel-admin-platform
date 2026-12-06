import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { z } from "zod";
import { api } from "@/core/api";
import { API } from "../paths";
import { toQuery } from "./keys";
import { pageSchema } from "./schemas";

/** Esquemas, consultas y escrituras de Mercado (`/api/cosecha/market`). Toda escritura invalida `["cosecha"]`. */
const M = `${API}/market`;
const id = z.string();
const day = z.string();
const nullableText = z.string().nullable();

export const leadTypes = [
  "Fair",
  "Fruteria",
  "Restaurant",
  "Processor",
  "Wholesaler",
  "Supermarket",
  "Importer",
  "ExportPartner",
  "Other",
] as const;
export const leadStages = [
  "New",
  "Researched",
  "Contacted",
  "Replied",
  "Sample",
  "Quoted",
  "Negotiation",
  "Client",
  "Lost",
  "DoNotContact",
] as const;
export const bases = [
  "None",
  "LegitimateInterest",
  "Consent",
  "Requested",
  "Customer",
] as const;
export type LeadType = (typeof leadTypes)[number];
export type LeadStage = (typeof leadStages)[number];
export type Basis = (typeof bases)[number];

const scorePart = z.object({
  code: z.string(),
  weight: z.number(),
  points: z.number(),
  detail: z.string(),
});
const scoreSchema = z.object({
  total: z.number(),
  parts: z.array(scorePart),
  missingRequirements: z.array(z.string()),
});

export const leadItemSchema = z.object({
  id,
  organization: z.string(),
  type: z.string(),
  country: z.string(),
  city: nullableText,
  stage: z.string(),
  score: z.number(),
  nextAction: nullableText,
  nextActionOn: day.nullable(),
  source: nullableText,
  isInbound: z.boolean(),
  estimatedKgPerWeek: z.number().nullable(),
  contactName: nullableText,
  hasEmail: z.boolean(),
  hasPhone: z.boolean(),
  rung: z.number(),
  updatedAt: z.string(),
});
export type LeadItem = z.infer<typeof leadItemSchema>;

export const contactSchema = z.object({
  id,
  name: z.string(),
  roleTitle: nullableText,
  email: nullableText,
  emailIsRole: z.boolean(),
  phone: nullableText,
  phoneDial: nullableText,
  emailBasis: z.string(),
  phoneBasis: z.string(),
  whatsAppBasis: z.string(),
  basisSource: nullableText,
  basisRecordedAt: z.string().nullable(),
  isPrimary: z.boolean(),
  suppressed: z.boolean(),
});
export type LeadContact = z.infer<typeof contactSchema>;

export const leadDetailSchema = z.object({
  id,
  organization: z.string(),
  type: z.string(),
  country: z.string(),
  city: nullableText,
  website: nullableText,
  domain: nullableText,
  language: z.string(),
  source: nullableText,
  estimatedKgPerWeek: z.number().nullable(),
  seasonMonths: z.array(z.number()),
  requirementCodes: z.array(z.string()),
  requirementsNote: nullableText,
  stage: z.string(),
  lostReason: nullableText,
  paymentRisk: nullableText,
  nextAction: nullableText,
  nextActionOn: day.nullable(),
  owner: nullableText,
  notes: nullableText,
  isInbound: z.boolean(),
  buyerId: id.nullable(),
  fairName: nullableText,
  rung: z.number(),
  score: scoreSchema,
  contacts: z.array(contactSchema),
  activities: z.array(
    z.object({
      id,
      kind: z.string(),
      channel: nullableText,
      outcome: nullableText,
      text: nullableText,
      occurredAt: z.string(),
      by: nullableText,
    }),
  ),
  samples: z.array(
    z.object({
      id,
      kg: z.number(),
      status: z.string(),
      requestedOn: day,
      receivedOn: day.nullable(),
      feedback: nullableText,
    }),
  ),
  quotes: z.array(
    z.object({
      id,
      number: z.number(),
      status: z.string(),
      incoterm: z.string(),
      currency: z.string(),
      total: z.number(),
      validUntil: day,
    }),
  ),
  enrollments: z.array(
    z.object({
      id,
      sequenceName: z.string(),
      contactName: z.string(),
      status: z.string(),
      nextStep: z.number(),
      steps: z.number(),
      nextDueOn: day.nullable(),
      stopReason: nullableText,
    }),
  ),
  version: z.number(),
});
export type LeadDetail = z.infer<typeof leadDetailSchema>;

const boardSchema = z.array(
  z.object({
    stage: z.string(),
    count: z.number(),
    leads: z.array(leadItemSchema),
  }),
);

const actionSchema = z.object({
  kind: z.string(),
  title: z.string(),
  detail: nullableText,
  dueOn: day.nullable(),
  leadId: id.nullable(),
  itemId: id.nullable(),
  overdue: z.boolean(),
});
export type MarketAction = z.infer<typeof actionSchema>;
const stageCount = z.object({ stage: z.string(), count: z.number() });
const conversion = z.object({
  key: z.string(),
  leads: z.number(),
  replied: z.number(),
  clients: z.number(),
});
export const dashboardSchema = z.object({
  today: day,
  active: z.number(),
  inbound30: z.number(),
  clients: z.number(),
  replyRate: z.number(),
  samplesOut: z.number(),
  samplesFollowUp: z.number(),
  quotesOpen: z.number(),
  quotesOpenCrc: z.number(),
  outreachDue: z.number(),
  stages: z.array(stageCount),
  funnel: z.array(stageCount),
  bySource: z.array(conversion),
  byType: z.array(conversion),
  actions: z.array(actionSchema),
  targetRung: z.number(),
  roadmapDone: z.number(),
  roadmapTotal: z.number(),
  kitPublished: z.boolean(),
});
export type Dashboard = z.infer<typeof dashboardSchema>;

const importResultSchema = z.object({
  dryRun: z.boolean(),
  created: z.number(),
  contactsAdded: z.number(),
  totals: z.record(z.string(), z.number()),
  rows: z.array(
    z.object({
      row: z.number(),
      organization: z.string(),
      email: nullableText,
      status: z.string(),
      notes: z.array(z.string()),
      leadId: id.nullable(),
    }),
  ),
});
export type ImportResult = z.infer<typeof importResultSchema>;

const stepSchema = z.object({
  day: z.number(),
  channel: z.string(),
  subject: z.string(),
  body: z.string(),
});
export type Step = z.infer<typeof stepSchema>;
const sequenceSchema = z.object({
  id,
  name: z.string(),
  language: z.string(),
  isActive: z.boolean(),
  steps: z.array(stepSchema),
  active: z.number(),
  completed: z.number(),
  stopped: z.number(),
  version: z.number(),
});
export type Sequence = z.infer<typeof sequenceSchema>;
const guardSchema = z.object({
  level: z.string(),
  code: z.string(),
  message: z.string(),
});
export const senderSchema = z.object({
  name: nullableText,
  email: nullableText,
  organization: nullableText,
  physicalAddress: nullableText,
  dkimSelector: nullableText,
  domain: nullableText,
  ownDomain: z.boolean(),
  spf: z.boolean(),
  dkim: z.boolean(),
  dmarc: z.boolean(),
  checkedAt: z.string().nullable(),
  warmupStartedOn: day.nullable(),
  ready: z.boolean(),
  version: z.number(),
});
export type Sender = z.infer<typeof senderSchema>;
const queueItemSchema = z.object({
  enrollmentId: id,
  leadId: id,
  organization: z.string(),
  contactName: z.string(),
  email: nullableText,
  phoneDial: nullableText,
  country: z.string(),
  sequenceName: z.string(),
  language: z.string(),
  channel: z.string(),
  step: z.number(),
  steps: z.number(),
  dueOn: day,
  subject: z.string(),
  body: z.string(),
  footer: z.string(),
  guards: z.array(guardSchema),
  canSend: z.boolean(),
  overCap: z.boolean(),
});
export type QueueItem = z.infer<typeof queueItemSchema>;
const queueSchema = z.object({
  today: day,
  metrics: z.object({
    sentToday: z.number(),
    dailyCap: z.number(),
    sent: z.number(),
    bounced: z.number(),
    complaints: z.number(),
    replies: z.number(),
    bouncePct: z.number(),
    complaintPct: z.number(),
    paused: z.boolean(),
  }),
  sender: senderSchema,
  items: z.array(queueItemSchema),
});
export type Queue = z.infer<typeof queueSchema>;
const suppressionSchema = z.object({
  id,
  value: z.string(),
  reason: z.string(),
  note: nullableText,
  createdAt: z.string(),
});

const sampleSchema = z.object({
  id,
  leadId: id,
  organization: z.string(),
  kg: z.number(),
  courier: nullableText,
  tracking: nullableText,
  costCrc: z.number().nullable(),
  status: z.string(),
  requestedOn: day,
  sentOn: day.nullable(),
  receivedOn: day.nullable(),
  feedbackOn: day.nullable(),
  feedback: nullableText,
  needsFollowUp: z.boolean(),
  version: z.number(),
});
export type Sample = z.infer<typeof sampleSchema>;
const samplesSchema = z.object({
  items: z.array(sampleSchema),
  totalCostCrc: z.number(),
  out: z.number(),
  awaitingFeedback: z.number(),
});

export const quoteSchema = z.object({
  id,
  number: z.number(),
  leadId: id,
  organization: z.string(),
  country: z.string(),
  language: z.string(),
  incoterm: z.string(),
  currency: z.string(),
  exchangeRate: z.number().nullable(),
  logisticsPerKgCrc: z.number(),
  minPricePerKgCrc: z.number().nullable(),
  minPricePerKg: z.number().nullable(),
  validUntil: day,
  paymentTerms: nullableText,
  place: nullableText,
  status: z.string(),
  expired: z.boolean(),
  notes: nullableText,
  orderId: id.nullable(),
  lines: z.array(
    z.object({
      id,
      productId: id.nullable(),
      description: z.string(),
      kg: z.number(),
      pricePerKg: z.number(),
      subtotal: z.number(),
      belowMinimum: z.boolean(),
    }),
  ),
  total: z.number(),
  suggestedTerms: z.string(),
  createdAt: z.string(),
  version: z.number(),
});
export type Quote = z.infer<typeof quoteSchema>;

const checklistItem = z.object({ text: z.string(), done: z.boolean() });
const fairSchema = z.object({
  id,
  name: z.string(),
  city: nullableText,
  country: z.string(),
  startsOn: day,
  endsOn: day,
  url: nullableText,
  notes: nullableText,
  checklist: z.array(checklistItem),
  leadsCaptured: z.number(),
  version: z.number(),
});
export type Fair = z.infer<typeof fairSchema>;

const pricesSchema = z.object({
  items: z.array(
    z.object({
      id,
      observedOn: day,
      channel: z.string(),
      place: nullableText,
      currency: z.string(),
      pricePerKg: z.number(),
      source: nullableText,
      notes: nullableText,
    }),
  ),
  stats: z.array(
    z.object({
      channel: z.string(),
      currency: z.string(),
      count: z.number(),
      min: z.number(),
      max: z.number(),
      average: z.number(),
      last: z.number(),
    }),
  ),
});
export type Prices = z.infer<typeof pricesSchema>;

const local = z
  .object({ es: nullableText.optional(), en: nullableText.optional() })
  .nullable();
export type Local = { es?: string | null; en?: string | null } | null;
export const kitSchema = z.object({
  published: z.boolean(),
  title: local,
  subtitle: local,
  description: local,
  variety: nullableText,
  sizes: local,
  packaging: local,
  minimumOrder: local,
  shelfLife: local,
  coldHandling: local,
  incoterms: z.array(z.string()).nullable(),
  certifications: z
    .array(
      z.object({
        name: z.string(),
        status: z.string(),
        validUntil: day.nullable(),
      }),
    )
    .nullable(),
  faq: z.array(z.object({ question: local, answer: local })).nullable(),
  reliabilityFactor: z.number(),
  weeks: z.number(),
});
export type Kit = z.infer<typeof kitSchema>;
const weekSchema = z.object({ weekStart: day, kg: z.number() });
const kitAdminSchema = z.object({
  kit: kitSchema,
  url: nullableText,
  weeks: z.array(weekSchema),
  qrSvg: nullableText,
  pdfAvailable: z.boolean(),
  organization: nullableText,
  version: z.number(),
});
export type KitAdmin = z.infer<typeof kitAdminSchema>;
export const publicKitSchema = z.object({
  organization: nullableText,
  title: local,
  subtitle: local,
  description: local,
  variety: nullableText,
  sizes: local,
  packaging: local,
  minimumOrder: local,
  shelfLife: local,
  coldHandling: local,
  incoterms: z.array(z.string()),
  certifications: z.array(
    z.object({
      name: z.string(),
      status: z.string(),
      validUntil: day.nullable(),
    }),
  ),
  faq: z.array(z.object({ question: local, answer: local })),
  weeks: z.array(weekSchema),
});
export type PublicKit = z.infer<typeof publicKitSchema>;

const costModelSchema = z.object({
  producerPricePerKg: z.number().nullable(),
  packagingPerKg: z.number().nullable(),
  freightPerKg: z.number().nullable(),
  coldPerKg: z.number().nullable(),
  otherPerKg: z.number().nullable(),
  shrinkPct: z.number().nullable(),
  managementPct: z.number().nullable(),
  claimsFundPct: z.number().nullable(),
  marginPct: z.number().nullable(),
  exchangeRate: z.number().nullable(),
});
export type CostModel = z.infer<typeof costModelSchema>;
const costsSchema = z.object({
  model: costModelSchema,
  result: z
    .object({
      basePerKg: z.number(),
      withShrinkPerKg: z.number(),
      minPricePerKg: z.number(),
    })
    .nullable(),
  version: z.number(),
});
const taskSchema = z.object({
  id: z.string(),
  phase: z.string(),
  title: z.string(),
  why: z.string(),
  how: z.string(),
  gives: nullableText,
  done: z.boolean(),
});
export type RoadmapTask = z.infer<typeof taskSchema>;
const roadmapSchema = z.object({
  tasks: z.array(taskSchema),
  completedPhases: z.number(),
  targetRung: z.number(),
  requirements: z.record(z.string(), z.string()),
  signals: z.array(
    z.object({ taskId: z.string(), text: z.string(), met: z.boolean() }),
  ),
  version: z.number(),
});
export type Roadmap = z.infer<typeof roadmapSchema>;
const sourceSchema = z.object({
  id: z.string(),
  title: z.string(),
  steps: z.string(),
  example: nullableText,
  dataToKeep: z.string(),
  legalBasis: z.string(),
});
export type SourceRecipe = z.infer<typeof sourceSchema>;
const scriptSchema = z.object({
  id: z.string(),
  title: z.string(),
  language: z.string(),
  body: z.string(),
});
export type CallScript = z.infer<typeof scriptSchema>;
const weightsSchema = z.object({
  value: z.object({
    type: z.number(),
    volume: z.number(),
    season: z.number(),
    requirements: z.number(),
    channel: z.number(),
    interest: z.number(),
  }),
  version: z.number(),
});
export type Weights = z.infer<typeof weightsSchema>["value"];

const ok = z.unknown();
const k = (...parts: unknown[]) => ["cosecha", "market", ...parts];

// ------------------------------------------------------------------ lecturas
const useRead = <S extends z.ZodType>(
  key: unknown[],
  path: string,
  schema: S,
  enabled = true,
) =>
  useQuery({
    queryKey: key,
    queryFn: ({ signal }) => api.get(path, schema, { signal }),
    enabled,
  });

export const useDashboard = () =>
  useRead(k("dashboard"), `${M}/dashboard`, dashboardSchema);
export const useLeads = (
  params: Record<string, string | number | boolean | null | undefined>,
) =>
  useRead(
    k("leads", toQuery(params)),
    `${M}/leads${toQuery(params)}`,
    pageSchema(leadItemSchema),
  );
export const useBoard = () =>
  useRead(k("board"), `${M}/leads/board`, boardSchema);
export const useLead = (leadId: string | undefined) =>
  useRead(
    k("lead", leadId),
    `${M}/leads/${leadId}`,
    leadDetailSchema,
    Boolean(leadId),
  );
export const useSequences = () =>
  useRead(k("sequences"), `${M}/outreach/sequences`, z.array(sequenceSchema));
export const useQueue = () =>
  useRead(k("queue"), `${M}/outreach/queue`, queueSchema);
export const useSender = () =>
  useRead(k("sender"), `${M}/outreach/sender`, senderSchema);
export const useSuppressions = (search: string, page: number) =>
  useRead(
    k("suppressions", search, page),
    `${M}/outreach/suppressions${toQuery({ search, page })}`,
    pageSchema(suppressionSchema),
  );
export const useSamples = (status: string) =>
  useRead(
    k("samples", status),
    `${M}/samples${toQuery({ status })}`,
    samplesSchema,
  );
export const useQuotes = (status: string, page: number) =>
  useRead(
    k("quotes", status, page),
    `${M}/quotes${toQuery({ status, page })}`,
    pageSchema(quoteSchema),
  );
export const useQuote = (quoteId: string | undefined) =>
  useRead(
    k("quote", quoteId),
    `${M}/quotes/${quoteId}`,
    quoteSchema,
    Boolean(quoteId),
  );
export const useFairs = () =>
  useRead(k("fairs"), `${M}/fairs`, z.array(fairSchema));
export const usePrices = () =>
  useRead(k("prices"), `${M}/prices`, pricesSchema);
export const useKit = () => useRead(k("kit"), `${M}/kit`, kitAdminSchema);
export const useCosts = () =>
  useRead(k("costs"), `${M}/settings/costs`, costsSchema);
export const useRoadmap = () =>
  useRead(k("roadmap"), `${M}/settings/roadmap`, roadmapSchema);
export const useSources = () =>
  useRead(
    k("sources"),
    `${M}/settings/sources`,
    z.object({ items: z.array(sourceSchema), version: z.number() }),
  );
export const useScripts = () =>
  useRead(
    k("scripts"),
    `${M}/settings/scripts`,
    z.object({ items: z.array(scriptSchema), version: z.number() }),
  );
export const useWeights = () =>
  useRead(k("weights"), `${M}/settings/weights`, weightsSchema);

// ------------------------------------------------------------------ escrituras
function useWrite<TVars, TData>(run: (vars: TVars) => Promise<TData>) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSuccess: () => client.invalidateQueries({ queryKey: ["cosecha"] }),
  });
}

export type ContactBody = {
  name: string;
  roleTitle?: string;
  email?: string;
  phone?: string;
  emailBasis: Basis;
  phoneBasis: Basis;
  whatsAppBasis: Basis;
  basisSource?: string;
  isPrimary: boolean;
};
export type LeadBody = {
  organization: string;
  type: LeadType;
  country: string;
  city?: string;
  website?: string;
  language: string;
  source?: string;
  estimatedKgPerWeek?: number | null;
  seasonMonths: number[];
  requirementCodes: string[];
  requirementsNote?: string;
  paymentRisk?: string | null;
  nextAction?: string;
  nextActionOn?: string | null;
  owner?: string;
  notes?: string;
  contacts?: ContactBody[];
  version: number;
};

export const useSaveLead = () =>
  useWrite(({ leadId, body }: { leadId?: string; body: LeadBody }) =>
    leadId
      ? api.put(`${M}/leads/${leadId}`, leadDetailSchema, body)
      : api.post(`${M}/leads`, leadDetailSchema, body),
  );
export const useLeadStage = () =>
  useWrite(
    ({
      leadId,
      ...body
    }: {
      leadId: string;
      stage: LeadStage;
      lostReason?: string;
      note?: string;
      version: number;
    }) => api.post(`${M}/leads/${leadId}/stage`, leadDetailSchema, body),
  );
export const useLeadActivity = () =>
  useWrite(
    ({
      leadId,
      ...body
    }: {
      leadId: string;
      kind: string;
      channel?: string;
      outcome?: string;
      text?: string;
      nextAction?: string;
      nextActionOn?: string | null;
    }) => api.post(`${M}/leads/${leadId}/activities`, leadDetailSchema, body),
  );
export const useSaveContact = () =>
  useWrite(
    ({
      leadId,
      contactId,
      body,
    }: {
      leadId: string;
      contactId?: string;
      body: ContactBody;
    }) =>
      contactId
        ? api.put(
            `${M}/leads/${leadId}/contacts/${contactId}`,
            leadDetailSchema,
            body,
          )
        : api.post(`${M}/leads/${leadId}/contacts`, leadDetailSchema, body),
  );
export const useForgetContact = () =>
  useWrite(({ leadId, contactId }: { leadId: string; contactId: string }) =>
    api.post(
      `${M}/leads/${leadId}/contacts/${contactId}/forget`,
      leadDetailSchema,
    ),
  );
export const useConvertLead = () =>
  useWrite(({ leadId, version }: { leadId: string; version: number }) =>
    api.post(`${M}/leads/${leadId}/convert`, leadDetailSchema, { version }),
  );
export const useEnroll = () =>
  useWrite(
    ({
      leadId,
      sequenceId,
      contactIds,
    }: {
      leadId: string;
      sequenceId: string;
      contactIds: string[];
    }) =>
      api.post(`${M}/leads/${leadId}/enroll`, leadDetailSchema, {
        sequenceId,
        contactIds,
      }),
  );
export const useImportLeads = () =>
  useWrite((body: Record<string, unknown>) =>
    api.post(`${M}/leads/import`, importResultSchema, body),
  );

export const useSaveSequence = () =>
  useWrite(
    ({
      sequenceId,
      ...body
    }: {
      sequenceId?: string;
      name: string;
      language: string;
      steps: Step[];
      isActive: boolean;
      version: number;
    }) =>
      sequenceId
        ? api.put(`${M}/outreach/sequences/${sequenceId}`, sequenceSchema, body)
        : api.post(`${M}/outreach/sequences`, sequenceSchema, body),
  );
export const useStandardSequence = () =>
  useWrite((language: string) =>
    api.post(
      `${M}/outreach/sequences/standard${toQuery({ language })}`,
      sequenceSchema,
    ),
  );
export const useRecordStep = () =>
  useWrite(
    ({
      enrollmentId,
      step,
      outcome,
    }: {
      enrollmentId: string;
      step: number;
      outcome: string;
    }) =>
      api.post(`${M}/outreach/enrollments/${enrollmentId}/step`, ok, {
        step,
        outcome,
      }),
  );
export const useOutcome = () =>
  useWrite(
    ({
      enrollmentId,
      outcome,
      note,
    }: {
      enrollmentId: string;
      outcome: string;
      note?: string;
    }) =>
      api.post(`${M}/outreach/enrollments/${enrollmentId}/outcome`, ok, {
        outcome,
        note,
      }),
  );
export const useSaveSender = () =>
  useWrite((body: Record<string, unknown>) =>
    api.put(`${M}/outreach/sender`, senderSchema, body),
  );
export const useCheckDomain = () =>
  useWrite(() => api.post(`${M}/outreach/sender/check`, senderSchema));
export const useResumeOutreach = () =>
  useWrite(() => api.post(`${M}/outreach/sender/resume`, senderSchema));
export const useAddSuppression = () =>
  useWrite((body: { value: string; note?: string }) =>
    api.post(`${M}/outreach/suppressions`, suppressionSchema, body),
  );
export const useRemoveSuppression = () =>
  useWrite((suppressionId: string) =>
    api.send("DELETE", `${M}/outreach/suppressions/${suppressionId}`),
  );

export const useCreateSample = () =>
  useWrite((body: Record<string, unknown>) =>
    api.post(`${M}/samples`, sampleSchema, body),
  );
export const useUpdateSample = () =>
  useWrite(
    ({ sampleId, ...body }: { sampleId: string } & Record<string, unknown>) =>
      api.put(`${M}/samples/${sampleId}`, sampleSchema, body),
  );

export const useSaveQuote = () =>
  useWrite(
    ({ quoteId, body }: { quoteId?: string; body: Record<string, unknown> }) =>
      quoteId
        ? api.put(`${M}/quotes/${quoteId}`, quoteSchema, body)
        : api.post(`${M}/quotes`, quoteSchema, body),
  );
export const useQuoteStatus = () =>
  useWrite(
    ({
      quoteId,
      status,
      version,
    }: {
      quoteId: string;
      status: string;
      version: number;
    }) =>
      api.post(`${M}/quotes/${quoteId}/status`, quoteSchema, {
        status,
        version,
      }),
  );

export const useSaveFair = () =>
  useWrite(
    ({ fairId, body }: { fairId?: string; body: Record<string, unknown> }) =>
      fairId
        ? api.put(`${M}/fairs/${fairId}`, fairSchema, body)
        : api.post(`${M}/fairs`, fairSchema, body),
  );
export const useDeleteFair = () =>
  useWrite((fairId: string) => api.send("DELETE", `${M}/fairs/${fairId}`));
export const useCapture = () =>
  useWrite(
    ({ fairId, body }: { fairId: string; body: Record<string, unknown> }) =>
      api.post(`${M}/fairs/${fairId}/capture`, leadDetailSchema, body),
  );

export const useAddPrice = () =>
  useWrite((body: Record<string, unknown>) =>
    api.post(`${M}/prices`, pricesSchema, body),
  );
export const useDeletePrice = () =>
  useWrite((priceId: string) => api.send("DELETE", `${M}/prices/${priceId}`));

export const useSaveKit = () =>
  useWrite((body: { kit: Kit; version: number }) =>
    api.put(`${M}/kit`, kitAdminSchema, body),
  );
export const useRegenerateKit = () =>
  useWrite(() => api.post(`${M}/kit/link`, kitAdminSchema));
export const useSaveCosts = () =>
  useWrite((body: CostModel & { version: number }) =>
    api.put(`${M}/settings/costs`, costsSchema, body),
  );
export const useSaveRoadmap = () =>
  useWrite((body: { items: RoadmapTask[]; version: number }) =>
    api.put(`${M}/settings/roadmap`, roadmapSchema, body),
  );
export const useSaveSources = () =>
  useWrite((body: { items: SourceRecipe[]; version: number }) =>
    api.put(`${M}/settings/sources`, ok, body),
  );
export const useSaveScripts = () =>
  useWrite((body: { items: CallScript[]; version: number }) =>
    api.put(`${M}/settings/scripts`, ok, body),
  );
export const useSaveWeights = () =>
  useWrite((body: Weights & { version: number }) =>
    api.put(`${M}/settings/weights`, ok, body),
  );

/** Descarga un PDF con la sesión vigente y lo entrega al navegador como archivo. */
export async function downloadPdf(path: string, fileName: string) {
  const blob = await api.blob(`${M}${path}`, { retries: 0 });
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = fileName;
  link.click();
  window.setTimeout(() => URL.revokeObjectURL(url), 1000);
}

// ------------------------------------------------------------------ público (sin sesión)
export const KIT_HEADER = "X-Cosecha-Kit";
export const fetchPublicKit = (token: string, signal?: AbortSignal) =>
  api.get(`${API}/public/kit`, publicKitSchema, {
    signal,
    headers: { [KIT_HEADER]: token },
    skipRefresh: true,
  });
export const sendKitRequest = (token: string, body: Record<string, unknown>) =>
  api.send("POST", `${API}/public/kit/requests`, body, {
    headers: { [KIT_HEADER]: token },
    skipRefresh: true,
  });
export const unsubscribe = (token: string) =>
  api.send(
    "POST",
    `${API}/public/unsubscribe`,
    { token },
    { skipRefresh: true },
  );
