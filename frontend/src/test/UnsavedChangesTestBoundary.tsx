import { Outlet } from "react-router-dom";
import { useUnsavedChangesNavigationGuard } from "../hooks/useUnsavedChangesGuard";

/** El mismo bloqueador único que monta AppLayout, para pruebas sin sesión completa. */
export function UnsavedChangesTestBoundary() {
  useUnsavedChangesNavigationGuard();
  return <Outlet />;
}
