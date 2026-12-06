import { useCurrencies } from "../api/queries";
import { balanceSign, formatAmount, type CurrencyInfo } from "../lib/money";
import { strings } from "../strings";

/** Moneda del grupo con su símbolo y decimales; mientras carga el catálogo usa el código como símbolo. */
export function useCurrencyInfo(code: string): CurrencyInfo {
  const currencies = useCurrencies();
  const found = currencies.data?.find((currency) => currency.code === code);
  return found
    ? { code: found.code, symbol: found.symbol, decimals: found.decimals }
    : { code, symbol: code, decimals: 2 };
}

/** Monto formateado. El signo se escribe, nunca depende solo del color. */
export function Amount({
  value,
  code,
  sign = false,
  withCode = false,
}: {
  value: string;
  code: string;
  sign?: boolean;
  withCode?: boolean;
}) {
  const currency = useCurrencyInfo(code);
  return (
    <span className="whitespace-nowrap tabular-nums">
      {formatAmount(value, currency, { sign, code: withCode })}
    </span>
  );
}

/** Color de refuerzo del saldo: pizarra si le deben, óxido si debe. Nunca es lo único que lo dice: siempre va con palabras. */
export function balanceTone(value: string): string {
  const kind = balanceSign(value);
  if (kind === "zero") return "text-muted";
  return kind === "credit" ? "text-success" : "text-warning";
}

/** «Le deben ₡10,00», «Debe ₡5,00» (o «Usted debe», si es el propio) o «Está al día». */
export function BalanceText({
  value,
  code,
  self = false,
}: {
  value: string;
  code: string;
  self?: boolean;
}) {
  const currency = useCurrencyInfo(code);
  const kind = balanceSign(value);
  const absolute = value.startsWith("-") ? value.slice(1) : value;
  if (kind === "zero")
    return (
      <span className="font-semibold text-muted">{strings.balance.even}</span>
    );
  const label =
    kind === "credit"
      ? strings.balance.credit
      : self
        ? strings.balance.youOwe
        : strings.balance.debit;
  return (
    <span className={`font-semibold ${balanceTone(value)}`}>
      {label}{" "}
      <span className="whitespace-nowrap tabular-nums">
        {formatAmount(absolute, currency)}
      </span>
    </span>
  );
}
