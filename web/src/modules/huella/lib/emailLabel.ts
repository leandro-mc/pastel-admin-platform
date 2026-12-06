/** Nombre del proveedor de correo más común, para rotular el contacto como los demás enlaces («Gmail», «GitHub»…). */
const providers: Record<string, string> = {
  "gmail.com": "Gmail",
  "googlemail.com": "Gmail",
  "outlook.com": "Outlook",
  "hotmail.com": "Outlook",
  "live.com": "Outlook",
  "icloud.com": "iCloud",
  "me.com": "iCloud",
  "yahoo.com": "Yahoo",
  "proton.me": "Proton",
  "protonmail.com": "Proton",
};

/** El proveedor del correo, o `null` si el dominio no es uno conocido (entonces se usa el rótulo genérico). */
export function emailProvider(email: string): string | null {
  const domain = email.split("@").pop()?.trim().toLowerCase() ?? "";
  return providers[domain] ?? null;
}
