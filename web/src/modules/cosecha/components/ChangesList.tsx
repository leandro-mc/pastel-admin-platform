import type { Change } from "../api/schemas";
import { useFormatDateTime } from "../api/zone";
import { strings } from "../strings";
import { td, th } from "../styles";
import { Panel } from "./Panel";
import { DataTable } from "./DataTable";

const t = strings.common;

/** Registro de cambios de cantidades y precios: qué cambió, antes y después, nota y quién. */
export function ChangesList({ changes }: { changes: readonly Change[] }) {
  const formatDateTime = useFormatDateTime();
  return (
    <Panel title={t.changesTitle}>
      {changes.length === 0 ? (
        <p className="text-sm text-muted">{t.changesEmpty}</p>
      ) : (
        <DataTable>
          <thead>
            <tr>
              <th className={th}>{t.changeWhen}</th>
              <th className={th}>{t.changeWhat}</th>
              <th className={th}>{t.changeValues}</th>
              <th className={th}>{t.changeNote}</th>
            </tr>
          </thead>
          <tbody>
            {changes.map((change, index) => (
              <tr key={`${change.entityId}-${change.changedAt}-${index}`}>
                <td className={td}>
                  {t.changeBy(
                    change.changedByName,
                    formatDateTime(change.changedAt),
                  )}
                </td>
                <td className={td}>{change.field}</td>
                <td className={td}>
                  {t.changeFrom(change.oldValue, change.newValue)}
                </td>
                <td className={td}>{change.note ?? t.none}</td>
              </tr>
            ))}
          </tbody>
        </DataTable>
      )}
    </Panel>
  );
}
