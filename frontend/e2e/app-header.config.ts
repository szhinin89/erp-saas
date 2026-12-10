import { defineConfig } from "@playwright/test";
export default defineConfig({ testDir: ".", testMatch: "app-header.spec.ts", outputDir: "../test-results/app-header", workers: 1, reporter: "list", timeout: 45000, use: { browserName: "chromium", headless: true } });
