import { Bookmark, BookmarkCheck } from "lucide-react";
import { useNotify } from "@/core/notifications";
import { useSetSaved } from "../api/mutations";
import { useSavedSlugs } from "../api/queries";
import { describeError } from "../lib/format";
import { strings } from "../strings";

/** Guarda o quita una pieza desde su tarjeta, sin salir de la pantalla. Solo para quien puede guardar. */
export function SaveButton({
  slug,
  title,
  className,
}: {
  slug: string;
  title: string;
  className: string;
}) {
  const notify = useNotify();
  const savedSlugs = useSavedSlugs();
  const setSaved = useSetSaved();
  const saved = savedSlugs.data?.slugs.includes(slug) ?? false;
  const Icon = saved ? BookmarkCheck : Bookmark;

  return (
    <button
      type="button"
      aria-pressed={saved}
      aria-label={
        saved ? strings.card.unsave(title) : strings.card.saveNamed(title)
      }
      disabled={savedSlugs.isPending || setSaved.isPending}
      onClick={() =>
        setSaved.mutate(
          { slug, saved: !saved },
          { onError: (error) => notify(describeError(error), "error") },
        )
      }
      className={`${className} disabled:opacity-60 aria-pressed:bg-accent-soft aria-pressed:text-accent-strong`}
    >
      <Icon aria-hidden="true" size={17} />
      {saved ? strings.card.saved : strings.card.save}
    </button>
  );
}
