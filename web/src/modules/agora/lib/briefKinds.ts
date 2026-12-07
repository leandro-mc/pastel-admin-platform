import type { BriefKind } from "../api/schemas";
import { strings } from "../strings";
import { DEFAULT_NEWS_PER_SESSION, MAX_NEWS_PER_SESSION } from "./newsPrompt";
import { DEFAULT_PIECES_PER_SESSION } from "./researchPrompt";

export type BriefPickerTexts = {
  title: string;
  description: string;
  searchLabel: string;
  searchPlaceholder: string;
  empty: string;
  noMatches: string;
  use: string;
  inUse: string;
  edit: string;
  copy: string;
  delete: string;
  deleteTitle: string;
  deleteMessage: (name: string) => string;
  deleted: string;
  meta: (count: number, updated: string) => string;
};

export type BriefFormTexts = {
  createTitle: string;
  editTitle: string;
  copyTitle: string;
  description: string;
  name: string;
  nameHint: string;
  topics: string;
  topicsHint: string;
  count: string;
  countHint: string;
  dateRange: string;
  dateRangeHint: string;
  /** Solo las instrucciones de investigación llevan titulares ya entregados. */
  delivered?: string;
  deliveredHint?: string;
  copyName: (name: string) => string;
  saved: string;
};

export type BriefTexts = {
  choose: string;
  create: string;
  activeLabel: string;
  noneActive: string;
  clear: string;
  edit: string;
  catalogLoading: string;
  catalogError: string;
  picker: BriefPickerTexts;
  form: BriefFormTexts;
};

/** Los textos de una sección de prompt (investigaciones o noticias). */
export type PromptTexts = {
  promptTitle: string;
  promptDescription: string;
  copy: string;
  copied: string;
  copyFailed: string;
  downloadMd: string;
  downloadTxt: string;
  showPrompt: string;
  promptLabel: string;
  briefs: BriefTexts;
};

export type BriefKindConfig = {
  /** Lo más que se puede pedir por sesión (el servidor lo vuelve a comprobar). */
  maxCount: number;
  defaultCount: number;
  /** ¿Lleva «Titulares ya entregados»? Las noticias no: el servidor ya conoce los registrados. */
  hasDelivered: boolean;
  texts: BriefTexts;
};

/** Lo que distingue a las instrucciones guardadas de investigaciones de las de noticias. */
export const briefKinds: Record<BriefKind, BriefKindConfig> = {
  research: {
    maxCount: 10,
    defaultCount: DEFAULT_PIECES_PER_SESSION,
    hasDelivered: true,
    texts: strings.editorial.import.briefs,
  },
  news: {
    maxCount: MAX_NEWS_PER_SESSION,
    defaultCount: DEFAULT_NEWS_PER_SESSION,
    hasDelivered: false,
    texts: strings.editorial.importNews.briefs,
  },
};
