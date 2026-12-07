import {
  Bookmark,
  Check,
  Flag,
  ListChecks,
  MessageCircle,
  Share2,
  ThumbsUp,
} from "lucide-react";
import { useEffect, useRef, useState, type ReactNode } from "react";
import { useNavigate, useSearchParams } from "react-router";
import { useAuth } from "@/core/auth";
import { useNotify } from "@/core/notifications";
import { loginPath } from "@/core/routes";
import { useSetReaction, useSetSaved } from "../api/mutations";
import { useViewer } from "../api/queries";
import type { ArticleDetail, ReactionKind } from "../api/schemas";
import { describeError } from "../lib/format";
import { useCopyLink } from "../lib/useCopyLink";
import { useFollowing } from "../lib/useFollowing";
import { agoraPaths, shareUrl } from "../paths";
import { agoraPermissions } from "../permissions";
import { strings } from "../strings";
import { Note } from "./Note";
import { ReportErrorDialog } from "./ReportErrorDialog";
import { sealLabel } from "./SealBadge";
import { subtleAction } from "./styles";

type PendingAction = "guardar" | "ayudo" | "fuentes";

const pressable = `${subtleAction} aria-pressed:bg-accent-soft aria-pressed:text-accent-strong`;

/**
 * Acciones sobre una pieza, discretas y en una sola fila. Compartir (copiar el enlace) es para todas las personas; guardar,
 * reaccionar y señalar un error piden sesión (sin sesión, se lleva a iniciar sesión y la acción se retoma al volver) y el
 * permiso del servidor.
 */
export function ArticleActions({ article }: { article: ArticleDetail }) {
  const { card } = article;
  const auth = useAuth();
  const navigate = useNavigate();
  const notify = useNotify();
  const [params, setParams] = useSearchParams();
  const [reporting, setReporting] = useState(false);
  const following = useFollowing();

  const signedIn = auth.status === "authenticated";
  const canInteract = signedIn && auth.hasPermission(agoraPermissions.saved);
  const viewer = useViewer(card.slug, { enabled: canInteract });
  const setSaved = useSetSaved();
  const setReaction = useSetReaction();

  const saved = viewer.data?.saved ?? false;
  const reactions = viewer.data?.reactions ?? [];
  const followsTopic = following.slugs.includes(card.categorySlug);

  const requireSession = (action: string): boolean => {
    if (auth.status === "loading") return false;
    if (signedIn) return true;
    void navigate(
      loginPath(`${agoraPaths.article(card.slug)}?accion=${action}`),
    );
    return false;
  };

  const onFail = (error: unknown) => notify(describeError(error), "error");

  const toggleSaved = () => {
    if (!requireSession("guardar") || !canInteract) return;
    setSaved.mutate({ slug: card.slug, saved: !saved }, { onError: onFail });
  };

  const toggleReaction = (kind: ReactionKind, action: string) => {
    if (!requireSession(action) || !canInteract) return;
    const on = !reactions.includes(kind);
    setReaction.mutate(
      { slug: card.slug, kind, on },
      {
        onSuccess: () => {
          if (on) notify(strings.article.reactionThanks, "success");
        },
        onError: onFail,
      },
    );
  };

  // Retoma la acción que la persona pidió antes de iniciar sesión (una sola vez) y limpia la dirección.
  const applied = useRef(false);
  const pending = params.get("accion") as PendingAction | null;
  useEffect(() => {
    if (!pending || applied.current || !canInteract || !viewer.data) return;
    applied.current = true;
    if (pending === "guardar" && !viewer.data.saved)
      setSaved.mutate({ slug: card.slug, saved: true });
    if (pending === "ayudo" && !viewer.data.reactions.includes("helped"))
      setReaction.mutate({ slug: card.slug, kind: "helped", on: true });
    if (pending === "fuentes" && !viewer.data.reactions.includes("moreSources"))
      setReaction.mutate({ slug: card.slug, kind: "moreSources", on: true });
    const next = new URLSearchParams(params);
    next.delete("accion");
    setParams(next, { replace: true });
  }, [
    pending,
    canInteract,
    viewer.data,
    card.slug,
    params,
    setParams,
    setSaved,
    setReaction,
  ]);

  const url = shareUrl(card.slug, window.location.origin);
  const whatsapp = `https://wa.me/?text=${encodeURIComponent(
    `${card.title}\n${sealLabel(card.seal)}\n${url}`,
  )}`;
  const copyLink = useCopyLink(card.slug);

  const toggle = (
    pressed: boolean,
    onClick: () => void,
    icon: ReactNode,
    label: string,
    busy = false,
  ) => (
    // Lo marcado se distingue por relleno, peso y un icono de verificación (nunca solo por color).
    <button
      type="button"
      aria-pressed={pressed}
      onClick={onClick}
      disabled={busy}
      className={`${pressable} aria-pressed:font-bold`}
    >
      {pressed ? <Check aria-hidden="true" size={17} /> : icon}
      {label}
    </button>
  );

  return (
    <section
      aria-label={strings.article.actions}
      className="flex flex-col gap-1.5 border-t border-line pt-1.5"
    >
      <div className="flex flex-wrap items-center gap-0.5">
        {signedIn && !canInteract ? null : (
          <>
            {toggle(
              saved,
              toggleSaved,
              <Bookmark aria-hidden="true" size={17} />,
              saved ? strings.article.saved : strings.article.save,
              setSaved.isPending,
            )}
          </>
        )}
        <button
          type="button"
          onClick={() => void copyLink()}
          className={subtleAction}
        >
          <Share2 aria-hidden="true" size={17} />
          {strings.card.share}
        </button>
        <a
          href={whatsapp}
          target="_blank"
          rel="noopener noreferrer"
          aria-label={strings.article.share}
          className={subtleAction}
        >
          <MessageCircle aria-hidden="true" size={17} />
          {strings.article.whatsapp}
        </a>
        {signedIn && !canInteract ? null : (
          <>
            {toggle(
              reactions.includes("helped"),
              () => toggleReaction("helped", "ayudo"),
              <ThumbsUp aria-hidden="true" size={17} />,
              reactions.includes("helped")
                ? strings.article.helpedOn
                : strings.article.helped,
              setReaction.isPending,
            )}
            {toggle(
              reactions.includes("moreSources"),
              () => toggleReaction("moreSources", "fuentes"),
              <ListChecks aria-hidden="true" size={17} />,
              reactions.includes("moreSources")
                ? strings.article.moreSourcesOn
                : strings.article.moreSources,
              setReaction.isPending,
            )}
          </>
        )}
        {toggle(
          followsTopic,
          () => following.toggle(card.categorySlug),
          null,
          followsTopic
            ? strings.article.following(card.categoryName)
            : strings.article.follow(card.categoryName),
          following.pending,
        )}
        {signedIn && !canInteract ? null : (
          <button
            type="button"
            onClick={() => {
              if (requireSession("error") && canInteract) setReporting(true);
            }}
            className={`${subtleAction} sm:ml-auto`}
          >
            <Flag aria-hidden="true" size={17} />
            {strings.article.reportError}
          </button>
        )}
      </div>

      {auth.status === "anonymous" ? (
        <p className="px-2.5 text-xs text-muted">
          {strings.article.loginToAct}
        </p>
      ) : null}
      {signedIn && !canInteract ? (
        <Note>{strings.common.noPermission}</Note>
      ) : null}
      {reporting ? (
        <ReportErrorDialog
          slug={card.slug}
          onClose={() => setReporting(false)}
        />
      ) : null}
    </section>
  );
}
