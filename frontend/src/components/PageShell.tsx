import { useI18n } from "../i18n/i18n";
import { useDocumentTitle } from "../hooks/useDocumentTitle";
import { ZHScreenHeading, type ZHScreenHeadingVariant } from "./zh/ZHLayout";
import { ZHCard as Card } from "./zh/ZHCard";
import type { HelpKeyId } from "../help/helpKeys";

export { LoadingState } from "./LoadingState";

interface Props {
  title: string;
  /** Línea superior (módulo / contexto), opcional. */
  kicker?: string;
  subtitle?: string;
  action?: React.ReactNode;
  headingVariant?: ZHScreenHeadingVariant;
  /** Ayuda general de la pantalla (DS-HELP-01): icono junto al título. */
  helpKey?: HelpKeyId;
  children: React.ReactNode;
}

/** Contenedor de página con encabezado compacto unificado (ZHScreenHeading). */
export function PageShell({
  title,
  kicker,
  subtitle,
  action,
  headingVariant,
  helpKey,
  children,
}: Props) {
  // Punto único de sincronización del título de la pestaña del navegador:
  // toda pantalla que renderiza por PageShell (directo o vía ErpPageTemplate)
  // obtiene título dinámico sin cambios propios.
  useDocumentTitle(title);

  return (
    <div className="page-shell page-shell--compactHeading">
      <div className="page-shell-heading">
        <ZHScreenHeading
          kicker={kicker}
          title={title}
          subtitle={subtitle}
          right={action}
          variant={headingVariant}
          helpKey={helpKey}
        />
      </div>
      {children}
    </div>
  );
}

export function TableCard({
  children,
  className,
}: {
  children: React.ReactNode;
  className?: string;
}) {
  const tableCardClassName = className
    ? `table-card ${className}`
    : "table-card";
  return (
    <Card className={tableCardClassName} bodyClassName="table-card-body">
      {children}
    </Card>
  );
}

/**
 * Estado vacío del DS. Solo `message` conserva el render histórico; `icon` (nombre de
 * material-symbols), `description` y `action` activan la variante enriquecida (`--rich`).
 */
export function EmptyState({
  message,
  icon,
  description,
  action,
}: {
  message: string;
  icon?: string;
  description?: React.ReactNode;
  action?: React.ReactNode;
}) {
  if (!icon && !description && !action) {
    return <div className="empty-state">{message}</div>;
  }
  return (
    <div className="empty-state empty-state--rich">
      {icon ? (
        <span
          className="material-symbols-outlined zh-icon-xl empty-state__icon"
          aria-hidden="true"
        >
          {icon}
        </span>
      ) : null}
      <p className="empty-state__title">{message}</p>
      {description ? <p className="empty-state__description">{description}</p> : null}
      {action ? <div className="empty-state__action">{action}</div> : null}
    </div>
  );
}

export function ErrorState({ message }: { message: string }) {
  const { t } = useI18n();
  return (
    <div className="error-state">
      {t("common.errorPrefix")} {message}
    </div>
  );
}

export function NoAccessPage({ title }: { title: string }) {
  const { t } = useI18n();
  return (
    <PageShell title={title} subtitle={t("common.noAccess")}>
      <Card>
        <EmptyState message={t("common.noAccess")} />
      </Card>
    </PageShell>
  );
}

export function PageToolbar(props: { children: React.ReactNode }) {
  return <div className="zh-page-toolbar">{props.children}</div>;
}

export type BadgeVariant =
  | "success"
  | "warning"
  | "error"
  | "neutral"
  | "info"
  | "green"
  | "orange"
  | "red"
  | "gray"
  | "blue";

export function Badge(
  props: React.HTMLAttributes<HTMLSpanElement> & {
    label: React.ReactNode;
    variant: BadgeVariant;
    /** `md` aplica `.badge--md` (radius menos redondeado); por defecto usa el radius pill. */
    size?: "md";
    /** Aplica `.badge--upper` (mayúsculas + letter-spacing). */
    upper?: boolean;
    /** Aplica `.badge--code` (font-family monoespaciada) — para códigos técnicos
     * (SKU, código de proveedor/auxiliar, secuenciales). Único modificador del
     * Badge con tipografía monoespaciada; combina con cualquier `variant`. */
    code?: boolean;
  },
) {
  const { label, variant, size, upper, code, className, ...rest } = props;
  const variantClassMap: Record<BadgeVariant, string> = {
  success: "badge--success",
  warning: "badge--warning",
  error: "badge--error",
  neutral: "badge--neutral",
  info: "badge--info",

  green: "badge--success",
  orange: "badge--warning",
  red: "badge--error",
  gray: "badge--neutral",
  blue: "badge--info",
};

const cls = [
    "badge",
    variantClassMap[variant],
    size ? `badge--${size}` : "",
    upper ? "badge--upper" : "",
    code ? "badge--code" : "",
    className,
  ]
    .filter(Boolean)
    .join(" ");
  return (
    <span {...rest} className={cls}>
      {label}
    </span>
  );
}

