import * as fs from 'node:fs';
import * as path from 'node:path';
import {themes as prismThemes} from 'prism-react-renderer';
import type {Config} from '@docusaurus/types';
import type * as Preset from '@docusaurus/preset-classic';
import llmsTxtPlugin from './plugins/llms-txt';

const repoVersion = fs.readFileSync(path.resolve(__dirname, '../VERSION'), 'utf8').trim();
const siteUrl = process.env.DOCS_URL || 'https://cymondez.github.io';
const siteBaseUrl = process.env.DOCS_BASE_URL || '/';

const config: Config = {
  title: 'Seqodometer',
  tagline: '高併發、無狀態混合基數里程表發號機與流水號引擎（.NET 10）',
  favicon: 'img/favicon.svg',

  url: siteUrl,
  baseUrl: siteBaseUrl,

  organizationName: 'cymondez',
  projectName: 'Seqodometer',

  onBrokenLinks: 'throw',

  i18n: {
    defaultLocale: 'zh-Hant',
    locales: ['zh-Hant'],
  },

  markdown: {
    mermaid: true,
    hooks: {
      onBrokenMarkdownLinks: 'throw',
    },
  },

  themes: ['@docusaurus/theme-mermaid'],
  staticDirectories: ['static', '.docusaurus/llms'],
  plugins: [llmsTxtPlugin],

  presets: [
    [
      'classic',
      {
        docs: {
          sidebarPath: './sidebars.ts',
          routeBasePath: 'docs',
        },
        blog: false,
        theme: {
          customCss: './src/css/custom.css',
        },
      } satisfies Preset.Options,
    ],
  ],

  themeConfig: {
    colorMode: {
      defaultMode: 'light',
      disableSwitch: false,
      respectPrefersColorScheme: true,
    },
    navbar: {
      title: 'Seqodometer',
      logo: {
        alt: 'Seqodometer 黎明與黃昏標誌',
        src: 'img/logo.svg',
      },
      items: [
        {
          type: 'docSidebar',
          sidebarId: 'docsSidebar',
          position: 'left',
          label: '文件',
        },
        {
          to: '/docs/getting-started/quick-start',
          label: '快速開始',
          position: 'left',
        },
        {
          to: '/docs/architecture/overview',
          label: '架構設計',
          position: 'left',
        },
        {
          to: '/docs/reference/sample-mvc',
          label: 'MVC 範例',
          position: 'left',
        },
        {
          href: 'https://github.com/cymondez/Seqodometer',
          label: 'GitHub',
          position: 'right',
        },
        {
          type: 'html',
          position: 'right',
          value: `<span class="seq-nav-version">.NET 10 · v${repoVersion}</span>`,
        },
      ],
    },
    footer: {
      style: 'dark',
      links: [
        {
          title: '文件導覽',
          items: [
            {label: '概覽', to: '/docs/'},
            {label: '安裝套件', to: '/docs/getting-started/installation'},
            {label: '快速開始', to: '/docs/getting-started/quick-start'},
          ],
        },
        {
          title: '核心與橋接',
          items: [
            {label: '分層套件架構', to: '/docs/architecture/overview'},
            {label: '混合基數里程表', to: '/docs/architecture/odometer-model'},
            {label: '分散式鎖與原子性', to: '/docs/guides/distributed-locking'},
            {label: 'EF Core 橋接套件', to: '/docs/guides/efcore-bridge'},
          ],
        },
        {
          title: '參考與範例',
          items: [
            {label: '驗證錯誤碼清單', to: '/docs/reference/validation-errors'},
            {label: 'ASP.NET Core MVC 範例', to: '/docs/reference/sample-mvc'},
            {label: '自訂持久化倉儲', to: '/docs/guides/custom-storage'},
            {label: 'llms.txt (Agent 索引)', to: 'pathname:///llms.txt'},
            {label: 'llms-full.txt (完整手冊)', to: 'pathname:///llms-full.txt'},
          ],
        },
      ],
      copyright: `Copyright © ${new Date().getFullYear()} Seqodometer Contributors · MIT License · Dawn 黎明 / Dusk 黃昏主題`,
    },
    prism: {
      theme: prismThemes.github,
      darkTheme: prismThemes.dracula,
      additionalLanguages: ['csharp', 'json', 'bash', 'powershell', 'sql'],
    },
    mermaid: {
      theme: {
        light: 'base',
        dark: 'dark',
      },
      options: {
        themeVariables: {
          primaryColor: '#fde8d8',
          primaryTextColor: '#1f2438',
          primaryBorderColor: '#cf5634',
          lineColor: '#c75b7a',
          secondaryColor: '#f6ebe1',
          tertiaryColor: '#fff6ed',
        },
      },
    },
  } satisfies Preset.ThemeConfig,
};

export default config;
