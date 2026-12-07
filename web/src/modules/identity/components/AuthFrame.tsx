import type { ReactNode } from "react";
import { Flower2, LayoutGrid, Moon, ShieldCheck, Sun } from "lucide-react";
import { Link } from "react-router";
import { usePastelMark } from "@/core/brand";
import { usePreferences, useTextScale } from "@/core/preferences";
import { routes } from "@/core/routes";
import { termsPath } from "../paths";
import { AUTH_TEXT_SCALE } from "../textScale";
import { card } from "../styles";
import { TextSizeControl } from "./TextSizeControl";

const benefits = [
  {
    icon: ShieldCheck,
    title: "Seguridad por diseño",
    text: "Accesos claros y controlados desde el inicio.",
  },
  {
    icon: Flower2,
    title: "Simple y ordenado",
    text: "Una experiencia tranquila que no se interpone.",
  },
  {
    icon: LayoutGrid,
    title: "Preparado para crecer",
    text: "Aplicaciones distintas, un acceso compartido.",
  },
];

/**
 * Marco común de las pantallas de acceso (ingreso, registro y recuperación de contraseña): barra superior, historia de la
 * izquierda y la tarjeta del formulario (`children`) a la derecha. Conserva la escala de texto propia de estas pantallas.
 * En teléfono el orden visual es titular, formulario y, debajo, la frase y los tres datos (`auth-reference.css`).
 */
export function AuthFrame({
  label,
  children,
}: {
  /** Nombre accesible de la región del formulario. */
  label: string;
  children: ReactNode;
}) {
  const { theme, toggleTheme, textSize } = usePreferences();
  useTextScale(AUTH_TEXT_SCALE);
  const pastelMark = usePastelMark();

  return (
    <div className="auth-page flex min-h-screen flex-col">
      <header className="auth-topbar flex items-center justify-between gap-4">
        <Link
          to={routes.home}
          className="auth-brand inline-flex items-center gap-3"
          aria-label="Pastel, ir al inicio"
        >
          <img
            src={pastelMark}
            alt=""
            width={47}
            height={47}
            className="auth-brand-logo"
          />
          <span className="auth-brand-copy flex flex-col">
            <strong>pastel</strong>
            <small>WORKSPACE</small>
          </span>
        </Link>
        <div className="flex items-center gap-2">
          <TextSizeControl selected={textSize} />
          <button
            type="button"
            className="auth-theme-button grid size-11 place-items-center"
            aria-label={
              theme === "light" ? "Activar modo oscuro" : "Activar modo claro"
            }
            title={
              theme === "light"
                ? "Cambiar a modo oscuro"
                : "Cambiar a modo claro"
            }
            onClick={toggleTheme}
          >
            {theme === "light" ? (
              <Moon aria-hidden="true" size={19} />
            ) : (
              <Sun aria-hidden="true" size={19} />
            )}
          </button>
        </div>
      </header>

      <main className="auth-main mx-auto grid w-full gap-8">
        <section
          className="auth-story relative overflow-hidden rounded-3xl border"
          aria-labelledby="auth-story-title"
        >
          <div className="auth-story-content relative z-10 max-w-2xl">
            <div className="auth-story-head">
              <span className="auth-eyebrow inline-flex items-center gap-2">
                Un espacio para crecer
              </span>
              <h2
                id="auth-story-title"
                className="auth-hero-title leading-tight font-semibold tracking-tight"
              >
                Todo en su lugar.
                <br />
                <span>Todo fluye mejor.</span>
              </h2>
            </div>
            <div className="auth-story-body">
              <p className="auth-hero-copy leading-relaxed">
                Una forma más tranquila de gestionar su equipo, organizar
                accesos y construir algo grande.
              </p>
              <div className="auth-feature-list grid gap-3">
                {benefits.map(({ icon: Icon, title, text }) => (
                  <div
                    className="auth-feature grid items-center gap-3"
                    key={title}
                  >
                    <span className="auth-feature-icon grid size-11 place-items-center">
                      <Icon aria-hidden="true" size={20} strokeWidth={1.8} />
                    </span>
                    <span className="auth-feature-copy flex flex-col gap-1">
                      <strong>{title}</strong>
                      <small>{text}</small>
                    </span>
                  </div>
                ))}
              </div>
            </div>
          </div>
          <div
            className="auth-orbit-art absolute grid aspect-square place-items-center"
            aria-hidden="true"
          >
            <div className="auth-orbit-ring absolute aspect-square rounded-full" />
            <div className="auth-orbit-core relative grid size-24 place-items-center">
              <Flower2 size={54} strokeWidth={1.25} />
            </div>
            <span className="auth-orbit-dot auth-orbit-dot-a absolute block rounded-full" />
            <span className="auth-orbit-dot auth-orbit-dot-b absolute block rounded-full" />
            <span className="auth-orbit-dot auth-orbit-dot-c absolute block rounded-full" />
          </div>
        </section>

        <section
          className="auth-card-column flex w-full items-center justify-center"
          aria-label={label}
        >
          <div
            className={[card, "auth-form-card", "flex flex-col gap-5"].join(
              " ",
            )}
          >
            {children}
            <div className="auth-card-foot">
              Al continuar, acepta los{" "}
              <a
                href={termsPath}
                target="_blank"
                rel="noopener noreferrer"
                className="font-semibold text-accent-strong underline underline-offset-2"
              >
                términos y condiciones
              </a>{" "}
              y usar este espacio de forma responsable y segura.
            </div>
          </div>
          <div className="auth-privacy-note">
            <span>
              <ShieldCheck aria-hidden="true" size={17} /> Sesión protegida
            </span>
            <b aria-hidden="true">·</b>
            <span>Privacidad primero</span>
          </div>
        </section>
      </main>

      <footer className="auth-footer flex flex-wrap items-center justify-between gap-3 border-t py-4 text-sm">
        <span>
          © {new Date().getFullYear()} Pastel Workspace ·{" "}
          <a
            href={termsPath}
            className="text-accent-strong underline underline-offset-2"
          >
            Términos y condiciones
          </a>
        </span>
        <span className="auth-footer-note inline-flex items-center gap-2">
          Su seguridad es parte de todo
          <Flower2 aria-hidden="true" size={15} />
        </span>
      </footer>
    </div>
  );
}
