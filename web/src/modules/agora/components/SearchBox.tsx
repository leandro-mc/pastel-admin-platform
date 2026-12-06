import { Search } from "lucide-react";
import { useState } from "react";
import { strings } from "../strings";

/** Barra de búsqueda redondeada del prototipo. Busca al pulsar Enter. */
export function SearchBox({
  initial = "",
  onSearch,
}: {
  initial?: string;
  onSearch: (query: string) => void;
}) {
  const [query, setQuery] = useState(initial);
  return (
    <form
      role="search"
      className="relative"
      onSubmit={(event) => {
        event.preventDefault();
        onSearch(query.trim());
      }}
    >
      <Search
        aria-hidden="true"
        size={18}
        className="absolute top-1/2 left-4 -translate-y-1/2 text-muted"
      />
      <input
        type="search"
        aria-label={strings.rail.search}
        placeholder={strings.rail.search}
        value={query}
        maxLength={100}
        onChange={(event) => setQuery(event.target.value)}
        className="min-h-11 w-full rounded-full border border-line bg-surface pr-4 pl-11 text-fg placeholder:text-muted focus-visible:ring-3 focus-visible:ring-accent-strong/45 focus-visible:outline-none"
      />
    </form>
  );
}
