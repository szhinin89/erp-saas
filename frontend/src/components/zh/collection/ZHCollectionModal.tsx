import { useEffect, useRef, type ReactNode } from "react";
import { ZHModal } from "../ZHModal";
import "./collection.css";

const FOCUSABLE =
  'input:not([disabled]),select:not([disabled]),textarea:not([disabled]),button:not([disabled]):not(.zh-help-icon),[tabindex]:not([tabindex="-1"])';

export interface ZHCollectionModalProps {
  open: boolean;
  title: string;
  subtitle?: string;
  /** Vista activa definida por el consumidor: al cambiar se enfoca su primer control. */
  view: string;
  /** Escape y botón cerrar: el consumidor decide si regresa de una vista o cierra el cobro. */
  onClose: () => void;
  closeLabel?: string;
  /** Resumen controlado por el consumidor (importes ya calculados). */
  summary?: ReactNode;
  /** Captura activa (formas de cobro o vista interna). */
  children: ReactNode;
  /** Acciones del pie; las vistas internas pueden declarar las propias con ZHCollectionView. */
  actions?: ReactNode;
}

/** Contenedor transversal de cobro: composición de resumen, captura y acciones sobre ZHModal. */
export function ZHCollectionModal({ open, title, subtitle, view, onClose, closeLabel,
  summary, children, actions }: ZHCollectionModalProps) {
  const bodyRef = useRef<HTMLDivElement>(null);
  // Se ejecuta después del enfoque inicial de ZHModal (efecto del hijo) y en cada cambio de vista.
  useEffect(() => {
    if (!open) return;
    const body = bodyRef.current;
    const target = body?.querySelector<HTMLElement>("[data-collection-autofocus]:not([disabled])")
      ?? body?.querySelector<HTMLElement>(FOCUSABLE);
    target?.focus({ preventScroll: true });
  }, [open, view]);

  return (
    <ZHModal open={open} onClose={onClose} size="2xl" title={title} subtitle={subtitle}
      closeLabel={closeLabel} closeOnBackdrop={false} footer={actions}>
      <div ref={bodyRef} className="zh-collection-modal" data-collection-view={view}>
        <div className="zh-collection-modal__capture">{children}</div>
        {summary && <aside className="zh-collection-modal__summary">{summary}</aside>}
      </div>
    </ZHModal>
  );
}

/** Vista interna de captura (detalle de un método, cuotas…): encabezado, contenido y acciones propias. */
export function ZHCollectionView({ title, subtitle, actions, children }:
  { title: string; subtitle?: string; actions: ReactNode; children: ReactNode }) {
  return (
    <section className="zh-collection-view" aria-label={title}>
      <header className="zh-collection-view__header">
        <h3 className="zh-collection-view__title">{title}</h3>
        {subtitle && <p className="zh-collection-view__subtitle">{subtitle}</p>}
      </header>
      <div className="zh-collection-view__body">{children}</div>
      <div className="zh-collection-view__actions">{actions}</div>
    </section>
  );
}
