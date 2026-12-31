import { companySessionKey, useCompanyScopedAsync } from "../../../hooks/useCompanyScopedAsync";
import { itemTypeService, type ItemTypeDto } from "../api/itemTypeService";

/**
 * Única fuente de verdad para consumir el catálogo de tipos de ítem activos de la empresa.
 * La promesa se comparte a nivel de módulo: si varios componentes se montan
 * en la misma carga de página (ej. ItemsPage + ItemFormTabs), disparan una
 * sola petición GET /api/v1/item-types en vez de una por componente.
 * Pertenece a la sesión empresarial que la inició: otra empresa nunca la reutiliza.
 */
let cached: { session: string; promise: Promise<ItemTypeDto[]> } | null = null;

function fetchItemTypeOptions(): Promise<ItemTypeDto[]> {
  const session = companySessionKey();
  if (cached?.session === session) return cached.promise;
  const entry = {
    session,
    promise: itemTypeService
      .list(true)
      .then((list) => list.slice().sort((a, b) => a.sortOrder - b.sortOrder))
      .catch((err) => {
        // Un fallo tardío no descarta la caché que ya inició otra sesión.
        if (cached === entry) cached = null;
        throw err;
      }),
  };
  cached = entry;
  return entry.promise;
}

/** Invalidar tras crear/editar/activar/desactivar un tipo desde la administración. */
export function invalidateItemTypeOptionsCache(): void {
  cached = null;
}

export function useItemTypeOptions() {
  return useCompanyScopedAsync(() =>
    fetchItemTypeOptions().catch(() => [] as ItemTypeDto[]),
  );
}
