import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import { useCallback, useEffect, useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useI18n } from "../../../i18n/i18n";
import { profileService, type Profile } from "../api/profileService";
import {
  ZHField,
  ZHBtn,
  ZHGrid,
  ZHFormActions,
} from "../../../components/zh/ZHForm";
import { ZHModal } from "../../../components/zh/ZHModal";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { NoAccessPage } from "../../../components/PageShell";
import { ZHDataTable, type ZHDataTableColumn } from "../../../components/zh/ZHDataTable";
import {
  ZhTextInput,
  ZhSelect,
  ZhTextarea,
} from "../../../components/zh/inputs";
import { ErpPageTemplate } from "../../../templates/ErpPageTemplate";
import {
  profileCreateSchema,
  type ProfileCreateFormValues,
} from "../../../schemas/access/profileSchema";
import { formatApiRequestError } from "../../lib/apiError";
import { presentPermissionsMutationFailure } from "../permissionsMutationFailure";
import { applyServerErrors } from "../../lib/validationErrors";
import { message } from "../../../lib/messages";
import "./ProfilesPage.css";
import { usePermissionsUi } from "../../../access/usePermissionsUi";
import { useAuthStore } from "../../../store/authStore";
import { useProfileUsage } from "../hooks/useProfileUsage";
import { HELP_KEYS } from "../../../help";

/**
 * ADMINISTRATION-CLEAN-ACCESS-01: pantalla de responsabilidad única — CRUD de perfiles
 * (nombre/descripción/estado) solamente. La asignación de permisos vive en su propia pantalla
 * (PermissionsAssignmentPage, /admin/permissions) — el botón "Gestionar permisos" de cada fila
 * navega ahí en vez de abrir un formulario mezclado.
 */
