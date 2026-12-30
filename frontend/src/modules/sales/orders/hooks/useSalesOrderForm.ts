import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { useCallback, useEffect, useMemo, useRef, useState, type BaseSyntheticEvent } from "react";
import { useForm, type Path, type UseFormSetError } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useI18n } from "../../../../i18n/i18n";
import { message } from "../../../../lib/messages";
import { useClientRequestId } from "../../../../lib/idempotency/useClientRequestId";
import { useActiveBranchStore } from "../../../../store/activeBranchStore";
import { applyServerErrors } from "../../../lib/validationErrors";
import { formatApiRequestError, readApiErrorMessage } from "../../../lib/apiError";
import {
  warehouseLookupFacade,
  type WarehouseDto,
} from "../../../inventory/facades/warehouseLookupFacade";
import {
  paymentTermLookupFacade,
  type PaymentTermDto,
} from "../../../masterData/facades/paymentTermLookupFacade";
import { businessPartnerLookupFacade } from "../../../masterData/facades/businessPartnerLookupFacade";
import type { InvoiceItemSearchResultDto } from "../../api/invoiceItemSearchService";
import { resolveDefaultLinePresentation, resolveLinePresentationChange } from "../../utils/salesCalc";
import { salesOrderService, type SalesOrderDto } from "../api/salesOrderService";
import {
  buildSalesOrderSchema,
  emptySalesOrderValues,
  toSalesOrderFormValues,
  toSalesOrderPayload,
  type SalesOrderFormValues,
} from "../schemas/salesOrderSchema";

const FORM_FIELDS = ["orderDate", "customerId", "paymentTermId", "notes", "lines"];

