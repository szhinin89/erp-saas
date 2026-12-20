import { Route, Navigate } from "react-router-dom";
import { lazyNamedPage } from "./lazyPage";

const ProfilesPage = lazyNamedPage(
  () => import("../modules/access/pages/ProfilesPage"),
  "ProfilesPage", ["access"],
);
const PermissionsAssignmentPage = lazyNamedPage(
  () => import("../modules/access/pages/PermissionsAssignmentPage"),
  "PermissionsAssignmentPage", ["access"],
);
const UsersPage = lazyNamedPage(
  () => import("../modules/access/users/pages/UsersPage"),
  "UsersPage", ["access"],
);
const UserConfigPage = lazyNamedPage(
  () => import("../modules/access/users/pages/UserConfigPage"),
  "UserConfigPage", ["access"],
);

export const accessRoutes = [
  <Route key="access-users" path="/access/users" element={<UsersPage />} />,
  <Route
    key="access-users-new"
    path="/access/users/new"
    element={<UserConfigPage />}
  />,
  <Route
    key="access-users-detail"
    path="/access/users/:userId"
    element={<UserConfigPage />}
  />,
  <Route
    key="admin-users-legacy"
    path="/admin/users"
    element={<Navigate to="/access/users" replace />}
  />,
  <Route key="admin-roles" path="/admin/roles" element={<ProfilesPage />} />,
  <Route
    key="admin-permissions"
    path="/admin/permissions"
    element={<PermissionsAssignmentPage />}
  />,
];
