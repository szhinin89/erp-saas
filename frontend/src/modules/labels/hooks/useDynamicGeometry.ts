import { useLayoutEffect, useRef } from "react";

/**
 * Computed geometry (position, size, aspect ratio, physical typography of the label) applied through the
 * element's style declaration, the same pattern as ProductPicker/LanguageSwitcher. Only dynamic values
 * derived from data go here; every static appearance lives in labels.css.
 */
export function useDynamicGeometry<T extends HTMLElement>(properties: Record<string, string | undefined>) {
  const ref = useRef<T>(null);
  const applied = useRef<string[]>([]);
  const key = JSON.stringify(properties);
  useLayoutEffect(() => {
    const element = ref.current;
    if (!element) return;
    const next = JSON.parse(key) as Record<string, string>;
    for (const name of applied.current) if (!(name in next)) element.style.removeProperty(name);
    for (const [name, value] of Object.entries(next)) element.style.setProperty(name, value);
    applied.current = Object.keys(next);
  }, [key]);
  return ref;
}
