import { RuntimeModeBadge } from "../../RuntimeModeBadge";

function initials(name: string) {
  const parts = name.trim().split(/\s+/).slice(0, 2);
  const init = parts.map((p) => p[0]?.toUpperCase() ?? "").join("");
  return init || "ZH";
}

/** Identidad operativa activa: logo/iniciales, empresa, sucursal y modo. */
export function ZHHeaderCompanyIdentity(props: {
  name: string;
  branchName?: string | null;
  logoSrc?: string | null;
}) {
  const { name, branchName, logoSrc } = props;

  return (
    <div className="zh-app-header__identity" title={branchName ? `${name} / ${branchName}` : name}>
      <div className="zh-app-header__logo" aria-hidden="true">
        {logoSrc ? (
          <img className="zh-app-header__logoImg" src={logoSrc} alt="" />
        ) : (
          <span className="zh-app-header__initials">{initials(name)}</span>
        )}
      </div>
      <div className="zh-app-header__identityText">
        <div className="zh-app-header__name">{name}</div>
        {branchName ? <div className="zh-app-header__branch">{branchName}</div> : null}
      </div>
      <div className="zh-app-header__context"><RuntimeModeBadge /></div>
    </div>
  );
}