/** Estado del formulario de alta y edición de un pedido en borrador. */
export function useSalesOrderForm(orderId: string | null, onSaved: (order: SalesOrderDto) => void) {
  const { t } = useI18n();
  const branchId = useActiveBranchStore((s) => s.branch?.id);
  const form = useForm<SalesOrderFormValues>({
    resolver: (values, context, options) =>
      zodResolver(buildSalesOrderSchema(t))(values, context, options),
    defaultValues: emptySalesOrderValues(),
  });
  const markNavigationSaved = useUnsavedChangesGuard(form.formState.isDirty);
  const { reset, setValue, getValues, setError, handleSubmit } = form;

  const [order, setOrder] = useState<SalesOrderDto | null>(null);
  const [loading, setLoading] = useState(orderId !== null);
  const [loadError, setLoadError] = useState("");
  const [submitError, setSubmitError] = useState("");
  const [saving, setSaving] = useState(false);
  const [warehouses, setWarehouses] = useState<WarehouseDto[]>([]);
  const [paymentTerms, setPaymentTerms] = useState<PaymentTermDto[]>([]);
  const [catalogError, setCatalogError] = useState("");
  const [searchWarehouseId, setSearchWarehouseId] = useState("");
  const busy = useRef(false);
  const priceRequests = useRef(0);
  const [resolvingPrices, setResolvingPrices] = useState(false);
  const trackPrice = useCallback((delta: number) => {
    priceRequests.current += delta;
    setResolvingPrices(priceRequests.current > 0);
  }, []);

  const changePresentation = useCallback(async (index: number, packagingLevelId: string) => {
    if (priceRequests.current > 0 || busy.current) return;
    const line = getValues(`lines.${index}`);
    const snapshot = JSON.stringify(line);
    const customerId = getValues("customerId");
    // El servidor decide si convierte el precio o propone el de catálogo; aquí solo se informa si fue editado.
    const automatic = line.autoUnitPrice != null && Number(line.unitPrice) === line.autoUnitPrice
      && String(line.unitPrice) !== "";
    trackPrice(1);
    try {
      const pricing = await salesOrderService.itemPricing(
        line.itemId, customerId || undefined, packagingLevelId || null,
        Number(line.unitPrice), line.packagingLevelId, automatic,
      );
      if (getValues("customerId") !== customerId
        || JSON.stringify(getValues(`lines.${index}`)) !== snapshot) return;
      const change = resolveLinePresentationChange(
        packagingLevelId,
        line.packagingLevels.map((p) => ({ ...p, barcode: null, isBaseUnit: false })),
        line.baseUomCode,
      );
      setValue(`lines.${index}`, {
        ...line,
        ...change,
        unitPrice: pricing.presentationUnitPrice,
        autoUnitPrice: automatic ? pricing.presentationUnitPrice : null,
      },
        { shouldDirty: true, shouldValidate: true });
    } catch (err: unknown) {
      message.error(formatApiRequestError(err, { generic: t("sales.orders.form.priceError") }));
    } finally {
      trackPrice(-1);
    }
  }, [getValues, setValue, t, trackPrice]);
  const clientRequest = useClientRequestId();

  // Bodegas y condiciones de pago conservan sus propios permisos: se avisa si faltan.
  useEffect(() => {
    let active = true;
    setCatalogError("");
    const report = (err: unknown) => {
      if (active)
        setCatalogError(
          formatApiRequestError(err, { generic: t("sales.orders.form.catalogError") }),
        );
    };
    // Cada catálogo es independiente: si uno no está permitido, el otro se ofrece igual.
    warehouseLookupFacade
      .list("active", undefined, branchId)
      .then((found) => {
        if (active) setWarehouses(found);
      })
      .catch(report);
    paymentTermLookupFacade
      .list()
      .then((found) => {
        if (active) setPaymentTerms(found.filter((term) => term.isActive));
      })
      .catch(report);
    return () => {
      active = false;
    };
  }, [branchId, t]);

  const load = useCallback(async () => {
    if (!orderId) return;
    setLoading(true);
    setLoadError("");
    try {
      const found = await salesOrderService.getById(orderId);
      setOrder(found);
      reset(toSalesOrderFormValues(found));
    } catch (err: unknown) {
      setLoadError(formatApiRequestError(err, { generic: t("sales.orders.detail.error") }));
    } finally {
      setLoading(false);
    }
  }, [orderId, reset, t]);

  useEffect(() => {
    void load();
  }, [load]);

  /** Cliente elegido por el usuario: propone su condición de pago; no modifica precios ya puestos. */
  const changeCustomer = useCallback(
    async (customerId: string) => {
      setValue("customerId", customerId, { shouldDirty: true, shouldValidate: !!customerId });
      if (!customerId) return;
      try {
        const settings = await businessPartnerLookupFacade.getSalesSettings(customerId);
        const termId = settings?.paymentTermId;
        if (termId && getValues("customerId") === customerId)
          setValue("paymentTermId", termId, { shouldDirty: true, shouldValidate: true });
      } catch {
        // Sin condición predeterminada: el usuario la elige.
      }
    },
    [getValues, setValue],
  );

  const addItem = useCallback(
    async (item: InvoiceItemSearchResultDto) => {
      if (item.participatesInInventory && !searchWarehouseId) {
        message.error(t("sales.orders.form.selectWarehouseFirst"));
        return;
      }
      if (busy.current) return;
      const customerId = getValues("customerId");
      const presentation = resolveDefaultLinePresentation(item);
      let pricing;
      trackPrice(1);
      try {
        // ADR-053 §21 — el precio de la presentación lo calcula el servidor.
        pricing = await salesOrderService.itemPricing(
          item.id,
          customerId || undefined,
          presentation.packagingLevelId,
        );
      } catch (err: unknown) {
        message.error(
          readApiErrorMessage(err) ??
            formatApiRequestError(err, { generic: t("sales.orders.form.priceError") }),
        );
        return;
      } finally {
        trackPrice(-1);
      }
      if (getValues("customerId") !== customerId) return;
      setValue(
        "lines",
        [
          ...getValues("lines"),
          {
            id: null,
            itemId: item.id,
            description: `${item.sku} — ${item.description}`,
            participatesInInventory: item.participatesInInventory,
            warehouseId: item.participatesInInventory ? searchWarehouseId : null,
            warehouseName: null,
            packagingLevelId: presentation.packagingLevelId,
            packagingLevels: item.packagingLevels,
            uomCode: presentation.uomCode,
            baseUomCode: item.baseUomCode,
            baseUomLabel: item.uomAbbrev,
            conversionFactor: presentation.conversionFactor,
            quantity: 1,
            unitPrice: pricing.presentationUnitPrice,
            autoUnitPrice: pricing.presentationUnitPrice,
            discountPct: 0,
            notes: "",
          },
        ],
        { shouldDirty: true, shouldValidate: form.formState.isSubmitted },
      );
    },
    [form.formState.isSubmitted, getValues, searchWarehouseId, setValue, t, trackPrice],
  );

  const submitValidated = handleSubmit(async (values) => {
    if (busy.current || priceRequests.current > 0) return;
    busy.current = true;
    setSaving(true);
    setSubmitError("");
    try {
      const payload = toSalesOrderPayload(values);
      const saved = order
        ? await salesOrderService.update(order.id, { ...payload, rowVersion: order.rowVersion })
        : await salesOrderService.create({
            ...payload,
            clientRequestId: clientRequest.idFor(payload),
          });
      clientRequest.complete();
      message.success(t(order ? "sales.orders.form.updated" : "sales.orders.form.created"));
      reset(values);
      markNavigationSaved();
      onSaved(saved);
    } catch (err: unknown) {
      const unmatched: string[] = [];
      const toForm: UseFormSetError<SalesOrderFormValues> = (name, error) => {
        const field = String(name);
        if (FORM_FIELDS.includes(field.split(".")[0]))
          setError(field as Path<SalesOrderFormValues>, error);
        else if (error.message) unmatched.push(error.message);
      };
      if (!applyServerErrors<SalesOrderFormValues>(err, toForm, setSubmitError))
        setSubmitError(
          readApiErrorMessage(err) ??
            formatApiRequestError(err, { generic: t("sales.orders.form.saveError") }),
        );
      else if (unmatched.length) setSubmitError(unmatched.join(" "));
    } finally {
      busy.current = false;
      setSaving(false);
    }
  });

  const submit = useCallback((event?: BaseSyntheticEvent) => {
    if (priceRequests.current > 0 || busy.current) {
      event?.preventDefault();
      return Promise.resolve();
    }
    return submitValidated(event);
  }, [submitValidated]);

  // Los datos ya registrados en el pedido siguen disponibles aunque el catálogo no los incluya o
  // no esté permitido; el servidor vuelve a validarlos al guardar.
  const paymentTermOptions = useMemo(() => {
    const options = paymentTerms.map(({ id, name }) => ({ id, name }));
    if (order && !options.some((o) => o.id === order.paymentTermId))
      options.push({ id: order.paymentTermId, name: order.paymentTermName });
    return options;
  }, [paymentTerms, order]);
  const warehouseOptions = useMemo(() => {
    const options = [...warehouses];
    for (const line of order?.lines ?? [])
      if (line.warehouseId && !options.some((w) => w.id === line.warehouseId))
        options.push({
          id: line.warehouseId,
          name: line.warehouseName ?? line.warehouseId,
        } as WarehouseDto);
    return options;
  }, [warehouses, order]);

  return useMemo(
    () => ({
      form,
      order,
      loading,
      loadError,
      submitError,
      saving,
      resolvingPrices,
      changePresentation,
      warehouseOptions,
      paymentTermOptions,
      catalogError,
      searchWarehouseId,
      setSearchWarehouseId,
      changeCustomer,
      addItem,
      submit,
      reload: load,
    }),
    [
      form,
      order,
      loading,
      loadError,
      submitError,
      saving,
      resolvingPrices,
      changePresentation,
      warehouseOptions,
      paymentTermOptions,
      catalogError,
      searchWarehouseId,
      changeCustomer,
      addItem,
      submit,
      load,
    ],
  );
}