export function ProfilesPage() {
  const { t } = useI18n();
  const user = useAuthStore((s) => s.user);
  const { canShow, isAdminRole } = usePermissionsUi();
  const canManage = canShow("access.profiles.view");
  const canViewUsers = canShow("access.company_user_memberships.view");
  const navigate = useNavigate();

  /* list state */
  const [profiles, setProfiles] = useState<Profile[]>([]);
  const [listLoading, setListLoading] = useState(false);
  const [listError, setListError] = useState("");
  const [search, setSearch] = useState("");

  /* modal state */
  const [modalOpen, setModalOpen] = useState(false);
  const [editTarget, setEditTarget] = useState<Profile | null>(null);
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState("");
  const [togglingId, setTogglingId] = useState<string | null>(null);

  /* form */
  const {
    register,
    handleSubmit,
    reset,
    setError: setFieldError,
    formState: { isDirty: navigationDirty, errors },
  } = useForm<ProfileCreateFormValues>({
    resolver: zodResolver(profileCreateSchema),
    defaultValues: { name: "", description: "", isActive: true },
  });
  useUnsavedChangesGuard((modalOpen) && navigationDirty);

  /* ── Load list ─────────────────────────────────────────────── */
  const loadProfiles = useCallback(async () => {
    setListLoading(true);
    setListError("");
    try {
      setProfiles((await profileService.list(false)) ?? []);
    } catch (err) {
      setListError(
        formatApiRequestError(err, { generic: t("profiles.error.load") }),
      );
    } finally {
      setListLoading(false);
    }
  }, [t]);

  useEffect(() => {
    void loadProfiles();
  }, [loadProfiles]);

  const usage = useProfileUsage(profiles, canViewUsers);

  /* ── Filtered list ─────────────────────────────────────────── */
  const filteredProfiles = useMemo(() => {
    const q = search.trim().toLowerCase();
    if (!q) return profiles;
    return profiles.filter((p) =>
      `${p.name} ${p.description ?? ""}`.toLowerCase().includes(q),
    );
  }, [profiles, search]);

  /* ── Open modal (create or edit) ───────────────────────────── */
  const openCreate = () => {
    setEditTarget(null);
    reset({ name: "", description: "", isActive: true });
    setSaveError("");
    setModalOpen(true);
  };

  const openEdit = (p: Profile) => {
    setEditTarget(p);
    reset({
      name: p.name,
      description: p.description ?? "",
      isActive: p.isActive,
    });
    setSaveError("");
    setModalOpen(true);
  };

  const closeModal = () => {
    setModalOpen(false);
    setEditTarget(null);
    setSaveError("");
  };

  const managePermissions = (p: Profile) => {
    navigate(`/admin/permissions?profileId=${p.id}`);
  };

  /* ── Save (create or update) ───────────────────────────────── */
  const onSubmit = handleSubmit(async (values) => {
    setSaving(true);
    setSaveError("");
    try {
      if (editTarget) {
        await profileService.update({
          ...editTarget,
          name: values.name,
          description: values.description ?? null,
          isActive: values.isActive ?? true,
        });
      } else {
        await profileService.create(values.name, values.description || null);
      }
      await loadProfiles();
      message.success(
        editTarget
          ? t("profiles.updateSuccess", "Perfil actualizado correctamente.")
          : t("profiles.createSuccess", "Perfil creado correctamente."),
      );
      closeModal();
    } catch (err) {
      const handled = await presentPermissionsMutationFailure(err, {
        t,
        show: (text) => setSaveError(text),
        reload: loadProfiles,
      });
      if (handled) return;
      const applied = applyServerErrors(err, setFieldError, (msg) =>
        setSaveError(msg),
      );
      if (!applied)
        setSaveError(
          formatApiRequestError(err, { generic: t("profiles.error.create") }),
        );
    } finally {
      setSaving(false);
    }
  });

  /* ── Quick toggle active/inactive ──────────────────────────── */
  const toggleActive = async (p: Profile) => {
    if (togglingId) return;

    const confirmed = await message.confirm({
      title: p.isActive
        ? `Desactivar perfil "${p.name}"`
        : `Activar perfil "${p.name}"`,
      message: (
        <p className="zh-confirm-message">
          {p.isActive
            ? `Vas a desactivar el perfil "${p.name}". `
            : `Vas a activar el perfil "${p.name}". `}
          Esto puede afectar el acceso de los usuarios que ya tienen este perfil asignado.
        </p>
      ),
      variant: p.isActive ? "danger" : "warning",
      confirmLabel: p.isActive
        ? t("profiles.actions.disable")
        : t("profiles.actions.enable"),
      cancelLabel: t("common.cancel"),
    });
    if (!confirmed) return;

    setTogglingId(p.id);
    setListError("");
    try {
      await profileService.update({ ...p, isActive: !p.isActive });
      await loadProfiles();
      message.success(
        p.isActive
          ? t("profiles.disableSuccess", "Perfil desactivado correctamente.")
          : t("profiles.enableSuccess", "Perfil activado correctamente."),
      );
    } catch (err) {
      const handled = await presentPermissionsMutationFailure(err, {
        t,
        show: (text) => setListError(text),
        reload: loadProfiles,
      });
      if (!handled)
        setListError(
          formatApiRequestError(err, { generic: t("profiles.error.update") }),
        );
    } finally {
      setTogglingId(null);
    }
  };

  if (!user || (!isAdminRole && !canManage)) {
    return <NoAccessPage title={t("profiles.title")} />;
  }

  const profileColumns: ZHDataTableColumn<Profile>[] = [
    {
      key: "name",
      header: t("profiles.table.name"),
      render: (p) => (
        <>
          <strong>{p.name}</strong>
          {p.description ? (
            <p className="subtle pg-desc-subtle">{p.description}</p>
          ) : null}
        </>
      ),
    },
    {
      key: "grants",
      header: t("profiles.table.grants", "Concede"),
      render: (p) => {
        const count = usage[p.id]?.permissionCount;
        if (count == null) return "—";
        return count === 0
          ? t("profiles.table.grantsNone", "Sin permisos (sin acceso)")
          : t("profiles.table.grantsCount", { count });
      },
    },
    ...(canViewUsers
      ? [
          {
            key: "users",
            header: t("profiles.table.users", "Usuarios operativos"),
            render: (p: Profile) => usage[p.id]?.userCount ?? "—",
          },
        ]
      : []),
    {
      key: "active",
      header: t("profiles.table.active"),
      render: (p) => (
        <span
          className={`zh-status zh-status--${p.isActive ? "active" : "inactive"}`}
        >
          {p.isActive ? t("common.active") : t("common.inactive")}
        </span>
      ),
    },
    {
      key: "actions",
      header: t("common.actions"),
      render: (p) => (
        <div className="prf-row-actions">
          <ZHBtn
            variant="ghost"
            size="md"
            type="button"
            onClick={() => openEdit(p)}
          >
            {t("common.edit")}
          </ZHBtn>
          <ZHBtn
            variant="ghost"
            size="md"
            type="button"
            onClick={() => managePermissions(p)}
          >
            {t("profiles.actions.permissions")}
          </ZHBtn>
          <ZHBtn
            variant="ghost"
            size="md"
            type="button"
            disabled={togglingId === p.id}
            onClick={() => void toggleActive(p)}
          >
            {p.isActive
              ? t("profiles.actions.disable")
              : t("profiles.actions.enable")}
          </ZHBtn>
        </div>
      ),
    },
  ];

  return (
    <ErpPageTemplate
      helpKey={HELP_KEYS.ACCESS_PROFILES_OVERVIEW}
      kicker={t("app.nav.group.admin")}
      title={t("profiles.title")}
      subtitle={t("profiles.subtitle")}
      action={
        <ZHBtn variant="primary" size="md" type="button" onClick={openCreate}>
          + {t("profiles.list.newAction")}
        </ZHBtn>
      }
    >
      {listError ? (
        <ZHPageNotice
          variant="error"
          message={t("common.errorPrefix")}
          detail={listError}
        />
      ) : null}

      {/* IAM-V1-F2: la función administrativa no es un perfil — se presenta fija, sin
          duplicar sus privilegios (Role = Admin da acceso total por sí mismo). */}
      <div className="access-admin-function-card" role="note">
        <span className="material-symbols-outlined access-admin-function-icon" aria-hidden="true">
          admin_panel_settings
        </span>
        <div>
          <h3 className="access-admin-function-title">
            {t("access.role.companyAdmin", "Administrador de empresa")}
          </h3>
          <p className="access-admin-function-text">
            {t(
              "profiles.adminFunction.description",
              "Función administrativa con acceso total a esta empresa. Se asigna en Usuarios como función del usuario, no como perfil, y no se edita aquí. Los perfiles de esta lista definen el acceso de los usuarios operativos.",
            )}
          </p>
        </div>
      </div>

      {/* ── Table section ──────────────────────────────────────── */}
      <div className="pg-section">
        <div className="pg-table-controls">
          <div className="pg-search">
            <span className="material-symbols-outlined">search</span>
            <ZhTextInput
              className="zh-input"
              placeholder={t("common.zhList.searchPlaceholder")}
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
          </div>
          <span className="pg-result-count">
            {filteredProfiles.length} {t("common.zhList.entityLabel")}
          </span>
        </div>

        <ZHDataTable
          columns={profileColumns}
          rows={filteredProfiles}
          rowKey={(p) => p.id}
          loading={listLoading}
          showRowNumber
          emptyMessage={t("common.noData")}
        />
      </div>

      <ZHModal
        open={modalOpen}
        onClose={closeModal}
        size="md"
        title={editTarget ? t("profiles.form.edit") : t("profiles.form.create")}
        subtitle={t("profiles.subtitle")}
      >
        <form onSubmit={onSubmit}>
          <div className="pg-section prf-modal-section-flush">
            <ZHGrid cols={2}>
              <ZHField
                label={t("profiles.form.name")}
                required
                error={errors.name?.message}
              >
                <ZhTextInput
                  className="zh-input"
                  {...register("name")}
                  placeholder={t("profiles.form.namePlaceholder", "Ej. Cajero, Bodeguero, Facturador")}
                />
              </ZHField>
              <ZHField label={t("profiles.form.status")}>
                <ZhSelect
                  {...register("isActive", {
                    setValueAs: (v) => v === "true" || v === true,
                  })}
                >
                  <option value="true">{t("common.active")}</option>
                  <option value="false">{t("common.inactive")}</option>
                </ZhSelect>
              </ZHField>
            </ZHGrid>
            <div className="prf-modal-field-offset">
              <ZHField
                label={t("profiles.form.description")}
                error={errors.description?.message}
                hint={t(
                  "profiles.form.descriptionHint",
                  "Describe qué hace quien tiene este perfil, p. ej. «Factura en caja y consulta clientes».",
                )}
              >
                <ZhTextarea
                  className="zh-input"
                  rows={3}
                  placeholder={t("profiles.form.descriptionPlaceholder")}
                  {...register("description")}
                />
              </ZHField>
            </div>
          </div>

          {saveError && (
            <div className="prf-modal-error-wrap">
              <ZHPageNotice
                variant="error"
                message={t("common.errorPrefix")}
                detail={saveError}
              />
            </div>
          )}

          <ZHFormActions
            onCancel={closeModal}
            hideDraft
            saveButtonType="submit"
            disableSave={saving}
            labels={{
              cancel: t("common.cancel"),
              save: saving
                ? t("common.saving")
                : t("profiles.form.saveProfile"),
            }}
          />
        </form>
      </ZHModal>
    </ErpPageTemplate>
  );
}
