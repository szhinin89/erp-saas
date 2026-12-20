/**
 * Descarga un JSON estático publicado con la app (no es la API). Se usa `fetch` en lugar de
 * `import()` porque Chromium memoriza un `import()` fallido y reintentarlo no repite la solicitud.
 */
export async function downloadStaticJson<T>(url: string): Promise<T> {
  const response = await fetch(url);
  if (!response.ok) throw new Error(`Recurso estático no disponible (${response.status}): ${url}`);
  return (await response.json()) as T;
}
