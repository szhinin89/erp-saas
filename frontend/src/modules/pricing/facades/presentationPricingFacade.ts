/** Precios por presentación y su simulación para el formulario de ítems; delega en los services de Pricing. */
import {
  presentationPriceService,
  pricingSimulationService,
} from "../api/pricingService";

export type {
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
  simulate: pricingSimulationService.simulatePresentation,
};
