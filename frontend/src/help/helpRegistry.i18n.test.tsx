// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { HELP_KEYS, type HelpKeyId } from ".";
import { HELP_REGISTRY } from "./helpRegistry";
import { I18nProvider } from "../i18n/i18n";
import { ensureLocaleLoaded, storageKey } from "../i18n/dictionaries";
import { en, es } from "../test/localeDictionaries";
import { ZHGeneralHelp } from "../components/zh/help/ZHGeneralHelp";

// DS-HELP-02 — every localized help (DS-HELP-01: entry with i18nPrefix) is complete in both languages,
// has a consumer and renders. Spanish-only legacy entries without prefix keep their current behavior.
const FIELDS = ["title", "short", "long"] as const;
const allKeys = Object.values(HELP_KEYS) as HelpKeyId[];
const keys = allKeys.filter((key) => HELP_REGISTRY[key]?.i18nPrefix);
// Production sources outside the help module (the registry lists every key by itself).
const sources = import.meta.glob<string>(
  ["../**/*.{ts,tsx}", "!../help/**", "!../**/*.test.{ts,tsx}"],
  { query: "?raw", import: "default", eager: true },
);

afterEach(() => { cleanup(); localStorage.removeItem(storageKey); });

describe("help registry i18n", () => {
  it("registers exactly one entry per key and a unique i18n prefix per localized entry", () => {
    expect(Object.keys(HELP_REGISTRY).sort()).toEqual([...allKeys].sort());
    const prefixes = keys.map((key) => HELP_REGISTRY[key].i18nPrefix);
    expect(new Set(prefixes).size).toBe(prefixes.length);
  });

  it.each(keys)("%s has complete es/en content and the Spanish fallback matches the catalog", (key) => {
    const entry = HELP_REGISTRY[key];
    for (const field of FIELDS) {
      const id = `${entry.i18nPrefix}.${field}` as keyof typeof es;
      if (field === "long" && entry.long === undefined) continue;
      expect(es[id], `es ${id}`).toBe(entry[field]);
      expect((en[id as keyof typeof en] ?? "").trim(), `en ${id}`).not.toBe("");
    }
  });

  it("every localized key is consumed by at least one screen or component", () => {
    const code = Object.values(sources).join("\n");
    const names = Object.entries(HELP_KEYS).filter(([, key]) => keys.includes(key)).map(([name]) => name);
    const unused = names.filter((name) => !new RegExp(`HELP_KEYS\\.${name}\\b`).test(code));
    expect(unused).toEqual([]);
  });

  it("renders every general help in English with its localized title and content", async () => {
    await ensureLocaleLoaded("en");
    localStorage.setItem(storageKey, "en");
    for (const key of keys) {
      const prefix = HELP_REGISTRY[key].i18nPrefix!;
      const text = (field: string) => en[`${prefix}.${field}` as keyof typeof en];
      const { unmount } = render(<I18nProvider><ZHGeneralHelp helpKey={key} /></I18nProvider>);
      fireEvent.click(screen.getByRole("button", { name: text("title") }));
      const popover = document.querySelector(".zh-help-popover")!;
      expect(popover.textContent).toContain(text("short"));
      unmount();
    }
  });
});
