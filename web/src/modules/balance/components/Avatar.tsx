/** Inicial de una persona en un círculo; el nombre siempre se escribe al lado o en el título. */
export function Avatar({ name, small = false }: { name: string; small?: boolean }) {
  return (
    <span
      aria-hidden="true"
      title={name}
      className={`grid shrink-0 place-items-center rounded-full bg-accent-soft font-bold text-accent-strong ${small ? "size-7 text-xs" : "size-10"}`}
    >
      {name.trim().slice(0, 1).toUpperCase()}
    </span>
  );
}
