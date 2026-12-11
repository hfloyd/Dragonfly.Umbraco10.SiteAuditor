import { expect, test, type Page } from '@playwright/test';
import { dashboardPath, maxDepth, maxPages, reportPathPrefix } from '../settings.mjs';

// Opens every report linked from the SiteAuditor dashboard, then the report links found on those
// pages (down to maxDepth), and records each page that returns an HTTP error or logs a browser error.

async function reportLinksOn(page: Page): Promise<string[]> {
  const hrefs = await page
    .locator(`a[href*="${reportPathPrefix}"]`)
    .evaluateAll((links) => links.map((link) => (link as HTMLAnchorElement).href));
  return hrefs.map((href) => href.split('#')[0]);
}

test('every SiteAuditor report opens without errors', async ({ page }, testInfo) => {
  // Visual Studio injects its Browser Link script into every page while debugging. That script can
  // stay pending forever, so the page never fires "load". It is not part of SiteAuditor; answer it empty.
  await page.route('**/_vs/browserLink', (route) => route.fulfill({ contentType: 'text/javascript', body: '' }));

  await test.step('open the dashboard', async () => {
    await page.goto(dashboardPath);
    await expect(
      page.locator('dragonfly-site-auditor-dashboard'),
      'The dashboard did not load. If the sign-in has expired, run "npm run login" again.',
    ).toBeVisible({ timeout: 60_000 });
  });

  const dashboardLinks = await reportLinksOn(page);
  expect(dashboardLinks.length, 'The dashboard shows no report links').toBeGreaterThan(0);

  const queue = [...new Set(dashboardLinks)].map((url) => ({ url, depth: 1 }));
  const seen = new Set(queue.map((item) => item.url));
  const failures: string[] = [];

  let browserErrors: string[] = [];
  page.on('console', (message) => {
    if (message.type() === 'error') browserErrors.push(`console: ${message.text()}`);
  });
  page.on('pageerror', (error) => browserErrors.push(`script: ${error.message}`));

  let opened = 0;
  while (queue.length > 0 && opened < maxPages) {
    const { url, depth } = queue.shift()!;
    opened++;
    const label = url.replace(/^https?:\/\/[^/]+/, '');

    await test.step(label, async () => {
      browserErrors = [];
      const problems: string[] = [];
      let status = 0;
      try {
        const response = await page.goto(url);
        status = response?.status() ?? 0;
        if (status >= 400 || status === 0) problems.push(`HTTP ${status}`);
      } catch (error) {
        // A page that never finishes loading is recorded, and the run moves on to the next page.
        problems.push(`did not finish loading: ${(error as Error).message.split('\n')[0]}`);
      }
      problems.push(...browserErrors);
      if ((await page.locator('body').innerText()).trim() === '') problems.push('the page is empty');

      if (problems.length > 0) {
        failures.push(`${label}\n    ${problems.join('\n    ')}`);
        await testInfo.attach(`failure ${failures.length}`, {
          body: await page.screenshot({ fullPage: true }),
          contentType: 'image/png',
        });
      }

      if (depth < maxDepth && status > 0 && status < 400) {
        for (const link of await reportLinksOn(page)) {
          if (!seen.has(link)) {
            seen.add(link);
            queue.push({ url: link, depth: depth + 1 });
          }
        }
      }
    });
  }

  console.log(`Opened ${opened} report pages; ${failures.length} had problems.`);
  if (queue.length > 0) {
    console.log(`Stopped at SITEAUDITOR_MAX_PAGES=${maxPages}; ${queue.length} more links were not opened.`);
  }
  expect(failures, `Report pages with problems:\n${failures.join('\n')}`).toEqual([]);
});
