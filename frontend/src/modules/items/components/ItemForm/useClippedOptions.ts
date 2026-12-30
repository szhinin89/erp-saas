import { useCallback, useEffect, useLayoutEffect, useRef, useState } from "react";

/** Margen que el navegador reserva dentro del <select>, además del padding CSS. */
const SELECT_INNER_INSET = 8;

let canvasContext: CanvasRenderingContext2D | null | undefined;

/** Ancho del texto con la tipografía efectiva del control (un <select> no expone su desborde). */
function textWidth(text: string, style: CSSStyleDeclaration): number {
  canvasContext ??= document.createElement("canvas").getContext("2d");
  if (!canvasContext) return 0;
  canvasContext.font = `${style.fontStyle} ${style.fontWeight} ${style.fontSize} ${style.fontFamily}`;
  return canvasContext.measureText(text).width;
}

function clippedText(select: HTMLSelectElement): string | null {
  const text = select.selectedOptions[0]?.text.trim();
  if (!select.value || !text || select.clientWidth === 0) return null;
  const style = getComputedStyle(select);
  const available =
    select.clientWidth -
    parseFloat(style.paddingLeft) -
    parseFloat(style.paddingRight) -
    SELECT_INNER_INSET;
  return textWidth(text, style) > available ? text : null;
}

/**
 * Texto completo de los selectores del contenedor cuya opción elegida no cabe en el ancho actual,
 * por `name`. Permite mostrarla completa solo cuando el control la recorta (también en consulta,
 * donde no puede desplegarse). El consumidor debe observar los valores para volver a renderizar.
 */
export function useClippedOptions() {
  const ref = useRef<HTMLDivElement>(null);
  const [clipped, setClipped] = useState<Record<string, string>>({});

  const measure = useCallback(() => {
    // Pestaña oculta: sin ancho que medir; se conserva la última medición.
    if (!ref.current || ref.current.clientWidth === 0) return;
    const next: Record<string, string> = {};
    ref.current.querySelectorAll("select").forEach((select) => {
      const text = clippedText(select);
      if (text) next[select.name] = text;
    });
    setClipped((prev) =>
      JSON.stringify(prev) === JSON.stringify(next) ? prev : next,
    );
  }, []);

  // Sin dependencias: valor, opciones y catálogos cambian con el render; solo actualiza si difiere.
  useLayoutEffect(measure);

  useEffect(() => {
    // La tipografía puede llegar después de medir y cambia el ancho del texto, no el del control.
    document.fonts?.addEventListener("loadingdone", measure);
    const observer =
      typeof ResizeObserver === "undefined" ? null : new ResizeObserver(measure);
    if (ref.current) observer?.observe(ref.current);
    return () => {
      document.fonts?.removeEventListener("loadingdone", measure);
      observer?.disconnect();
    };
  }, [measure]);

  return { ref, clipped };
}
