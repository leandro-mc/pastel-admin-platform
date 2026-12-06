/** Inicial de una persona en un círculo; el nombre siempre se escribe al lado o en el título. */
export function Avatar({
  name,
  small = false,
}: {
  name: string;
  small?: boolean;
}) {
  return (
    <span
      aria-hidden="true"
      title={name}
      className={`grid shrink-0 place-items-center rounded-full bg-accent-soft font-bold text-accent-strong ${small ? "size-6 text-[0.7rem]" : "size-8 text-sm"}`}
    >
      {name.trim().slice(0, 1).toUpperCase()}
    </span>
  );
}
