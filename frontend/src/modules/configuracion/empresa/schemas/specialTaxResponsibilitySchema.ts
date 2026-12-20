import { z } from "zod";

/** Responsabilidad de la empresa por impuesto especial (ADR-032): una casilla por ICE e IRBPNR. */
export const specialTaxResponsibilitySchema = z.object({
  responsibilities: z.array(
    z.object({
      sriTaxCategoryCode: z.string().min(1),
      name: z.string(),
      isResponsibleOnSales: z.boolean(),
    }),
  ),
});

export type SpecialTaxResponsibilityValues = z.infer<typeof specialTaxResponsibilitySchema>;
