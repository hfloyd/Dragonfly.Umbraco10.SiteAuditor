// Shared by login.mjs and the Playwright config/tests.
// Each value can be overridden with the environment variable named beside it.

// The running TestSite (see the "Umbraco.Web.UI" launch profile).
export const baseUrl = process.env.SITEAUDITOR_URL ?? 'https://localhost:44394';

// Where `npm run login` saves the signed-in browser state (git-ignored).
export const authFile = '.auth/state.json';

// The backoffice dashboard that lists the reports.
export const dashboardPath = '/umbraco/section/settings/dashboard/dragonfly-site-auditor';

// Every report URL starts with this; links elsewhere are not followed.
export const reportPathPrefix = '/umbraco/backoffice/Dragonfly/SiteAuditor/';

// 1 = only the dashboard's links; 2 = also the report links found on those pages, and so on.
export const maxDepth = Number(process.env.SITEAUDITOR_MAX_DEPTH ?? 2);

// Stops a run from following an unexpectedly large number of links.
export const maxPages = Number(process.env.SITEAUDITOR_MAX_PAGES ?? 300);
