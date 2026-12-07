import type { VideoProvider } from "../api/schemas";

/*
 * Direcciones de video por proveedor. Solo se arman con un identificador válido sobre un origen fijo (los mismos de
 * `frame-src` en nginx), nunca con una URL recibida.
 */
const patterns: Record<VideoProvider, RegExp> = {
  youTube: /^[A-Za-z0-9_-]{11}$/,
  vimeo: /^\d{5,12}$/,
  tikTok: /^\d{15,21}$/,
};

export function isValidVideoId(
  provider: VideoProvider,
  videoId: string,
): boolean {
  return patterns[provider].test(videoId);
}

/**
 * Dirección del reproductor incrustado, en el modo más discreto que ofrece cada proveedor. `startAt` (segundos enteros) retoma
 * donde quedó; TikTok no lo admite.
 */
export function embedUrl(
  provider: VideoProvider,
  videoId: string,
  startAt?: number | null,
): string | null {
  if (!isValidVideoId(provider, videoId)) return null;
  const start =
    startAt && Number.isFinite(startAt) && startAt > 0
      ? Math.floor(startAt)
      : 0;
  switch (provider) {
    case "youTube":
      return `https://www.youtube-nocookie.com/embed/${videoId}?autoplay=1&rel=0&enablejsapi=1${start ? `&start=${start}` : ""}`;
    case "vimeo":
      return `https://player.vimeo.com/video/${videoId}?autoplay=1&dnt=1${start ? `#t=${start}s` : ""}`;
    case "tikTok":
      return `https://www.tiktok.com/player/v1/${videoId}?autoplay=1&rel=0`;
  }
}

/** Dirección para ver el video en su sitio. De TikTok solo se guarda el identificador: se abre su reproductor. */
export function watchUrl(
  provider: VideoProvider,
  videoId: string,
): string | null {
  if (!isValidVideoId(provider, videoId)) return null;
  switch (provider) {
    case "youTube":
      return `https://www.youtube.com/watch?v=${videoId}`;
    case "vimeo":
      return `https://vimeo.com/${videoId}`;
    case "tikTok":
      return `https://www.tiktok.com/player/v1/${videoId}`;
  }
}
