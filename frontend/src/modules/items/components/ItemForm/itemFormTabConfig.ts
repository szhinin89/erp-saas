export type ItemFormTabId =
  | "principal"
  | "inventory"
  | "images"
  | "advanced";

export const ITEM_FORM_TABS: {
  id: ItemFormTabId;
  labelKey: string;
  labelFb: string;
}[] = [
  {
    id: "principal",
    labelKey: "items.tabs.principal",
    labelFb: "Principal",
  },
  {
    id: "inventory",
    labelKey: "items.tabs.inventory",
    labelFb: "Inventario",
  },
  { id: "images", labelKey: "items.tabs.images", labelFb: "Imágenes" },
  { id: "advanced", labelKey: "items.tabs.advanced", labelFb: "Avanzado" },
];
