// Opens a browser window at the SiteAuditor dashboard so you can sign in to the backoffice,
// then saves the signed-in state for `npm test` to reuse. No credentials are stored here.
import { chromium } from '@playwright/test';
import { authFile, baseUrl, dashboardPath, reportPathPrefix } from './settings.mjs';

const signInTimeoutMs = 5 * 60 * 1000;

const browser = await chromium.launch({ headless: false });
const context = await browser.newContext({ baseURL: baseUrl });
const page = await context.newPage();

console.log(`Sign in to the backoffice in the browser window (waiting up to ${signInTimeoutMs / 60000} minutes)...`);
await page.goto(dashboardPath);
await page.locator('dragonfly-site-auditor-dashboard').waitFor({ timeout: signInTimeoutMs });

// The report cookie is set when the backoffice receives its token; confirm a report accepts it.
// This goes through the browser (not page.request) so it trusts the same certificates the tests do.
const reportPage = await context.newPage();
const response = await reportPage.goto(`${reportPathPrefix}GetAllDataTypesAsHtmlTable`);
if (!response?.ok()) {
  console.error(`Signed in, but a report returned HTTP ${response?.status()}. Nothing was saved.`);
  await browser.close();
  process.exit(1);
}

await context.storageState({ path: authFile });
console.log(`Saved the signed-in state to ${authFile}. Run "npm test" next.`);
await browser.close();
