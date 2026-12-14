import { KeyRound } from "lucide-react";
import { Link } from "react-router";
import { StateView } from "@/core/ui";
import { primaryButton } from "@/core/ui/styles";
import { asistentePaths } from "../paths";
import { strings } from "../strings";

/** Sin proveedor configurado el chat no puede responder: se lleva a la persona a Ajustes. */
export function NotConfigured() {
  const t = strings.notConfigured;
  return (
    <StateView
      status="empty"
      icon={KeyRound}
      title={t.title}
      description={t.description}
      action={
        <Link to={asistentePaths.settings} className={primaryButton}>
          {t.action}
        </Link>
      }
    />
  );
}
