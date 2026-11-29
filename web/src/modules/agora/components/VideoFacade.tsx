import { ExternalLink, Play } from "lucide-react";
import { useCallback, useState } from "react";
import type { Video } from "../api/schemas";
import { embedUrl, watchUrl } from "../lib/video";
import { listenToPlayer, pauseOtherPlayers, registerPlayer } from "../lib/videoPlayers";
import { strings } from "../strings";

/**
 * Video de YouTube con fachada (AG-PIE-01): no se carga nada de YouTube hasta que la persona lo pide. El enlace directo
 * sirve si el navegador bloquea la incrustación. `compact` (tarjetas del flujo) omite el pie.
 */
export function VideoFacade({ video, compact = false }: { video: Video; compact?: boolean }) {
  const [playing, setPlaying] = useState(false);
  // Mientras el reproductor está en pantalla participa de «un solo video a la vez».
  const track = useCallback((frame: HTMLIFrameElement | null) => (frame ? registerPlayer(frame) : undefined), []);
  const src = embedUrl(video.youTubeId);
  const link = watchUrl(video.youTubeId);
  if (src === null || link === null) return null;

  return (
    <figure className="flex flex-col gap-2">
      <div className="aspect-video w-full overflow-hidden rounded-lg bg-black">
        {playing ? (
          <iframe
            ref={track}
            src={`${src}&origin=${encodeURIComponent(window.location.origin)}`}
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
              setPlaying(true);
            }}
            aria-label={strings.video.play(video.title)}
            className="group flex size-full flex-col items-center justify-center gap-3 p-4 text-center text-white focus-visible:ring-3 focus-visible:ring-accent-strong focus-visible:outline-none focus-visible:ring-inset"
          >
            <span className="inline-flex min-h-11 items-center gap-2 rounded-full bg-white px-5 text-sm font-bold text-black group-hover:bg-white/90">
              <Play aria-hidden="true" size={16} />
              {strings.video.playButton}
            </span>
            <span className="max-w-md text-sm text-white/85">{video.title}</span>
          </button>
        )}
      </div>
      {compact ? null : (
        <figcaption className="flex flex-wrap items-center justify-between gap-2 text-sm text-fg-secondary">
          <span>{video.note ?? strings.video.privacy}</span>
          <a
            href={link}
            target="_blank"
            rel="noopener noreferrer"
            className="inline-flex items-center gap-1 font-medium text-accent-strong underline underline-offset-4 hover:no-underline"
          >
            {strings.video.openOnYouTube}
            <ExternalLink aria-hidden="true" size={14} />
          </a>
        </figcaption>
      )}
    </figure>
  );
}
