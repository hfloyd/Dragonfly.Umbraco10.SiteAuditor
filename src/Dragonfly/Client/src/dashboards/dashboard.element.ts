import {
  css,
  html,
  customElement,
} from "@umbraco-cms/backoffice/external/lit";
import { UmbLitElement } from "@umbraco-cms/backoffice/lit-element";

interface AuditLink {
  label: string;
  href: string;
}

interface AuditSection {
  heading: string;
  links: AuditLink[];
  note?: string;
}

const AUDIT_SECTIONS: AuditSection[] = [
  {
    heading: "Content",
    note: "Choosing \"Only Published\" is faster and less resource-intensive.",
    links: [
      { label: "All Content Nodes", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/GetAllContentAsHtmlTable" },
      { label: "Only Published", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/GetAllContentAsHtmlTable?PublishedOnly=true" },
      { label: "Content Nodes For Doctype", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/GetContentForDoctypeHtml" },
      { label: "Content Nodes with Property Data", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/GetContentWithValues" },
      { label: "Content Using an Element Type", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/GetContentForElementType" },
    ],
  },
  {
    heading: "Media",
    links: [
      { label: "All Media Nodes", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/GetAllMediaAsHtmlTable" },
      { label: "All Media with Thumbnails", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/GetAllMediaAsHtmlTable?ShowImageThumbnails=true" },
      { label: "Media Nodes For MediaType", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/GetMediaForTypeHtml" },
      { label: "Media Nodes with Property Data", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/GetMediaWithValues" },
    ],
  },
  {
    heading: "Document Types",
    links: [
      { label: "All Document Types", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/GetAllDocTypesAsHtmlTable" },
      { label: "All DocType Properties", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/GetAllPropertiesAsHtmlTable" },
      { label: "Single DocType's Properties", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/GetPropertiesForDoctypeHtml" },
    ],
  },
  {
    heading: "Data Types",
    links: [
      { label: "All DataTypes", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/GetAllDataTypesAsHtmlTable" },
    ],
  },
  {
    heading: "Templates",
    links: [
      { label: "All Templates", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/GetAllTemplatesAsHtmlTable" },
      { label: "Template Usage Report", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/TemplateUsageReport" },
    ],
  },
  {
    heading: "Logs",
    links: [
      { label: "Log Entries", href: "/umbraco/backoffice/Dragonfly/SiteAuditor/GetLogs" },
    ],
  },
];

@customElement("dragonfly-site-auditor-dashboard")
export class DragonflySiteAuditorDashboardElement extends UmbLitElement {

  #renderLink(link: AuditLink) {
    return html`
      <li>
        <a href=${link.href} target="_blank" rel="noopener noreferrer">${link.label}</a>
      </li>
    `;
  }

  #renderSection(section: AuditSection) {
    return html`
      <uui-box headline=${section.heading}>
        ${section.note
          ? html`<p class="section-note">${section.note}</p>`
          : ""}
        <ul class="link-list">
          ${section.links.map((link) => this.#renderLink(link))}
        </ul>
      </uui-box>
    `;
  }

  render() {
    return html`
      <div class="dashboard-header">
        <div>
          <h2 class="dashboard-title">Dragonfly Site Auditor</h2>
          <p class="dashboard-notice">
            <strong>NOTE:</strong> Some of these will take a long time to run for large sites. Please be patient.
          </p>
        </div>
        <img
          src="/App_Plugins/Dragonfly.SiteAuditor/Dragonfly-SiteAuditor-128.png"
          alt="Dragonfly Site Auditor"
          class="dashboard-logo"
        />
      </div>

      <div class="sections-grid">
        ${AUDIT_SECTIONS.map((section) => this.#renderSection(section))}
      </div>

      <p class="dashboard-footer">
        <small>
          For more information and updates:
          <a href="https://github.com/hfloyd/Dragonfly.Umbraco10.SiteAuditor" target="_blank" rel="noopener noreferrer">
            Dragonfly.Umbraco10.SiteAuditor
          </a>
        </small>
      </p>
    `;
  }

  static styles = [
    css`
      :host {
        display: block;
        padding: var(--uui-size-layout-1);
      }

      .dashboard-header {
        display: flex;
        align-items: center;
        justify-content: space-between;
        margin-bottom: var(--uui-size-layout-1);
      }

      .dashboard-title {
        margin: 0 0 var(--uui-size-space-3) 0;
        font-size: var(--uui-type-h4-size);
      }

      .dashboard-notice {
        margin: 0;
        font-style: italic;
        color: var(--uui-color-text-alt);
      }

      .dashboard-logo {
        width: 80px;
        height: 80px;
        flex-shrink: 0;
      }

      .sections-grid {
        display: grid;
        grid-template-columns: repeat(auto-fill, minmax(280px, 1fr));
        gap: var(--uui-size-layout-1);
      }

      .section-note {
        margin: 0 0 var(--uui-size-space-3) 0;
        font-size: var(--uui-type-small-size);
        color: var(--uui-color-text-alt);
      }

      .link-list {
        list-style: none;
        margin: 0;
        padding: 0;
        display: flex;
        flex-direction: column;
        gap: var(--uui-size-space-3);
      }

      .link-list li a {
        color: var(--uui-color-interactive);
        text-decoration: none;
      }

      .link-list li a:hover {
        color: var(--uui-color-interactive-emphasis);
        text-decoration: underline;
      }

      .dashboard-footer {
        margin-top: var(--uui-size-layout-1);
        color: var(--uui-color-text-alt);
      }

      .dashboard-footer a {
        color: var(--uui-color-interactive);
      }
    `,
  ];
}

export default DragonflySiteAuditorDashboardElement;

declare global {
  interface HTMLElementTagNameMap {
    "dragonfly-site-auditor-dashboard": DragonflySiteAuditorDashboardElement;
  }
}
