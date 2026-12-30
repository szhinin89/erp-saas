/** Precios por presentación y su simulación para el formulario de ítems; delega en los services de Pricing. */
import {
  presentationPriceService,
  pricingSimulationService,
} from "../api/pricingService";

export type {
  DraftPresentationInput,
  GeneralPresentationPriceDto,
  ListPriceSimulationRowDto,
  PresentationPriceDto,
  PresentationPriceOrigin,
  PresentationSaleSimulationDto,
  PresentationSimulationRequest,
  PresentationSimulationRowDto,
} from "../api/pricingService";

export const presentationPricingFacade = {
  list: presentationPriceService.list,
  create: presentationPriceService.create,
  update: presentationPriceService.update,
  setActive: presentationPriceService.setActive,
  general: presentationPriceService.general,
  generalPreview: presentationPriceService.generalPreview,
  simulateLists: pricingSimulationService.simulateLists,
  simulate: pricingSimulationService.simulatePresentation,
};
