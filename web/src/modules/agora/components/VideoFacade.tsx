import { ExternalLink, Play } from "lucide-react";
import { useCallback, useState } from "react";
import type { Video } from "../api/schemas";
import { embedUrl, watchUrl } from "../lib/video";
import {
  listenToPlayer,
  pauseOtherPlayers,
  registerPlayer,
} from "../lib/videoPlayers";
import { formatVideoTime, videoResumeAt } from "../lib/videoPositions";
import { strings } from "../strings";

/**
 * Video con fachada (AG-PIE-01): no se carga nada de YouTube, Vimeo ni TikTok hasta que la persona lo pide. El enlace directo
 * sirve si el navegador bloquea la incrustación. `compact` (tarjetas del flujo) omite el pie. Si la persona ya lo había visto en
 * esta pestaña, retoma desde ese segundo y lo dice en la fachada.
 */
export function VideoFacade({
  video,
  compact = false,
}: {
  video: Video;
  compact?: boolean;
}) {
  // Se fija al pulsar «reproducir»: el marco no se recarga mientras el video avanza.
  const [startAt, setStartAt] = useState<number | null | undefined>(undefined);
  const playing = startAt !== undefined;
  const { provider, videoId } = video;
  // Mientras el reproductor está en pantalla participa de «un solo video a la vez» y anota por dónde va.
  const track = useCallback(
    (frame: HTMLIFrameElement | null) =>
      frame ? registerPlayer(frame, provider, videoId) : undefined,
    [provider, videoId],
  );
  const resumeAt =
    provider === "tikTok" ? null : videoResumeAt(provider, videoId);
  const src = embedUrl(provider, videoId, startAt);
  const link = watchUrl(provider, videoId);
  if (src === null || link === null) return null;
  const name = strings.video.providers[provider];
  // TikTok es vertical: marco angosto y alto, centrado; en el teléfono usa todo el ancho sin pasar del alto de la pantalla.
  const shape =
    provider === "tikTok"
      ? "mx-auto aspect-[9/16] sm:max-w-xs max-sm:max-h-[78dvh]"
      : "aspect-video";

  return (
    // En el teléfono el video anula el margen de la tarjeta (`p-4`) y ocupa todo el ancho.
    <figure className="flex flex-col gap-2 max-sm:-mx-4">
      <div className={`${shape} w-full overflow-hidden bg-black sm:rounded-lg`}>
        {playing ? (
          <iframe
            ref={track}
            src={
              provider === "youTube"
                ? `${src}&origin=${encodeURIComponent(window.location.origin)}`
                : src
            }
            onLoad={(event) => listenToPlayer(event.currentTarget)}
            title={video.title}
            className="size-full"
            allow="autoplay; encrypted-media; picture-in-picture; fullscreen"
            referrerPolicy="strict-origin-when-cross-origin"
            allowFullScreen
          />
        ) : (
          <button
            type="button"
            onClick={() => {
              pauseOtherPlayers();
              setStartAt(resumeAt);
            }}
            aria-label={
              resumeAt === null
                ? strings.video.play(video.title)
                : `${strings.video.play(video.title)}. ${strings.video.resume(formatVideoTime(resumeAt))}`
            }
            className="group flex size-full flex-col items-center justify-center gap-3 p-4 text-center text-white focus-visible:ring-3 focus-visible:ring-accent-strong focus-visible:outline-none focus-visible:ring-inset"
          >
            <span className="inline-flex min-h-11 items-center gap-2 rounded-full bg-white px-5 text-sm font-bold text-black group-hover:bg-white/90">
              <Play aria-hidden="true" size={16} />
              {strings.video.playButton[provider]}
            </span>
            <span className="max-w-md text-sm text-white/85">
              {video.title}
            </span>
            {resumeAt !== null ? (
              <span className="text-xs font-medium text-white/85">
                {strings.video.resume(formatVideoTime(resumeAt))}
              </span>
            ) : null}
          </button>
        )}
      </div>
      {compact ? null : (
        <figcaption className="flex flex-wrap items-center justify-between gap-2 text-sm text-fg-secondary max-sm:px-4">
          <span>{video.note ?? strings.video.privacy(name)}</span>
          <a
            href={link}
            target="_blank"
            rel="noopener noreferrer"
            className="inline-flex items-center gap-1 font-medium text-accent-strong underline underline-offset-4 hover:no-underline"
          >
            {strings.video.openOn(name)}
            <ExternalLink aria-hidden="true" size={14} />
          </a>
        </figcaption>
      )}
    </figure>
  );
}
