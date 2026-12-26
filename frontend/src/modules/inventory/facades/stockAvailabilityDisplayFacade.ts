/**
 * stockAvailabilityDisplayFacade — superficie pública de la representación visual de disponibilidad
 * de inventario (INVENTORY-AVAILABILITY-SSOT-01). El dato lo entrega el backend (lector único
 * IInventoryAvailabilityReader) por los contratos existentes (p. ej. `stockLookupFacade`, buscador
 * POS); este componente solo lo muestra: no hace HTTP, no recalcula y no autoriza. Los módulos
 * externos importan desde aquí, nunca desde inventory/components.
 */
export { ZHStockAvailability } from "../components/ZHStockAvailability";
