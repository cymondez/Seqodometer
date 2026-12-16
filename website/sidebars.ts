import type {SidebarsConfig} from '@docusaurus/plugin-content-docs';

const sidebars: SidebarsConfig = {
  docsSidebar: [
    'intro',
    {
      type: 'category',
      label: '快速入門',
      collapsed: false,
      items: [
        'getting-started/installation',
        'getting-started/quick-start',
      ],
    },
    {
      type: 'category',
      label: '核心架構',
      collapsed: false,
      items: [
        'architecture/overview',
        'architecture/odometer-model',
        'architecture/four-tier-resolution',
      ],
    },
    {
      type: 'category',
      label: '實戰指南',
      collapsed: false,
      items: [
        'guides/static-sequences',
        'guides/value-sources',
        'guides/distributed-locking',
        'guides/efcore-bridge',
        'guides/configuration-and-di',
        'guides/custom-storage',
      ],
    },
    {
      type: 'category',
      label: '參考與範例',
      collapsed: false,
      items: [
        'reference/validation-errors',
        'reference/sample-mvc',
      ],
    },
  ],
};

export default sidebars;
